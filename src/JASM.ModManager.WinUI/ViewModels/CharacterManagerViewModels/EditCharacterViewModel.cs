using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.GamesService.Requests;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.ViewModels.CharacterManagerViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 「编辑角色」页面的视图模型：加载指定角色的当前状态（模组列表、启用状态、可编辑字段），
/// 并支持保存/回退修改、启用/禁用角色、删除自定义角色以及恢复默认设置。
/// </summary>
public partial class EditCharacterViewModel : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>游戏数据服务，用于读取角色、可修改对象以及应用角色覆盖设置。</summary>
    [Inject]
    public partial IGameService GameService { get; set; }
    /// <summary>皮肤（模组）管理服务，用于读取、启用或禁用角色的模组列表。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<EditCharacterViewModel> Logger { get; set; }
    /// <summary>通知管理器，用于向用户展示操作结果或错误提示。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>图片处理服务，负责剪贴板取图、选择图片以及占位图。</summary>
    [Inject]
    public partial ImageHandlerService ImageHandlerService { get; set; }
    /// <summary>导航服务，用于跳转到角色详情页或返回角色管理页。</summary>
    [Inject]
    public partial INavigationService NavigationService { get; set; }

    /// <summary>
    /// 窗口管理服务，用于按主窗口尺寸约束对话框并获取 XamlRoot。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    // 当前正在编辑的角色，在 OnNavigatedTo 中根据导航参数解析后赋值
    private ICharacter _character = null!;


    /// <summary>角色模组文件夹的 URI；角色被禁用时指向全局活动模组文件夹。</summary>
    [ObservableProperty]
    public partial Uri ModFolderUri { get; set; } = null!;
    /// <summary>角色模组文件夹的本地路径字符串。</summary>
    [ObservableProperty]
    public partial string ModFolderString { get; set; } = "";
    /// <summary>角色已安装模组数量的文本；角色被禁用时显示为 "-"。</summary>
    [ObservableProperty]
    public partial string ModsCount { get; set; }
    /// <summary>输入框中待添加的关键词文本。</summary>
    [ObservableProperty]
    public partial string KeyToAddInput { get; set; } = string.Empty;

    /// <summary>当前角色是否为用户自定义角色。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotCustomCharacter))]
    public partial bool IsCustomCharacter { get; set; }

    /// <summary>是否为非自定义（游戏内置）角色，供界面绑定取反使用。</summary>
    public bool IsNotCustomCharacter => !IsCustomCharacter;

    /// <summary>角色的启用/禁用及自定义状态，用于控制各操作按钮的可用性。</summary>
    public CharacterStatus CharacterStatus { get; } = new();

    /// <summary>编辑角色的表单模型，保存用户尚未提交的修改。</summary>
    public EditCharacterForm Form { get; } = new();

    /// <summary>当前角色的模组列表（用于展示）。</summary>
    public ObservableCollection<ModModel> Mods { get; } = new();


    /// <summary>依赖注入完成后调用，订阅表单变更以刷新命令可用状态。</summary>
    partial void OnInjected()
    {
        Form.PropertyChanged += NotifyAllCommands;
    }


    /// <summary>
    /// 导航进入本页时调用：解析角色标识、加载模组列表与角色状态，并用当前角色初始化表单。
    /// </summary>
    /// <param name="parameter">角色标识，通常为内部名字符串或 <see cref="InternalName"/>。</param>
    public Task OnNavigatedToAsync(object parameter)
    {
        // 参数类型不符合预期时记录错误，并回退到第一个角色
        if (parameter is not string internalName)
        {
            Logger.LogError($"Invalid parameter type, {parameter}");
            internalName = GameService.GetCharacters().First().InternalName;
        }

        // 导航参数也可能直接传入 InternalName 对象
        if (parameter is InternalName id)
            internalName = id;


        var character = GameService.GetCharacterByIdentifier(internalName, true);

        // 找不到对应角色时同样回退到第一个角色，避免页面崩溃
        if (character is null)
        {
            Logger.LogError($"Invalid character identifier, {internalName}");
            character = GameService.GetCharacters().First();
        }

        _character = character;
        IsCustomCharacter = _character.IsCustomModObject;
        CharacterStatus.SetIsCustomCharacter(_character.IsCustomModObject);

        // 不在禁用列表中的角色视为已启用，可读取其专属模组列表
        if (!GameService.GetDisabledCharacters().Contains(character))
        {
            CharacterStatus.SetEnabled(true);
            var modList = SkinManagerService.GetCharacterModList(_character);
            ModFolderUri = new Uri(modList.AbsModsFolderPath);
            ModFolderString = ModFolderUri.LocalPath;
            ModsCount = modList.Mods.Count.ToString();
            Mods.AddRange(modList.Mods.Select(m => ModModel.FromMod(m.Mod)));
        }
        else
        {
            // 角色被禁用时没有专属模组列表，仅指向全局活动模组文件夹
            CharacterStatus.SetEnabled(false);
            ModFolderUri = new Uri(SkinManagerService.ActiveModsFolderPath);
            ModFolderString = ModFolderUri.LocalPath;
            ModsCount = "-";
        }


        var allModObjects = GameService.GetAllModdableObjects(GetOnly.Both);

        Form.Initialize(character, allModObjects);
        NotifyAllCommands();
        return Task.CompletedTask;
    }

    /// <summary>导航离开本页时调用；当前无需清理任何资源。</summary>
    public void OnNavigatedFrom()
    {
    }

    /// <summary>把输入框中的关键词规范化（去空格、转小写）后加入表单列表，忽略大小写去重。</summary>
    [RelayCommand]
    private void AddKey()
    {
        KeyToAddInput = KeyToAddInput.Trim().ToLowerInvariant();
        var existingKeys = Form.Keys.Items.ToList();

        if (string.IsNullOrWhiteSpace(KeyToAddInput))
            return;

        if (existingKeys.Contains(KeyToAddInput, StringComparer.OrdinalIgnoreCase))
            return;

        Form.Keys.Items.Add(KeyToAddInput);
        KeyToAddInput = string.Empty;
        NotifyAllCommands();
    }

    /// <summary>从表单关键词列表中移除指定项，并刷新命令可用状态。</summary>
    [RelayCommand]
    private void RemoveKey(string key)
    {
        Form.Keys.Items.Remove(key);
        NotifyAllCommands();
    }


    #region ImageCommands

    /// <summary>通过文件选择器挑选图片作为角色图片。</summary>
    [RelayCommand]
    private async Task PickImage()
    {
        var image = await ImageHandlerService.PickImageAsync(copyToTmpFolder: false);

        if (image is null || !File.Exists(image.Path))
            return;

        Form.Image.Value = new Uri(image.Path);
    }

    /// <summary>从剪贴板读取图片并填入表单；剪贴板无图片时给出提示。</summary>
    [RelayCommand]
    private async Task PasteImageAsync()
    {
        try
        {
            var image = await ImageHandlerService.GetImageFromClipboardAsync();
            if (image is not null)
                Form.Image.Value = image;
            else
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToPasteImage", "Failed to paste image"), Localizer.GetLocalizedStringOrDefault("/Notifications/NoImageFoundInClipboard", "No image found in clipboard"), null);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to paste image");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToPasteImage", "Failed to paste image"), ex.Message, null);
        }
    }

    /// <summary>清除已选图片：内置角色回退到其默认图片，没有默认图片时使用占位图。</summary>
    [RelayCommand]
    private void ClearImage() => Form.Image.Value = _character.DefaultCharacter.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;

    /// <summary>通过文件选择器选择图片，并把绝对路径转换为 <see cref="Uri"/> 写入表单。</summary>
    [RelayCommand]
    private async Task SelectImageAsync()
    {
        var image = await ImageHandlerService.PickImageAsync(copyToTmpFolder: false);
        if (image is not null && Uri.TryCreate(image.Path, UriKind.Absolute, out var imagePath))
            Form.Image.Value = imagePath;
    }

    #endregion

    /// <summary>仅当角色为内置角色、当前已启用且没有未保存修改时才允许禁用。</summary>
    private bool CanDisableCharacter() => !_character.IsCustomModObject && CharacterStatus.IsEnabled && !AnyChanges();

    /// <summary>
    /// 弹出确认对话框后禁用角色；用户可勾选同时删除该角色的模组文件夹。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDisableCharacter))]
    private async Task DisableCharacter()
    {
        // 删除文件夹默认不勾选，避免误删用户文件
        var deleteFolderCheckBox = new CheckBox()
        {
            Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/DeleteCharacterFolderAndItsContentsMods",
                "Delete Character folder and its contents/Mods?\nFiles will be permanently deleted!"),
            IsChecked = false
        };

        var dialogContent = new StackPanel()
        {
            Children =
            {
                new TextBlock()
                {
                    Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/DisableCharacterConfirmText",
                        "Are you sure you want to disable this character? " +
                        "This will not remove the character, but JASM will no longer recognize the character. " +
                        "Character can be reactivated later. " +
                        "This will be executed immediately on pressing yes"),
                    TextWrapping = TextWrapping.WrapWholeWords,
                    Margin = new Thickness(0, 0, 0, 8)
                },
                deleteFolderCheckBox
            }
        };


        var disableDialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/DisableCharacter", "Disable Character"),
            Content = dialogContent,
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/YesDisableThisCharacter", "Yes, disable this character"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/No", "No"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = WindowManagerService.MainWindow.Content.XamlRoot
        };

        var result = await disableDialog.ShowAsync();

        // 用户未确认时不做任何变更
        if (result != ContentDialogResult.Primary)
            return;

        Logger.LogInformation(
            $"Disabling character {_character.InternalName} with deleteFolder={deleteFolderCheckBox.IsChecked}");
        var deleteFolder = deleteFolderCheckBox.IsChecked ?? false;
        // 禁用涉及文件系统操作，放到线程池执行以免阻塞 UI 线程
        await Task.Run(async () =>
        {
            await GameService.DisableCharacterAsync(_character).ConfigureAwait(false);
            await SkinManagerService.DisableModListAsync(_character, deleteFolder).ConfigureAwait(false);
        });
        ResetState();
    }


    /// <summary>仅当角色为自定义角色、当前已启用且表单无未保存修改时才允许删除。</summary>
    private bool CanDeleteCustomCharacter() => _character.IsCustomModObject && CharacterStatus.IsEnabled && !Form.AnyFieldDirty;

    /// <summary>
    /// 弹出确认对话框后删除自定义角色（并可选删除其模组文件夹），完成后返回角色管理页。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDeleteCustomCharacter))]
    private async Task DeleteCustomCharacterAsync()
    {
        // 删除文件夹默认不勾选，避免误删用户文件
        var deleteFolderCheckBox = new CheckBox()
        {
            Content = Localizer.GetLocalizedStringOrDefault("/Dialogs/DeleteCustomCharacterFolderAndItsContentsMods",
                "Delete Custom Character folder and its contents/Mods?\nFiles will be permanently deleted!"),
            IsChecked = false
        };

        var dialogContent = new StackPanel()
        {
            Children =
            {
                new TextBlock()
                {
                    Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/DeleteCustomCharacterConfirmText",
                        "Are you sure you want to delete this custom character? " +
                        "This will remove the character, and JASM will no longer recognize the character. " +
                        "This will be executed immediately on pressing yes"),
                    TextWrapping = TextWrapping.WrapWholeWords,
                    Margin = new Thickness(0, 0, 0, 8)
                },
                deleteFolderCheckBox
            }
        };


        var disableDialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/DeleteCustomCharacter", "Delete Custom Character"),
            Content = dialogContent,
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/YesDeleteThisCustomCharacter", "Yes, delete this custom character"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/No", "No"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = WindowManagerService.MainWindow.Content.XamlRoot
        };

        var result = await disableDialog.ShowAsync();

        // 用户未确认时不做任何变更
        if (result != ContentDialogResult.Primary)
            return;


        Logger.LogInformation($"Deleting custom character {_character.InternalName}");
        var deleteFolder = deleteFolderCheckBox.IsChecked ?? false;
        await Task.Run(async () =>
        {
            await GameService.DeleteCustomCharacterAsync(_character.InternalName).ConfigureAwait(false);
            await SkinManagerService.DisableModListAsync(_character, deleteFolder).ConfigureAwait(false);
        });

        // 角色已不存在，清空导航栈后返回角色管理页
        NavigationService.NavigateTo(typeof(CharacterManagerViewModel).FullName!, new object(), clearNavigation: true);
        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/CustomCharacterDeleted", "Custom Character Deleted"), $"Custom Character '{_character.DisplayName}' was deleted successfully", null);
    }

    /// <summary>仅当角色为内置角色、当前已禁用且没有未保存修改时才允许启用。</summary>
    private bool CanEnableCharacter() => !_character.IsCustomModObject && CharacterStatus.IsDisabled && !AnyChanges();

    /// <summary>弹出确认对话框后重新启用角色，并重新加载其模组列表。</summary>
    [RelayCommand(CanExecute = nameof(CanEnableCharacter))]
    private async Task EnableCharacter()
    {
        var dialogContent = new TextBlock()
        {
            Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/EnableCharacterConfirmText",
                "Are you sure you want to enable this character? " +
                "This will be executed immediately on pressing yes"),
            TextWrapping = TextWrapping.WrapWholeWords,
            Margin = new Thickness(0, 0, 0, 8)
        };

        var enableDialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/EnableCharacter", "Enable Character"),
            Content = dialogContent,
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/YesEnableThisCharacter", "Yes, enable this character"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/No", "No"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = WindowManagerService.MainWindow.Content.XamlRoot
        };

        var result = await enableDialog.ShowAsync();

        if (result != ContentDialogResult.Primary)
            return;

        Logger.LogInformation($"Enabling character {_character.InternalName}");

        await GameService.EnableCharacterAsync(_character);
        await SkinManagerService.EnableModListAsync(_character);
        ResetState();
    }

    /// <summary>跳转到当前角色的详情页。</summary>
    [RelayCommand]
    private void GoToCharacter()
    {
        NavigationService.NavigateToCharacterDetails(_character.InternalName);
    }

    /// <summary>存在未保存且有效的修改时才允许保存。</summary>
    private bool CanSaveChanges() => Form.AnyFieldDirty && Form.IsValid;

    /// <summary>无实际逻辑的占位命令，仅用于在其他位置触发保存按钮的可用状态刷新。</summary>
    [RelayCommand(CanExecute = nameof(CanSaveChanges))]
    private void DummySave()
    {
    }

    /// <summary>
    /// 校验表单并保存修改：自定义角色走自定义角色编辑接口，内置角色则写入角色覆盖设置。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveChanges))]
    private async Task SaveChangesAsync()
    {
        Logger.LogDebug($"Saving changes to character {_character.InternalName}");
        Form.ValidateAllFields();

        if (!AnyChanges() || !Form.IsValid)
            return;

        try
        {
            await InternalSaveChangesAsync();
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to save changes to character");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToSaveChangesToCharacter", "Failed to save changes to character"), e.Message, null);
            return;
        }


        ResetState();

        return;

        // 本地函数：只提交发生过变更且校验通过的字段；NewValue.Set 表示“显式设置该值”
        async Task InternalSaveChangesAsync()
        {
            // 自定义角色：直接修改角色定义本身
            if (_character.IsCustomModObject)
            {
                var editRequest = new EditCustomCharacterRequest();

                if (Form.DisplayName.IsDirty)
                {
                    Debug.Assert(Form.DisplayName.IsValid);
                    editRequest.DisplayName = NewValue<string>.Set(Form.DisplayName.Value.Trim());
                }

                if (Form.IsMultiMod.IsDirty)
                {
                    Debug.Assert(Form.IsMultiMod.IsValid);
                    editRequest.IsMultiMod = NewValue<bool>.Set(Form.IsMultiMod.Value);
                }

                if (Form.Image.IsDirty)
                {
                    Debug.Assert(Form.Image.IsValid);
                    // 占位图表示不使用自定义图片，因此提交 null
                    var image = Form.Image.Value == ImageHandlerService.StaticPlaceholderImageUri ? null : Form.Image.Value;
                    editRequest.Image = NewValue<Uri?>.Set(image);
                }

                if (Form.Keys.IsDirty)
                {
                    Debug.Assert(Form.Keys.IsValid);
                    editRequest.Keys = NewValue<string[]>.Set(Form.Keys.Items.ToArray());
                }


                Debug.Assert(editRequest.AnyValuesSet);
                await Task.Run(() => GameService.EditCustomCharacterAsync(_character.InternalName, editRequest)).ConfigureAwait(false);
            }
            else
            {
                // 内置角色：写入覆盖设置（Override），不改动游戏原始数据
                var overrideRequest = new OverrideCharacterRequest();

                if (Form.DisplayName.IsDirty)
                {
                    Debug.Assert(Form.DisplayName.IsValid);
                    overrideRequest.DisplayName = NewValue<string>.Set(Form.DisplayName.Value.Trim());
                }

                if (Form.IsMultiMod.IsDirty)
                {
                    Debug.Assert(Form.IsMultiMod.IsValid);
                    overrideRequest.IsMultiMod = NewValue<bool>.Set(Form.IsMultiMod.Value);
                }

                if (Form.Image.IsDirty)
                {
                    Debug.Assert(Form.Image.IsValid);
                    // 与占位图或角色默认图一致时提交 null，表示清除图片覆盖
                    var image = Form.Image.Value == ImageHandlerService.StaticPlaceholderImageUri
                                || Form.Image.Value == _character.DefaultCharacter.ImageUri
                        ? null
                        : Form.Image.Value;
                    overrideRequest.Image = NewValue<Uri?>.Set(image);
                }

                if (Form.Keys.IsDirty)
                {
                    Debug.Assert(Form.Keys.IsValid);
                    overrideRequest.Keys = NewValue<string[]>.Set(Form.Keys.Items.ToArray());
                }

                Debug.Assert(overrideRequest.AnyValuesSet);
                await Task.Run(() => GameService.SetCharacterOverrideAsync(_character, overrideRequest)).ConfigureAwait(false);
            }
        }
    }


    /// <summary>存在未保存修改时才允许回退。</summary>
    private bool CanRevertChanges() => AnyChanges();

    /// <summary>丢弃表单中的未保存修改，重新加载角色状态。</summary>
    [RelayCommand(CanExecute = nameof(CanRevertChanges))]
    private void RevertChanges()
    {
        Logger.LogDebug($"Reverting draft changes to character {_character.InternalName}");
        ResetState();
    }

    /// <summary>仅内置角色支持恢复默认（清除覆盖设置）。</summary>
    private bool CanResetCharacterToDefault() => !_character.IsCustomModObject;

    /// <summary>清除该角色在 JASM 中保存的覆盖设置，恢复为游戏默认值（无确认对话框，点击即执行）。</summary>
    [RelayCommand(CanExecute = nameof(CanResetCharacterToDefault))]
    private async Task ResetCharacterToDefaultAsync()
    {
        Logger.LogInformation($"Resetting character {_character.InternalName} to default");
        await GameService.ResetOverrideForCharacterAsync(_character);
        ResetState();
    }

    /// <summary>清空已加载的模组列表，并以当前角色重新执行一遍页面初始化逻辑。</summary>
    private void ResetState()
    {
        Mods.Clear();
        // 初始化逻辑本身是同步的，这里只需忽略返回的已完成 Task
        _ = OnNavigatedToAsync(_character.InternalName.Id);
        NotifyAllCommands();
    }

    /// <summary>表单中是否存在未保存的修改。</summary>
    private bool AnyChanges() => Form.AnyFieldDirty;

    /// <summary>刷新所有命令的可用状态；兼作表单 PropertyChanged 事件处理器。</summary>
    private void NotifyAllCommands(object? sender = null, PropertyChangedEventArgs? propertyChangedEventArgs = null)
    {
        DummySaveCommand.NotifyCanExecuteChanged();
        DisableCharacterCommand.NotifyCanExecuteChanged();
        EnableCharacterCommand.NotifyCanExecuteChanged();
        SaveChangesCommand.NotifyCanExecuteChanged();
        RevertChangesCommand.NotifyCanExecuteChanged();
        ResetCharacterToDefaultCommand.NotifyCanExecuteChanged();
        DeleteCustomCharacterCommand.NotifyCanExecuteChanged();
    }


    /// <summary>以只读对话框展示当前角色对象的完整 JSON，便于排查问题。</summary>
    [RelayCommand]
    private async Task ShowCharacterModelAsync()
    {
        // 按运行时实际类型序列化，否则只会输出 ICharacter 接口上声明的成员；
        // 角色对象图较大，序列化放到后台线程，避免阻塞 UI 线程
        var character = _character;
        var json = await Task.Run(() => JsonSerializer.Serialize(character, character.GetType(), Json.Options));


        var content = new ScrollViewer()
        {
            Content = new TextBlock()
            {
                Text = json,
                TextWrapping = TextWrapping.WrapWholeWords,
                IsTextSelectionEnabled = true,
                Margin = new Thickness(4)
            }
        };


        // 内容区按主窗口尺寸的 50% 高度、70% 宽度设置
        var dialogHeight = WindowManagerService.MainWindow.Height * 0.5;
        var dialogWidth = WindowManagerService.MainWindow.Width * 0.7;
        var contentWrapper = new Grid()
        {
            MinHeight = dialogHeight,
            MinWidth = dialogWidth,
            Children =
            {
                content
            }
        };

        var characterModelDialog = new ContentDialog
        {
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/CharacterModel", "Character Model"),
            Content = contentWrapper,
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Close", "Close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = WindowManagerService.MainWindow.Content.XamlRoot,
            Resources =
            {
                ["ContentDialogMaxWidth"] = 8000,
                ["ContentDialogMaxHeight"] = 4000
            }
        };

        await characterModelDialog.ShowAsync();
    }
}

