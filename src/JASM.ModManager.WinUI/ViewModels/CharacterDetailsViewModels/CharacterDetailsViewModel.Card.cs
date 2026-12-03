using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.WinUI.Models.CustomControlTemplates;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Views;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

public partial class CharacterDetailsViewModel
{
    // 角色信息卡片

    /// <summary>
    /// 获取当前展示的可改装对象。
    /// </summary>
    public IModdableObject ShownModObject { get; private set; } = null!;

    /// <summary>
    /// 获取当前展示的角色；展示对象不是角色时为 <c>null</c>。
    /// </summary>
    public ICharacter? Character { get; private set; }

    /// <summary>
    /// 获取或设置当前选中的角色皮肤。
    /// </summary>
    [ObservableProperty]
    public partial ICharacterSkin? SelectedSkin { get; set; }

    /// <summary>
    /// 获取或设置当前展示的图片地址。
    /// </summary>
    [ObservableProperty]
    public partial Uri ShownModImageUri { get; set; } = ImageHandlerService.StaticPlaceholderImageUri;

    /// <summary>
    /// 获取一个值，指示当前展示对象是否为已选中皮肤的角色。
    /// </summary>
    [MemberNotNullWhen(true, nameof(Character), nameof(SelectedSkin))]
    public bool IsCharacter => ShownModObject is ICharacter && Character != null && SelectedSkin != null;

    /// <summary>
    /// 获取或设置可改装对象是否已加载完成。
    /// </summary>
    [ObservableProperty]
    public partial bool IsModObjectLoaded { get; set; }

    /// <summary>
    /// 获取或设置已跟踪模组数量的显示文本。
    /// </summary>
    [ObservableProperty]
    public partial string TrackedModsCount { get; set; } = "~";

    /// <summary>
    /// 获取是否允许切换游戏内皮肤：角色拥有多个皮肤且未处于硬忙碌状态。
    /// </summary>
    public bool CanChangeInGameSkins => !IsHardBusy && IsCharacter && Character.Skins.Count > 1;

    /// <summary>
    /// 获取可选游戏内皮肤模板集合。
    /// </summary>
    public ObservableCollection<SelectCharacterTemplate> SelectableInGameSkins { get; } = new();

    private void InitCharacterCard(object parameter)
    {
        var internalName = ParseNavigationArg(parameter);

        var moddableObject = GameService.GetModdableObjectByIdentifier(internalName);

        if (moddableObject == null)
        {
            ErrorNavigateBack();
            return;
        }

        ShownModObject = moddableObject;
        ShownModImageUri = moddableObject.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;


        if (ShownModObject is ICharacter character)
        {
            Character = character;
            var skins = character.Skins.ToArray();
            SelectedSkin = skins.First();
            ShownModImageUri = SelectedSkin.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;

            // 为每个游戏内皮肤创建可选择的模板项

            foreach (var characterInGameSkin in skins)
            {
                var skinImage = characterInGameSkin.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;
                SelectableInGameSkins.Add(
                    new SelectCharacterTemplate(characterInGameSkin.DisplayName, characterInGameSkin.InternalName,
                        skinImage.ToString())
                );
            }

            // 默认选中标记为默认的皮肤，并优先使用其图片
            SelectedSkin = skins.First(skinVm => skinVm.IsDefault);

            if (SelectedSkin.ImageUri is not null)
                ShownModImageUri = SelectedSkin.ImageUri;

            //MoveModsFlyoutVM.SetActiveSkin(SelectedInGameSkin);
        }

        var modList = SkinManagerService.GetCharacterModListOrDefault(moddableObject.InternalName);

        if (modList is null)
        {
            ErrorNavigateBack();
            return;
        }

        _modList = modList;
        IsModObjectLoaded = true;
        OnModObjectLoaded?.Invoke(this, EventArgs.Empty);
    }


