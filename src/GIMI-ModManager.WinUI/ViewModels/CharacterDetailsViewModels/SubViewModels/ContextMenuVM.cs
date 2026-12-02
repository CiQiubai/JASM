using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Results;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.Models;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Helpers;
using GIMI_ModManager.WinUI.Models.CustomControlTemplates;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;

/// <summary>
/// 详情页右键菜单的视图模型，提供移动模组到其他对象、覆盖模组所属角色皮肤等操作。
/// </summary>
public partial class ContextMenuVM
    : ObservableRecipient
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial IGameService GameService { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial ILogger<ContextMenuVM> Logger { get; set; }
    [Inject]
    public partial ModSettingsService ModSettingsService { get; set; }

    private DispatcherQueue _dispatcherQueue = null!;
    private CancellationToken _navigationCt = default;
    private ICharacterModList _modList = null!;
    private ModDetailsPageContext _context = null!;
    private BusySetter _busySetter = null!;

    private List<Guid> _selectedMods = [];

    /// <summary>
    /// 获取或设置当前选中的模组数量。
    /// </summary>
    [ObservableProperty]
    public partial int SelectedModsCount { get; set; }

    /// <summary>
    /// 获取或设置当前展示对象是否为角色。
    /// </summary>
    [ObservableProperty]
    public partial bool IsCharacter { get; set; }

    /// <summary>
    /// 获取或设置当前角色是否拥有多个皮肤。
    /// </summary>
    [ObservableProperty]
    public partial bool MultipleSkins { get; set; }

    /// <summary>
    /// 获取移动模组时可搜索的目标对象建议列表。
    /// </summary>
    public ObservableCollection<SuggestedModObject> SuggestedModdableObjects { get; } = new();

    /// <summary>
    /// 获取或设置当前选中的建议目标对象。
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveModsCommand))]
    public partial SuggestedModObject? SelectedSuggestedModObject { get; set; }

    /// <summary>
    /// 获取或设置“移动模组”搜索框的文本。
    /// </summary>
    [ObservableProperty]
    public partial string MoveModsSearchText { get; set; } = string.Empty;


    /// <summary>
    /// 获取可选择的角色皮肤模板集合。
    /// </summary>
    public ObservableCollection<SelectCharacterTemplate> SelectableCharacterSkins { get; init; } = new();

    /// <summary>
    /// 获取或设置当前模组是否设置了角色皮肤覆盖。
    /// </summary>
    [ObservableProperty]
    public partial bool ModHasCharacterSkinOverride { get; set; }

    /// <summary>
    /// 获取或设置当前模组覆盖的角色皮肤。
    /// </summary>
    [ObservableProperty]
    public partial SelectedSkinVm? ModCharacterSkinOverride { get; set; }

    /// <summary>
    /// 使用页面上下文初始化右键菜单。
    /// </summary>
    /// <param name="context">详情页共享上下文。</param>
    /// <param name="busySetter">忙碌状态协调器。</param>
    /// <param name="navigationCt">导航取消令牌。</param>
    /// <returns>表示初始化完成的任务。</returns>
    public Task InitializeAsync(ModDetailsPageContext context, BusySetter busySetter, CancellationToken navigationCt)

    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _navigationCt = navigationCt;
        ChangeSkin(context);
        _busySetter = busySetter;

        _modList = SkinManagerService.GetCharacterModList(context.ShownModObject);

        return Task.CompletedTask;
    }

    /// <summary>
    /// 更新当前上下文与可选皮肤列表。
    /// </summary>
    /// <param name="context">详情页共享上下文。</param>
    public void ChangeSkin(ModDetailsPageContext context)
    {
        _context = context;
        IsCharacter = context.IsCharacter;
        SelectableCharacterSkins.Clear();
        if (!context.IsCharacter)
            return;

        MultipleSkins = context.Skins.Count > 1;

        foreach (var characterSkin in context.Skins)
        {
            var template = new SelectCharacterTemplate(characterSkin);
            template.IsSelected = characterSkin == context.SelectedSkin;
            SelectableCharacterSkins.Add(template);
        }
    }

    public bool CanOpenContextMenu => SelectedModsCount > 0 && _busySetter.IsNotHardBusy;

    /// <summary>
    /// 更新右键菜单作用的模组集合；仅选中单个模组时解析其皮肤覆盖信息。
    /// </summary>
    /// <param name="selectedMods">选中的模组 ID 集合。</param>
    public void SetSelectedMods(IEnumerable<Guid> selectedMods)
    {
        _selectedMods = selectedMods.ToList();
        SelectedModsCount = _selectedMods.Count;
        MoveModsCommand.NotifyCanExecuteChanged();

        if (_selectedMods.Count != 1)
            return;
        var mod = _modList.Mods.FirstOrDefault(m => m.Id == _selectedMods[0]);
        if (mod is null || !mod.Mod.Settings.TryGetSettings(out var modSettings))
            return;

        var skinOverride = ResolveSkinOverride(mod, modSettings);

        ModHasCharacterSkinOverride = skinOverride is not null;
        ModCharacterSkinOverride = skinOverride is not null ? new SelectedSkinVm(skinOverride) : null;
        SelectNewCharacterSkinCommand.NotifyCanExecuteChanged();
        OverrideModCharacterSkinCommand.NotifyCanExecuteChanged();
    }

    // 解析模组的皮肤覆盖：先在当前角色皮肤中查找，找不到再全局查找
    private ICharacterSkin? ResolveSkinOverride(CharacterSkinEntry skinEntry, ModSettings settings)
    {
        if (settings.CharacterSkinOverride.IsNullOrEmpty() || !_context.IsCharacter)
            return null;

        // 优先在当前角色的皮肤中查找
        var selectedSkin = _context.Skins.FirstOrDefault(s => s.InternalNameEquals(settings.CharacterSkinOverride));
        if (selectedSkin != null)
            return selectedSkin;

        // 再在所有角色的皮肤中查找（模组可能被移动到其他角色）
        var allSkins = GameService.GetCharacters();
        selectedSkin = allSkins.SelectMany(c => c.Skins).FirstOrDefault(s => s.InternalNameEquals(settings.CharacterSkinOverride));

        return selectedSkin;
    }

    private List<CharacterSkinEntry> ResolveSelectedMods() => _modList.Mods.Where(m => _selectedMods.Contains(m.Id)).ToList();


    #region Commands

    private bool CanMoveMods() => SelectedModsCount > 0
                                  && !_busySetter.IsWorking
                                  && SelectedSuggestedModObject is not null;

    /// <summary>
    /// 将选中的模组移动到当前选择的目标对象下；部分失败时仍会提示已移动的数量。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMoveMods))]
    private async Task MoveModsAsync()
    {
        using var busy = _busySetter.StartHardBusy();
        var destinationModList = SkinManagerService.GetCharacterModListOrDefault(SelectedSuggestedModObject?.InternalName ?? "");


        if (destinationModList is null)
        {
            Logger.LogWarning("Destination mod list not found");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/DestinationModListNotFound", "Destination Mod List Not Found"),
                Localizer.GetLocalizedStringOrDefault("/Notifications/DestinationModListNotFound2", "Destination mod list not found"), TimeSpan.FromSeconds(5));
            return;
        }

        var selectedMods = ResolveSelectedMods();

        TransferModsResult transferResult;
        try
        {
            transferResult = await Task.Run(() => SkinManagerService.TransferMods(_modList, destinationModList,
                selectedMods.Select(modEntry => modEntry.Id)));
        }
        catch (InvalidOperationException e)
        {
            Logger.LogError(e, "Error moving mods");
            NotificationManager
                .ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/InvalidOperationException", "Invalid Operation Exception"),
                    $"Cannot move mods\n{e.Message}, see logs for details.", TimeSpan.FromSeconds(10));
            return;
        }

        // 模组已移动但清除皮肤覆盖失败时，仍需通知界面刷新
        if (transferResult is JasmError[] errors && errors.Length > 0)
        {
            Logger.LogError("Moved mods but failed to clear the skin override for {ErrorCount} of them", errors.Length);
            NotificationManager.ShowNotification($"{SelectedModsCount} Mods Moved",
                $"Moved {string.Join(",", selectedMods.Select(m => m.Mod.GetDisplayName()))} mods to {destinationModList.Character.DisplayName}, " +
                $"but failed to clear the skin override for:\n{string.Join('\n', errors.Select(e => e.Message))}",
                TimeSpan.FromSeconds(10));
            ModsMoved?.Invoke(this, EventArgs.Empty);
            return;
        }

        NotificationManager.ShowNotification($"{SelectedModsCount} Mods Moved",
            $"Successfully moved {string.Join(",", selectedMods.Select(m => m.Mod.GetDisplayName()))} mods to {destinationModList.Character.DisplayName}",
            TimeSpan.FromSeconds(5));

        ModsMoved?.Invoke(this, EventArgs.Empty);
    }

    private bool CanSelectNewCharacterSkin(SelectCharacterTemplate? characterTemplate) =>
        SelectedModsCount == 1 && characterTemplate != null && _context.IsCharacter;

    /// <summary>
    /// 在皮肤列表中单选指定的角色皮肤模板。
    /// </summary>
    /// <param name="characterTemplate">被点击的皮肤模板。</param>
    [RelayCommand(CanExecute = nameof(CanSelectNewCharacterSkin))]
    private void SelectNewCharacterSkin(SelectCharacterTemplate? characterTemplate)
    {
        if (characterTemplate == null || !_context.IsCharacter)
            return;

        var characterSkinToSet = _context.Character.Skins.FirstOrDefault(charSkin =>
            charSkin.InternalName.Equals(characterTemplate.InternalName));

        if (characterSkinToSet == null)
            return;

        foreach (var selectableCharacterSkin in SelectableCharacterSkins)
            selectableCharacterSkin.IsSelected = false;
        characterTemplate.IsSelected = true;
        OverrideModCharacterSkinCommand.NotifyCanExecuteChanged();
    }

    private bool CanOverrideModCharacterSkin()
    {
        var selectedTemplate = SelectableCharacterSkins.Where(c => c.IsSelected).ToArray();
        if (selectedTemplate.Length != 1)
            return false;
        var selectedCharacterSkin = selectedTemplate[0];

        if (!_context.IsCharacter)
            return false;

        var isDifferentSkinSelected =
                // 如果 Mod 已有覆盖
                (ModCharacterSkinOverride is not null &&
                 !ModCharacterSkinOverride.InternalName.Equals(selectedCharacterSkin.InternalName, StringComparison.OrdinalIgnoreCase)) ||
                // 如果 Mod 没有覆盖
                ModCharacterSkinOverride is null && !_context.SelectedSkin.InternalNameEquals(selectedCharacterSkin.InternalName)
            ;

        return _busySetter.IsNotHardBusy && SelectableCharacterSkins.Any(c => c.IsSelected) && SelectedModsCount == 1 && isDifferentSkinSelected;
    }

    /// <summary>
    /// 将选中模组的皮肤覆盖设置为当前选择的角色皮肤。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOverrideModCharacterSkin))]
    private async Task OverrideModCharacterSkin()
    {
        var selectedCharacterSkin = SelectableCharacterSkins.FirstOrDefault(c => c.IsSelected);
        if (selectedCharacterSkin == null || !_context.IsCharacter)
            return;

        var character = _context.Character;

        var characterSkinToSet = character.Skins.FirstOrDefault(charSkin => charSkin.InternalNameEquals(selectedCharacterSkin.InternalName));

        if (characterSkinToSet == null)
        {
            Debugger.Break(); // 不应发生
            return;
        }

        var modEntry = _modList.Mods.FirstOrDefault(m => m.Id == _selectedMods[0]);
        if (modEntry is null)
            return;


        var result = await ModSettingsService.SetCharacterSkinOverrideLegacy(modEntry.Id, characterSkinToSet.InternalName);


        if (result is Success)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ChangedSkinOverrideForMod", "Changed skin override for mod"),
                $"Set skin override for mod '{modEntry.Mod.GetDisplayName()}' to {characterSkinToSet.DisplayName}", null);
        }
        else if (result is JasmError error)
        {
            Logger.LogError("Failed to override character skin for mod {modName}", modEntry.Mod.GetDisplayName());
            NotificationManager.ShowNotification(
                $"Failed to override character skin for mod {modEntry.Mod.GetDisplayName()}",
                $"An Error Occurred. Reason: {error.Message}",
                TimeSpan.FromSeconds(5));
        }


        ModCharactersSkinOverriden?.Invoke(this, EventArgs.Empty);
        CloseFlyout?.Invoke(this, EventArgs.Empty);
    }

    #endregion


    #region Events

    /// <summary>
    /// 在模组被移动到其他对象后触发。
    /// </summary>
    public event EventHandler? ModsMoved;

    /// <summary>
    /// 在模组的角色皮肤覆盖被修改后触发。
    /// </summary>
    public event EventHandler? ModCharactersSkinOverriden;

    /// <summary>
    /// 在需要关闭右键菜单浮出控件时触发。
    /// </summary>
    public event EventHandler? CloseFlyout;

    #endregion


    #region EventHandlers

    /// <summary>
    /// 右键菜单关闭时清空临时的搜索与皮肤覆盖状态。
    /// </summary>
    /// <summary>
    /// 右键菜单关闭时清空临时的搜索与皮肤覆盖状态。
    /// </summary>
    public void OnFlyoutClosing()
    {
        SuggestedModdableObjects.Clear();
        SelectedSuggestedModObject = null;
        MoveModsSearchText = string.Empty;
        ModHasCharacterSkinOverride = false;
        ModCharacterSkinOverride = null;
    }

    public void SearchTextChanged(string senderText)
    {
        SuggestedModdableObjects.Clear();
        SelectedSuggestedModObject = null;
        if (string.IsNullOrWhiteSpace(senderText))
        {
            return;
        }

        var result = GameService.QueryModdableObjects(senderText, minScore: 120)
            .OrderByDescending(kv => kv.Value)
            .Take(5)
            .Select(x => new SuggestedModObject(x.Key));

        SuggestedModdableObjects.AddRange(result);
    }

    /// <summary>
    /// 确认选择一个建议目标对象并收起建议列表。
    /// </summary>
    /// <param name="modObject">被选择的目标对象。</param>
    public void OnSuggestionChosen(SuggestedModObject? modObject)
    {
        if (modObject is null)
            return;

        SelectedSuggestedModObject = modObject;
        SuggestedModdableObjects.Clear();
    }

    #endregion
}

/// <summary>
/// 移动模组时下拉列表中显示的可改装对象条目。
/// </summary>
/// <param name="moddableObject">对应的可改装对象。</param>
public sealed class SuggestedModObject(IModdableObject moddableObject)
{
    /// <summary>
    /// 获取该对象的内部名称。
    /// </summary>
    public InternalName InternalName { get; } = moddableObject.InternalName;

    /// <summary>
    /// 获取该对象的显示名称。
    /// </summary>
    public string DisplayName { get; } = moddableObject.DisplayName;

    /// <summary>
    /// 返回显示名称，供界面直接绑定。
    /// </summary>
    /// <returns>对象的显示名称。</returns>
    public override string ToString() => DisplayName;
}

/// <summary>
/// 用于在右键菜单中展示模组当前覆盖的角色皮肤。
/// </summary>
/// <param name="skin">被覆盖的角色皮肤。</param>
public sealed class SelectedSkinVm(ICharacterSkin skin)
{
    /// <summary>
    /// 获取皮肤的显示名称。
    /// </summary>
    public string DisplayName => skin.DisplayName;

    /// <summary>
    /// 获取皮肤的内部名称。
    /// </summary>
    public string InternalName => skin.InternalName;
}