/// <summary>角色的状态描述：是否为自定义角色，以及当前是启用还是禁用。</summary>
public class CharacterStatus : ObservableObject
{
    private bool _isCustomCharacter;
    /// <summary>是否为用户自定义角色。</summary>
    public bool IsCustomCharacter => _isCustomCharacter;
    private bool _isEnabled;

    /// <summary>角色当前是否处于启用状态。</summary>
    public bool IsEnabled => _isEnabled;

    private bool _isDisabled;

    /// <summary>角色当前是否处于禁用状态（始终与 <see cref="IsEnabled"/> 相反）。</summary>
    public bool IsDisabled => _isDisabled;

    /// <summary>已启用且不是自定义角色（可用于禁用操作）。</summary>
    public bool IsEnabledAndNotCustomCharacter => IsEnabled && !IsCustomCharacter;

    /// <summary>已禁用且不是自定义角色（可用于启用操作）。</summary>
    public bool IsDisabledAndNotCustomCharacter => IsDisabled && !IsCustomCharacter;


    /// <summary>设置角色是否为自定义角色，并通知相关派生属性。</summary>
    /// <param name="isCustomCharacter">是否自定义角色。</param>
    public void SetIsCustomCharacter(bool isCustomCharacter)
    {
        SetProperty(ref _isCustomCharacter, isCustomCharacter, nameof(IsCustomCharacter));
        OnPropertyChanged(nameof(IsDisabledAndNotCustomCharacter));
        OnPropertyChanged(nameof(IsEnabledAndNotCustomCharacter));
    }

    /// <summary>设置角色的启用状态，同时同步相反的禁用状态。</summary>
    /// <param name="enabled">是否启用。</param>
    public void SetEnabled(bool enabled)
    {
        SetProperty(ref _isEnabled, enabled, nameof(IsEnabled));
        SetProperty(ref _isDisabled, !enabled, nameof(IsDisabled));
        OnPropertyChanged(nameof(IsDisabledAndNotCustomCharacter));
        OnPropertyChanged(nameof(IsEnabledAndNotCustomCharacter));
    }
}