    /// <summary>
    /// 切换到指定的游戏内皮肤，并刷新上下文菜单与模组网格。
    /// </summary>
    /// <param name="characterTemplate">要切换到的皮肤模板。</param>
    [RelayCommand]
    private async Task SelectSkinAsync(SelectCharacterTemplate? characterTemplate)
    {
        if (characterTemplate is null || IsHardBusy)
            return;

        if (ShownModObject is not ICharacter character || SelectedSkin is null)
            return;


        // 已选中同一皮肤时无需重复处理
        if (SelectedSkin.InternalName.Equals(characterTemplate.InternalName))
            return;

        await CommandWrapperAsync(true, async () =>
        {
            var characterSkin = character.Skins.FirstOrDefault(skin =>
                skin.InternalName.Equals(characterTemplate.InternalName));


            if (characterSkin is null)
            {
                Logger.LogError("Could not find character skin {SkinName} for character {CharacterName}",
                    characterTemplate.DisplayName, ShownModObject.DisplayName);
                NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorWhileSwitchingCharacterSkin", "Error while switching character skin."), "",
                    TimeSpan.FromSeconds(5));
                return;
            }

            SelectedSkin = characterSkin;
            ShownModImageUri = SelectedSkin.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;

            //MoveModsFlyoutVM.SetActiveSkin(characterSkin);


            foreach (var selectableInGameSkin in SelectableInGameSkins)
                selectableInGameSkin.IsSelected = selectableInGameSkin.InternalName.Equals(
                    characterTemplate.InternalName,
                    StringComparison.OrdinalIgnoreCase);

            ContextMenuVM.ChangeSkin(CreateContext());
            await ModGridVM.OnChangeSkinAsync(CreateContext());
            AutoSelectFirstMod();
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// 导航到当前对象的模组总览页面。
    /// </summary>
    [RelayCommand]
    private void GoToModsOverview()
    {
        NavigationService.NavigateTo(typeof(ModsOverviewVM).FullName!, ShownModObject.InternalName);
    }

    /// <summary>
    /// 导航到当前对象的角色编辑页面。
    /// </summary>
    [RelayCommand]
    private void GoToCharacterEditScreen()
    {
        NavigationService.NavigateTo(typeof(CharacterManagerViewModel).FullName!, ShownModObject.InternalName);
    }

    /// <summary>
    /// 返回角色网格页面；若上一页已是角色页则直接回退，否则重新导航到角色列表。
    /// </summary>
    [RelayCommand]
    private void GoBackToGrid()
    {
        var gridLastStack = NavigationService.GetBackStackItems().LastOrDefault();

        if (gridLastStack is not null && gridLastStack.SourcePageType == typeof(CharactersPage))
        {
            NavigationService.GoBack();
            return;
        }

        NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!, ShownModObject.ModCategory);
    }

    private bool CanDisableAllMods => IsNotHardBusy && IsNotSoftBusy && IsNavigationFinished && ModGridVM.ModdableObjectHasAnyMods;

    /// <summary>
    /// 禁用当前对象的全部已启用模组；若任一模组无法切换则提示错误。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDisableAllMods))]
    private async Task DisableAllModsAsync()
    {
        var gridMods = ModGridVM.GetGridModsBackend();
        var modsToDisable = gridMods.Where(mod => mod.IsEnabled).ToArray();

        if (modsToDisable.Length == 0)
            return;

        var canDisableAllMods = modsToDisable.All(mod => mod.ToggleEnabledCommand.CanExecute(mod));

        if (!canDisableAllMods)
        {
            NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorWhileDisablingMods", "Error while disabling mods"), Localizer.GetLocalizedStringOrDefault("/Notifications/CouldNotDisableAllMods", "Could not disable all mods."),
                TimeSpan.FromSeconds(5));
            return;
        }

        await CommandWrapperAsync(true, async () =>
        {
            foreach (var mod in modsToDisable)
            {
                await mod.ToggleEnabledCommand.ExecuteAsync(mod);
            }
        }).ConfigureAwait(false);
    }

    private void UpdateTrackedMods() => TrackedModsCount = ModGridVM.TrackedMods.ToString();

    private ModDetailsPageContext CreateContext() => new(ShownModObject, SelectedSkin);
}