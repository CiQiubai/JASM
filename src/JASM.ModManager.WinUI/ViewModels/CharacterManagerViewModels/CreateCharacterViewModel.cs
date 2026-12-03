using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.GamesService.Requests;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;
using static JASM.ModManager.WinUI.Helpers.Extensions;

namespace JASM.ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 「创建角色」页面的视图模型：收集并校验表单数据，
/// 调用游戏服务创建自定义角色（或生成角色 JSON 导出），并在成功后跳转回角色管理页。
/// </summary>
public partial class CreateCharacterViewModel : ObservableObject
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>皮肤（模组）管理服务，用于为新角色启用模组列表。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>游戏数据服务，提供可修改对象、元素列表以及角色创建能力。</summary>
    [Inject]
    public partial IGameService GameService { get; set; }
    /// <summary>应用路径提供者，用于创建存放导出图片的临时目录。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }
    /// <summary>通知管理器，用于向用户展示操作结果或错误提示。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>图片处理服务，负责剪贴板取图、选择图片以及占位图。</summary>
    [Inject]
    public partial ImageHandlerService ImageHandlerService { get; set; }
    /// <summary>导航服务，创建完成后跳转到角色管理页。</summary>
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<CreateCharacterViewModel> Logger { get; set; }

    /// <summary>
    /// 窗口管理服务，用于按主窗口尺寸约束对话框并获取 XamlRoot。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    // 缓存全部可修改对象（角色与皮肤），供表单初始化使用
    private List<IModdableObject> _allModObjects = new();

    /// <summary>表示角色是否已创建完成；完成后将禁用保存/导出命令。</summary>
    public bool IsFinished { get; private set; }

    /// <summary>创建角色的表单模型，包含名称、元素、稀有度、图片、关键词等字段。</summary>
    public CreateCharacterForm Form { get; } = new();
    /// <summary>输入框中待添加的关键词文本。</summary>
    [ObservableProperty]
    public partial string NewKeyNameInput { get; set; } = string.Empty;

    /// <summary>当前选中的元素，变化时会同步写入表单的 Element 字段。</summary>
    [ObservableProperty]
    public partial ElementItemVM SelectedElement { get; set; }
    /// <summary>可选元素列表（含 "None" 表示无元素）。</summary>
    public ObservableCollection<ElementItemVM> Elements { get; } = new();

    /// <summary>
    /// 依赖注入完成后调用：加载可修改对象与元素列表、初始化表单，
    /// 并注册属性变更回调以保持表单与命令可用状态同步。
    /// </summary>
    partial void OnInjected()
    {
        _allModObjects = GameService.GetAllModdableObjects(GetOnly.Both);
        var elements = GameService.GetElements();

        Form.Initialize(_allModObjects, elements);

        Elements.AddRange(elements.Select(e => new ElementItemVM(e.InternalName, e.DisplayName)));

        // 默认选中 "None"，即角色不带元素属性
        SelectedElement = Elements.First(e => e.InternalName.Equals("None", StringComparison.OrdinalIgnoreCase));
        Form.Element.Value = SelectedElement.InternalName;

        // 界面选择元素后，把内部名回写到表单
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SelectedElement))
                Form.Element.Value = SelectedElement.InternalName;
        };

        // 表单有效性或脏标记变化时，重新评估保存/导出命令是否可执行
        Form.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(CreateCharacterForm.IsValid) or nameof(CreateCharacterForm.AnyFieldDirty))
            {
                SaveCharacterCommand.NotifyCanExecuteChanged();
                ExportCharacterCommand.NotifyCanExecuteChanged();
            }
        };
    }


    /// <summary>占位命令：当前不执行任何操作。</summary>
    [RelayCommand]
    private async Task CopyCharacterToClipboardAsync()
    {
        return;
    }

    /// <summary>游戏服务配置文件是否存在，决定能否打开自定义角色 JSON 文件。</summary>
    private bool CanOpenCustomCharacterJsonFile => File.Exists(GameService.GameServiceSettingsFilePath);

    /// <summary>用系统默认程序打开自定义角色 JSON 配置文件，便于手动编辑。</summary>
    [RelayCommand(CanExecute = nameof(CanOpenCustomCharacterJsonFile))]
    private async Task OpenCustomCharacterJsonFile()
    {
        if (!CanOpenCustomCharacterJsonFile)
            return;

        var settingsFile = await StorageFile.GetFileFromPathAsync(GameService.GameServiceSettingsFilePath);

        await Launcher.LaunchFileAsync(settingsFile);
    }

    /// <summary>表单有效、存在未保存修改且尚未创建完成时才允许保存。</summary>
    private bool CanSaveCharacter() => Form is { IsValid: true, AnyFieldDirty: true } && !IsFinished;

    /// <summary>校验表单并创建自定义角色，随后启用其模组列表并跳转到角色管理页。</summary>
    [RelayCommand(CanExecute = nameof(CanSaveCharacter))]
    private async Task SaveCharacterAsync()
    {
        Form.ValidateAllFields();
        if (!Form.IsValid)
            return;

        var createCharacterRequest = NewCharacterRequest();

        ICharacter character;
        try
        {
            character = await Task.Run(() => GameService.CreateCharacterAsync(createCharacterRequest));
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to create character");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToCreateCharacter", "Failed to create character"), e.Message, null);
            return;
        }

        // 角色已创建成功；若启用模组列表失败，仅提示用户，不再回滚角色
        try
        {
            await Task.Run(() => SkinManagerService.EnableModListAsync(character));
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to enable mod list for character");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/CharacterCreatedButFailedToEnableModListForCharacter", "Character created, but failed to enable mod list for character"), e.Message, null);
            return;
        }

        IsFinished = true;
        NavigationService.NavigateTo(typeof(CharacterManagerViewModel).FullName!, character.InternalName);
        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/CharacterCreated", "Character created"), $"Character '{character.DisplayName}' was created successfully", null);
    }

    #region ImageCommands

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

    /// <summary>清除已选图片，恢复为默认占位图。</summary>
    [RelayCommand]
    private void ClearImage() => Form.Image.Value = ImageHandlerService.StaticPlaceholderImageUri;

    /// <summary>通过文件选择器挑选图片；不复制到临时目录，直接引用原路径。</summary>
    [RelayCommand]
    private async Task SelectImageAsync()
    {
        var image = await ImageHandlerService.PickImageAsync(copyToTmpFolder: false);
        if (image is not null && Uri.TryCreate(image.Path, UriKind.Absolute, out var imagePath))
            Form.Image.Value = imagePath;
    }

    #endregion

    #region Keys

    /// <summary>把输入框中的关键词去空格后加入列表（忽略大小写去重）。</summary>
    [RelayCommand]
    private void AddNewKey()
    {
        var newKey = NewKeyNameInput.Trim();
        if (newKey.IsNullOrEmpty())
            return;

        if (Form.Keys.Items.Contains(newKey, StringComparer.OrdinalIgnoreCase))
            return;

        Form.Keys.Items.Add(newKey);
        NewKeyNameInput = string.Empty;
    }

    /// <summary>从关键词列表中移除指定项。</summary>
    [RelayCommand]
    private void RemoveKey(string key)
    {
        Form.Keys.Items.Remove(key);
    }

    #endregion

    /// <summary>表单有效且存在未保存修改时才允许导出 JSON。</summary>
    private bool CanExportCharacter() => Form is { IsValid: true, AnyFieldDirty: true };

    /// <summary>
    /// 校验表单并生成角色 JSON 导出，在对话框中展示；
    /// 用户选择复制时写入剪贴板，并额外把角色图片放到临时目录中打开。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportCharacter))]
    private async Task ExportCharacterAsync()
    {
        Form.ValidateAllFields();
        if (!Form.IsValid)
            return;


        var createCharacterRequest = NewCharacterRequest();

        var json = "";
        ICharacter character;
        try
        {
            var exportResult = await Task.Run(() => GameService.CreateJsonCharacterExportAsync(createCharacterRequest));
            json = exportResult.json;
            character = exportResult.character;
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to create json export");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToCreateJsonExport", "Failed to create json export"), e.Message, null);
            return;
        }


        var content = new ScrollViewer()
        {
            Content = new TextBlock()
            {
                Text = json,
                IsTextSelectionEnabled = true,
                Margin = new Thickness(4)
            }
        };


        // 按主窗口尺寸的 50% 高度、70% 宽度约束对话框内容区
        var dialogHeight = WindowManagerService.MainWindow.Height * 0.5;
        var dialogWidth = WindowManagerService.MainWindow.Width * 0.7;
        var contentWrapper = new StackPanel()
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
            Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/CharacterModelJsonExport", "Character Model Json Export"),
            Content = contentWrapper,
            PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/CopyToClipboardAndClose", "Copy to clipboard and Close"),
            CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Close", "Close"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = WindowManagerService.MainWindow.Content.XamlRoot,
            Resources =
            {
                ["ContentDialogMaxWidth"] = 8000,
                ["ContentDialogMaxHeight"] = 4000
            }
        };

        var result = await characterModelDialog.ShowAsync();

        // 仅当用户点击「复制并关闭」时才继续执行复制逻辑
        if (result != ContentDialogResult.Primary)
            return;

        DataPackage package = new();
        package.SetText(json);
        Clipboard.SetContent(package);

        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/CharacterJsonCopiedToClipboard", "Character json copied to clipboard"), "", null);

        // 没有有效图片时，无需再打开临时图片目录
        if (createCharacterRequest.Image is null || !File.Exists(createCharacterRequest.Image.LocalPath))
            return;

        await Task.Run(async () =>
        {
            // 把角色图片复制到新建的临时目录，并用资源管理器打开，方便用户一并保存
            var imageFolder = PathProvider.CreateTempDirectory();

            var imageFilePath = createCharacterRequest.Image.LocalPath;

            var tmpImageFilePath = Path.Combine(imageFolder.FullName, character.InternalName + Path.GetExtension(imageFilePath));

            File.Copy(imageFilePath, tmpImageFilePath, true);

            await Launcher.LaunchFolderAsync(await StorageFolder.GetFolderFromPathAsync(imageFolder.FullName));
        }).ConfigureAwait(false);
    }

    /// <summary>把当前表单字段转换为创建角色请求；未填写显示名时回退使用内部名。</summary>
    private CreateCharacterRequest NewCharacterRequest()
    {
        var internalName = new InternalName(Form.InternalName.Value);
        var displayName = Form.DisplayName.Value.Trim();
        var modFilesName = Form.ModFilesName.Value.Trim().ToLowerInvariant();
        var keys = Form.Keys.Items.Select(k => k.Trim().ToLowerInvariant()).ToArray();
        var releaseDate = Form.ReleaseDate.Value.Date;
        var isMultiMod = Form.IsMultiMod.Value;

        var createCharacterRequest = new CreateCharacterRequest()
        {
            InternalName = internalName,
            DisplayName = displayName.IsNullOrEmpty() ? Form.InternalName.Value.Trim() : displayName,
            ModFilesName = modFilesName,
            Image = Form.Image.Value == ImageHandlerService.StaticPlaceholderImageUri ? null : Form.Image.Value,
            Rarity = Form.Rarity.Value,
            Element = Form.Element.Value,
            Class = null,
            Keys = keys,
            ReleaseDate = releaseDate,
            IsMultiMod = isMultiMod
        };

        return createCharacterRequest;
    }

    /// <summary>元素下拉项：保存元素内部名与用于界面展示的显示文本。</summary>
    public class ElementItemVM(string internalName, string displayText)
    {
        /// <summary>元素的内部名，写入角色数据时使用。</summary>
        public string InternalName { get; } = internalName;
        /// <summary>用于界面显示的文本（通常是本地化后的名称）。</summary>
        public string DisplayText { get; } = displayText;

        /// <summary>让 ComboBox 等控件直接显示 <see cref="DisplayText"/>。</summary>
        public override string ToString() => DisplayText;
    }
}