using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities.Mods.Helpers;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.GameBanana.Models;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.Core.Services.ModPresetService.Models;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Models;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Win32;
using Windows.Win32.Media.Audio;
using static JASM.ModManager.WinUI.Models.CloseRequestedArgs;
using Constants = JASM.ModManager.Core.Helpers.Constants;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// Mod 安装窗口的视图模型。负责选择 Mod 根目录、预览图片、填写名称/作者/链接等元数据，
/// 处理重名/覆盖/重命名安装，并在安装成功后更新预设与通知。
/// </summary>
public partial class ModInstallerVM : ObservableRecipient, INavigationAware, IDisposable
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>注入的日志记录器。</summary>
    [Inject]
    public partial ILogger<ModInstallerVM> Logger { get; set; }
    /// <summary>注入的图片处理服务，用于下载、复制、选择预览图片。</summary>
    [Inject]
    public partial ImageHandlerService ImageHandlerService { get; set; }
    /// <summary>注入的通用通知管理器。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>注入的 Mod 通知管理器，安装成功后添加 Mod 通知。</summary>
    [Inject]
    public partial ModNotificationManager ModNotificationManager { get; set; }
    /// <summary>注入的窗口管理服务，用于获取安装窗口及设置置顶。</summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    /// <summary>注入的本地设置服务，用于读写安装器偏好。</summary>
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    /// <summary>注入的 Mod 列表管理服务，用于查找重复/待更新的 Mod。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>注入的 Mod 扫描服务，供安装上下文推断模组根目录。</summary>
    [Inject]
    public partial ModCrawlerService ModCrawlerService { get; set; }
    /// <summary>注入的路径提供者，供安装上下文创建临时目录。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }
    /// <summary>注入的安装上下文日志记录器。</summary>
    [Inject]
    public partial ILogger<ModInstallation> ModInstallationLogger { get; set; }
    /// <summary>注入的 GameBanana 服务，用于根据链接获取 Mod 信息。</summary>
    [Inject]
    public partial GameBananaService GameBananaService { get; set; }
    /// <summary>注入的角色皮肤服务，用于推断新 Mod 对应的游戏内皮肤。</summary>
    [Inject]
    public partial CharacterSkinService CharacterSkinService { get; set; }
    /// <summary>注入的 Mod 设置服务，用于写入皮肤覆盖等设置。</summary>
    [Inject]
    public partial ModSettingsService ModSettingsService { get; set; }
    /// <summary>注入的预设服务，用于在安装后更新预设中的 Mod 条目。</summary>
    [Inject]
    public partial ModPresetService ModPresetService { get; set; }
    /// <summary>注入的 UI 线程调度接缝。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    // 未选择预览图片时使用的占位图
    private Uri PlaceholderImageUri => ImageHandlerService.PlaceholderImageUri;

    // 当前安装目标对应的角色 Mod 列表
    private ICharacterModList _characterModList = null!;
    // 已推断出的游戏内皮肤，用于判断需要禁用哪些 Mod
    private ICharacterSkin? _inGameSkin = null;
    // 安装窗口的 UI 线程调度队列
    private DispatcherQueue? _dispatcherQueue;
    // 安装选项（如更新已有 Mod）
    private InstallOptions? _installOptions;


    private IAsyncRelayCommand? _addModDialogCommand;

    /// <summary>主按钮（添加 Mod）绑定的命令，会根据是否重名切换到不同实现。</summary>
    public IAsyncRelayCommand AddModDialogCommand
    {
        get => _addModDialogCommand ??= new AsyncRelayCommand(AddModAsync, canExecute: canAddMod);
        set => SetProperty(ref _addModDialogCommand, value);
    }

    /// <summary>检测到同名 Mod、需要用户选择处理方式时触发。</summary>
    public event EventHandler? DuplicateModDialog;
    /// <summary>安装流程结束（无论成功或失败）时触发。</summary>
    public event EventHandler? InstallerFinished;
    /// <summary>请求关闭安装窗口时触发，携带关闭原因。</summary>
    public event EventHandler<CloseRequestedArgs>? CloseRequested;

    /// <summary>正在安装 Mod 所属角色的显示名称。</summary>
    [ObservableProperty]
    public partial string ModCharacterName { get; set; } = string.Empty;

    /// <summary>是否正在从 Mod 页面获取信息。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReRetrieveModInfoCommand))]
    public partial bool IsRetrievingModInfo { get; set; }

    /// <summary>上一次选中的 ShaderFixes 文件夹。</summary>
    [ObservableProperty]
    public partial FileSystemItem? LastSelectedShaderFixesFolder { get; set; }

    // 取消获取 Mod 信息/下载图片的令牌源
    private CancellationTokenSource _cts = new();
    private ModInstallation? _modInstallation;

    /// <summary>新 Mod 将使用的文件夹名称。</summary>
    [ObservableProperty]
    public partial string ModFolderName { get; set; } = string.Empty;

    // 与待安装 Mod 同名的已有 Mod
    private ISkinMod? _duplicateMod;

    /// <summary>已存在同名 Mod 的路径。</summary>
    [ObservableProperty]
    public partial Uri? DuplicateModPath { get; set; }

    /// <summary>已存在同名 Mod 的文件夹名称。</summary>
    [ObservableProperty]
    public partial string DuplicateModFolderName { get; set; } = string.Empty;
    /// <summary>已存在同名 Mod 的自定义名称。</summary>
    [ObservableProperty]
    public partial string DuplicateModCustomName { get; set; } = string.Empty;

    /// <summary>当前 Mod 预览图片的路径。</summary>
    [ObservableProperty]
    public partial Uri ModPreviewImagePath { get; set; } = null!;
    /// <summary>Mod 的自定义显示名称。</summary>
    [ObservableProperty]
    public partial string CustomName { get; set; } = string.Empty;

    /// <summary>Mod 页面链接，变化时会尝试自动获取 Mod 信息。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReRetrieveModInfoCommand))]
    public partial string ModUrl { get; set; } = string.Empty;

    /// <summary>Mod 作者。</summary>
    [ObservableProperty]
    public partial string Author { get; set; } = string.Empty;
    /// <summary>Mod 描述。</summary>
    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    /// <summary>待安装 Mod 的根目录树，供用户选择实际的 Mod 根目录。</summary>
    [ObservableProperty]
    public partial ObservableCollection<RootFolder> RootFolder { get; set; } = new();

    private const string AddRenameText = "Rename and Add mod";
    private const string AddReplaceText = "Overwrite old mod";
    /// <summary>主按钮显示的文本（重命名添加或覆盖旧 Mod）。</summary>
    [ObservableProperty]
    public partial string PrimaryButtonText { get; set; } = AddRenameText;

    /// <summary>是否覆盖已存在的同名 Mod。</summary>
    [ObservableProperty]
    public partial bool OverwriteExistingMod { get; set; }

    /// <summary>当前对话框主按钮是否可执行。</summary>
    [ObservableProperty]
    public partial bool CanExecuteDialogCommand { get; set; }

    /// <summary>安装后是否自动启用该 Mod。</summary>
    [ObservableProperty]
    public partial bool EnableThisMod { get; set; }
    /// <summary>安装窗口是否置顶。</summary>
    [ObservableProperty]
    public partial bool AlwaysOnTop { get; set; }

    /// <summary>更新已有 Mod 时，是否用新 Mod 替换预设中的旧条目。</summary>
    [ObservableProperty]
    public partial bool ReplaceModToUpdateInPreset { get; set; }
    /// <summary>处理重名 Mod 时，是否用新 Mod 替换预设中的旧条目。</summary>
    [ObservableProperty]
    public partial bool ReplaceDuplicateModInPreset { get; set; }

    /// <summary>当前是否为更新已有 Mod（而非新增）。</summary>
    public bool IsUpdatingMod => _installOptions?.ExistingModIdToUpdate is not null;
    // 正在被更新的旧 Mod
    private ISkinMod? _existingModToUpdate;

    /// <summary>根目录节点的图标字符。</summary>
    public string RootFolderIcon { get; } = "\uF89A";
    /// <summary>ShaderFixes 目录节点的图标字符。</summary>
    public string ShaderFixesFolderIcon { get; } = "\uE710";
    /// <summary>已选图片文件的图标字符。</summary>
    public string SelectedImageIcon { get; } = "\uE8B9";
    /// <summary>已选合并 ini 文件的图标字符。</summary>
    public string SelectedMergeIniIcon { get; } = "\uE8A5";

    /// <summary>上一次选中的 Mod 根目录项。</summary>
    [ObservableProperty]
    public partial FileSystemItem? LastSelectedRootFolder { get; set; }

    /// <summary>上一次选中的图片文件项。</summary>
    [ObservableProperty]
    public partial FileSystemItem? LastSelectedImageFile { get; set; }

    /// <summary>预览图片来源的描述文本。</summary>
    [ObservableProperty]
    public partial string ImageSource { get; set; } = "Auto";

    /// <summary>依赖注入完成后的初始化：设置占位预览图并订阅属性变更。</summary>
    partial void OnInjected()
    {
        ModPreviewImagePath = PlaceholderImageUri;
        PropertyChanged += OnPropertyChanged;
    }

    /// <summary>
    /// 初始化安装器：创建安装会话、构建目录树、读取安装器设置，并在后台尝试自动推断 Mod 根目录、预览图和元数据。
    /// </summary>
    /// <param name="characterModList">目标角色的 Mod 列表。</param>
    /// <param name="modToInstall">待安装 Mod 的源目录。</param>
    /// <param name="dispatcherQueue">安装窗口的 UI 调度队列，用于回到 UI 线程更新绑定属性。</param>
    /// <param name="inGameSkin">可选，预先确定的游戏内皮肤。</param>
    /// <param name="options">可选，安装选项（例如更新已有 Mod）。</param>
    public async Task InitializeAsync(ICharacterModList characterModList, DirectoryInfo modToInstall,
        DispatcherQueue dispatcherQueue, ICharacterSkin? inGameSkin = null, InstallOptions? options = null)
    {
        _characterModList = characterModList;
        ModCharacterName = characterModList.Character.DisplayName;
        _modInstallation = ModInstallation.Start(modToInstall, _characterModList, ModInstallationLogger,
            ModCrawlerService, SkinManagerService, PathProvider);
        _dispatcherQueue = dispatcherQueue;
        _installOptions = options;
        OnPropertyChanged(nameof(IsUpdatingMod));

        RootFolder.Clear();
        // 根节点构造会递归枚举整个目录树（最深层级 6），开销与文件数成正比，
        // 必须在后台线程构建，否则打开安装窗口时 UI 线程会被冻结。
        var rootFolder = await Task.Run(() => new RootFolder(modToInstall));
        RootFolder.Add(rootFolder);

        var installerSettings = await LocalSettingsService
            .ReadOrCreateSettingAsync<ModInstallerSettings>(ModInstallerSettings.Key);


        // 多 Mod 角色（如武器/滑翔翼）默认不自动启用，避免覆盖其他 Mod
        EnableThisMod = !_characterModList.Character.IsMultiMod && installerSettings.EnableModOnInstall;
        AlwaysOnTop = installerSettings.ModInstallerWindowOnTop;

        // 目录扫描与设置读取放到后台线程，避免阻塞 UI
        await Task.Run(async () =>
        {
            _existingModToUpdate = _installOptions?.ExistingModIdToUpdate is not null
                ? SkinManagerService.GetModById(_installOptions.ExistingModIdToUpdate.Value)
                : null;

            // 自动推断 Mod 根目录，并在 UI 线程选中对应节点
            var modDir = _modInstallation.AutoSetModRootFolder();
            if (modDir is not null)
            {
                var fileSystemItem = RootFolder.First().GetByPath(modDir.FullName);
                if (fileSystemItem is not null)
                    await dispatcherQueue.EnqueueAsync(async () =>
                    {
                        await SetRootFolderAsync(fileSystemItem);
                        if (LastSelectedRootFolder is not null)
                        {
                            LastSelectedRootFolder.IsExpanded = true;
                            LastSelectedRootFolder.IsSelected = true;
                        }
                    });
            }

            // 自动推断 ShaderFixes 目录
            var shaderFixesDir = _modInstallation.AutoSetShaderFixesFolder();
            if (shaderFixesDir is not null)
            {
                var fileSystemItem = RootFolder.First().GetByPath(shaderFixesDir.FullName);
                if (fileSystemItem is not null)
                    dispatcherQueue.TryEnqueue(() => { SetShaderFixesFolder(fileSystemItem); });
            }


            // 更新已有 Mod 时，复用其设置与预览图作为默认值
            if (_installOptions?.ExistingModIdToUpdate is not null &&
                SkinManagerService.GetModById(_installOptions.ExistingModIdToUpdate.Value) is { } oldModToUpdate)
            {
                var oldModSettings = await oldModToUpdate.Settings.TryReadSettingsAsync(true).ConfigureAwait(false);

                if (oldModSettings is not null)
                {
                    var oldImage = oldModSettings.ImagePath;
                    StorageFile? imageFile;
                    try
                    {
                        imageFile = await ImageHandlerService.CopyImageToTmpFolder(oldImage).ConfigureAwait(false);
                    }
                    catch (Exception e)
                    {
                        // 旧图片复制失败不影响安装流程，仅记录日志
                        Logger.LogError(e, "Failed to copy image from old mod");
                        imageFile = null;
                    }

                    dispatcherQueue.TryEnqueue(() =>
                    {
                        if (imageFile is not null)
                        {
                            ClearModPreviewImage();
                            ModPreviewImagePath = new Uri(imageFile.Path);
                            ImageSource = "Image from existing Mod";
                        }

                        CustomName = oldModSettings.CustomName ?? string.Empty;
                        Author = oldModSettings.Author ?? string.Empty;
                        Description = oldModSettings.Description ?? string.Empty;
                        ModUrl = oldModSettings.ModUrl?.ToString() ?? string.Empty;
                    });
                    return;
                }
            }


            // 在 Mod 目录中自动查找可用的预览图片
            var autoFoundImages = SkinModHelpers.DetectModPreviewImages(_modInstallation.ModFolder.FullName);

            if (autoFoundImages.Any())
                dispatcherQueue.TryEnqueue(() =>
                {
                    ModPreviewImagePath = autoFoundImages.First();
                    var fileSystemItem = RootFolder.FirstOrDefault()
                        ?.GetByPath(autoFoundImages.FirstOrDefault()?.LocalPath ?? "");
                    SetModPreviewImage(fileSystemItem);
                    ImageSource = "Local image found in new Mod";
                });

            if (options?.ModUrl is not null)
                dispatcherQueue.TryEnqueue(() => { ModUrl = options.ModUrl.ToString(); });
        }).ConfigureAwait(false);
    }

    /// <summary>监听自身属性变化，自动获取 Mod 信息并刷新对话框按钮状态。</summary>
    private async void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ModUrl))
        {
            // 名称/作者/图片已填写时不再重复请求，避免覆盖用户输入
            if (!CustomName.IsNullOrEmpty() && !Author.IsNullOrEmpty() && ModPreviewImagePath != PlaceholderImageUri)
                return;
            await GetModInfo(ModUrl);
        }
        else if (e.PropertyName == nameof(OverwriteExistingMod))
        {
            OnOverwriteExistingModChanged();
        }
        else if (e.PropertyName is nameof(ModFolderName) or
                 nameof(DuplicateModFolderName) or
                 nameof(CustomName) or
                 nameof(DuplicateModCustomName))
        {
            // 覆盖模式下无需校验新名称是否可用
            if (!OverwriteExistingMod)
                CanExecuteDialogCommand = canAddModAndRename();
            else
                CanExecuteDialogCommand = true;
        }
    }

    /// <summary>导航到安装窗口（无额外处理）。</summary>
    public Task OnNavigatedToAsync(object parameter)
    {
        return Task.CompletedTask;
    }

    /// <summary>离开窗口时释放安装会话。</summary>
    public void OnNavigatedFrom()
    {
        _modInstallation?.Dispose();
    }


    /// <summary>安装成功后的收尾工作：通知、启用/禁用 Mod、关闭窗口并添加 Mod 通知。</summary>
    private void SuccessfulInstall(ISkinMod newMod)
    {
        var modName = newMod.GetDisplayName();

        InstallerFinished?.Invoke(this, EventArgs.Empty);
        Logger.LogDebug("Mod {newModPath} was added to {modListPath}", newMod.FullPath,
            _characterModList.AbsModsFolderPath);
        NotificationManager.ShowNotification($"Mod '{modName}' installed",
            $"Mod '{modName}' ({newMod.Name}), was successfully added to {_characterModList.Character.DisplayName} ModList",
            TimeSpan.FromSeconds(5));

        if (EnableThisMod)
            Task.Run(() => EnableOnlyMod(newMod));
        else
        {
            Task.Run(() =>
            {
                if (_characterModList.Mods.Count == 0)
                    return;

                // 如果所有 Mod 都被禁用，或者除新 Mod 外没有其他 Mod，则为 false
                // 若角色已有其他启用的 Mod，则保持新 Mod 禁用，避免意外叠加
                var anyEnabled = _characterModList.Mods
                    .Where(entry => entry.Mod.Id != newMod.Id)
                    .Any(entry => entry.IsEnabled);

                if (anyEnabled)
                    DisableMod(newMod);
            });
        }

        // 回到安装窗口的 UI 线程请求关闭
        _dispatcherQueue?.TryEnqueue(() =>
        {
            CloseRequested?.Invoke(this, new CloseRequestedArgs(CloseReasons.Success));
        });

        // 在主窗口 UI 线程上添加 Mod 通知（总览页会展示该角标）
        UiDispatcher.EnqueueAsync(() =>
            ModNotificationManager.AddModNotification(new ModNotification()
            {
                ModId = newMod.Id,
                CharacterInternalName = _characterModList.Character.InternalName,
                ModCustomName = newMod.Settings.TryGetSettings(out var settings)
                    ? settings.CustomName ?? newMod.Name
                    : newMod.Name,
                ModFolderName = newMod.Name,
                ShowOnOverview = true,
                AttentionType = AttentionType.Added,
                Message = Localizer.GetLocalizedStringOrDefault("/Dialogs/ModWasSuccessfullyAdded", "Mod was successfully added")
            }));
    }


    // 仅允许选择文件夹，且不能与已选的根目录或 ShaderFixes 目录重复
    private bool _canSetRootFolder(object? fileSystemObject)
    {
        if (fileSystemObject is not FileSystemItem fileSystemItem || _modInstallation is null)
            return false;

        if (!fileSystemItem.IsFolder)
            return false;

        if (fileSystemItem.Path == LastSelectedRootFolder?.Path ||
            fileSystemItem.Path == LastSelectedShaderFixesFolder?.Path)
            return false;

        return true;
    }

    /// <summary>设置 Mod 的实际根目录，并从该目录读取已有的 Mod 设置作为默认值。</summary>
    [RelayCommand(CanExecute = nameof(_canSetRootFolder))]
    private async Task SetRootFolderAsync(object? fileSystemObject)
    {
        if (fileSystemObject is not FileSystemItem fileSystemItem || _modInstallation is null)
            return;

        if (!fileSystemItem.IsFolder)
            return;

        // 清除上一个根目录项的右侧图标
        if (LastSelectedRootFolder is not null)
            LastSelectedRootFolder.RightIcon = null;


        _modInstallation.SetRootModFolder(new DirectoryInfo(fileSystemItem.Path));
        var modSettings = await _modInstallation.TryReadModSettingsAsync();

        // 仅在用户尚未填写时，用 Mod 自带设置补齐字段
        if (modSettings is not null)
        {
            if (CustomName.IsNullOrEmpty())
                CustomName = modSettings.CustomName ?? string.Empty;
            if (Author.IsNullOrEmpty())
                Author = modSettings.Author ?? string.Empty;
            if (Description.IsNullOrEmpty())
                Description = modSettings.Description ?? string.Empty;
            if (ModUrl.IsNullOrEmpty())
                ModUrl = modSettings.ModUrl?.ToString() ?? string.Empty;
        }

        fileSystemItem.RightIcon = RootFolderIcon;
        LastSelectedRootFolder = fileSystemItem;
        AddModCommand.NotifyCanExecuteChanged();
    }


    // ShaderFixes 目录选择目前被禁用
    private bool _canSetShaderFixesFolder(object? fileSystemObject)
    {
        //TODO: 之后再启用
        return false;

        //if (fileSystemObject is not FileSystemItem fileSystemItem || _modInstallation is null)
        //    return false;

        //if (!fileSystemItem.IsFolder)
        //    return false;

        //if (fileSystemItem.Path == LastSelectedRootFolder?.Path ||
        //    fileSystemItem.Path == LastSelectedShaderFixesFolder?.Path)
        //    return false;

        //return true;
    }

    /// <summary>设置 ShaderFixes 目录（功能目前未启用）。</summary>
    [RelayCommand(CanExecute = nameof(_canSetShaderFixesFolder))]
    private void SetShaderFixesFolder(object? fileSystemObject)
    {
        //TODO: 之后再启用
        return;
        //if (fileSystemObject is not FileSystemItem fileSystemItem || _modInstallation is null)
        //    return;

        //if (!fileSystemItem.IsFolder)
        //    return;

        //if (LastSelectedShaderFixesFolder is not null)
        //    LastSelectedShaderFixesFolder.RightIcon = null;

        //_modInstallation.SetShaderFixesFolder(new DirectoryInfo(fileSystemItem.Path));
        //fileSystemItem.RightIcon = ShaderFixesFolderIcon;
        //LastSelectedShaderFixesFolder = fileSystemItem;
    }

    // 仅允许选择受支持格式的图片文件，且不能与已选图片重复
    private bool _canSetModPreviewImage(object? fileSystemObject)
    {
        if (fileSystemObject is not FileSystemItem fileSystemItem || _modInstallation is null || !fileSystemItem.IsFile)
            return false;

        if (!Constants.SupportedImageExtensions.Contains(Path.GetExtension(fileSystemItem.Name)))
            return false;

        if (fileSystemItem.Path == LastSelectedImageFile?.Path)
            return false;

        return true;
    }

    /// <summary>将选中的图片文件设为 Mod 预览图。</summary>
    [RelayCommand(CanExecute = nameof(_canSetModPreviewImage))]
    private void SetModPreviewImage(object? fileSystemObject)
    {
        if (fileSystemObject is not FileSystemItem fileSystemItem || _modInstallation is null || !fileSystemItem.IsFile)
            return;

        if (!Constants.SupportedImageExtensions.Contains(Path.GetExtension(fileSystemItem.Name)))
            return;

        ModPreviewImagePath = new Uri(fileSystemItem.Path);
        fileSystemItem.RightIcon = SelectedImageIcon;
        if (LastSelectedImageFile is not null)
        {
            LastSelectedImageFile.RightIcon = null;
        }

        LastSelectedImageFile = fileSystemItem;
        ImageSource = "Local image selected from new Mod";
    }

    /// <summary>清除当前预览图，恢复为占位图。</summary>
    [RelayCommand]
    private void ClearModPreviewImage()
    {
        ModPreviewImagePath = PlaceholderImageUri;
        if (LastSelectedImageFile is not null)
        {
            LastSelectedImageFile.RightIcon = null;
            LastSelectedImageFile = null;
        }

        ImageSource = "Manual";
    }

    // 仅当预览图不是占位图且文件存在时才允许复制
    private bool _canCopyImage()
    {
        return ModPreviewImagePath != PlaceholderImageUri &&
               File.Exists(ModPreviewImagePath.LocalPath);
    }

    /// <summary>将当前预览图复制到系统剪贴板。</summary>
    [RelayCommand(CanExecute = nameof(_canCopyImage))]
    private async Task CopyImageAsync()
    {
        await ImageHandlerService
            .CopyImageToClipboardAsync(await StorageFile.GetFileFromPathAsync(ModPreviewImagePath.LocalPath))
            .ConfigureAwait(false);
    }


    // 剪贴板中包含位图或存储项时才允许粘贴
    private bool _canPasteModImage()
    {
        var package = Clipboard.GetContent();

        if (package is null)
            return false;

        if (package.Contains(StandardDataFormats.Bitmap))
            return true;

        if (!package.Contains(StandardDataFormats.StorageItems))
            return false;

        return true;
    }

    /// <summary>从剪贴板读取图片作为 Mod 预览图。</summary>
    [RelayCommand(CanExecute = nameof(_canPasteModImage))]
    private async Task PasteModImageAsync()
    {
        Uri? imageUri;
        try
        {
            imageUri = await ImageHandlerService.GetImageFromClipboardAsync();
            ImageSource = "Manual";
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed retrieve image from clipboard");
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedRetrieveImageFromClipboard", "Failed retrieve image from clipboard"), e.Message,
                TimeSpan.FromSeconds(5));
            return;
        }

        if (imageUri is not null)
        {
            ModPreviewImagePath = imageUri;
            if (LastSelectedImageFile is not null)
            {
                LastSelectedImageFile.RightIcon = null;
                LastSelectedImageFile = null;
            }
        }
    }

    /// <summary>弹出文件选择器，手动选择 Mod 预览图。</summary>
    [RelayCommand]
    private async Task PickImageAsync()
    {
        var window = WindowManagerService.GetWindow(_characterModList);

        var imageUri = await ImageHandlerService.PickImageAsync(window: window);
        if (imageUri is null || !File.Exists(imageUri.Path))
            return;


        ModPreviewImagePath = new Uri(imageUri.Path);
        ImageSource = "Manual";
        if (LastSelectedImageFile is not null)
        {
            LastSelectedImageFile.RightIcon = null;
            LastSelectedImageFile = null;
        }
    }


    // 仅当安装会话已创建时才允许添加
    [MemberNotNullWhen(true, nameof(_modInstallation))]
    private bool canAddMod()
    {
        if (_modInstallation is null)
            return false;

        return true;
    }

    /// <summary>添加 Mod；若存在同名 Mod 则弹出重名对话框，否则直接安装。</summary>
    [RelayCommand(CanExecute = nameof(canAddMod))]
    private async Task AddModAsync()
    {
        if (!canAddMod())
            return;

        var skinModDupe = _modInstallation.AnyDuplicateName();

        if (skinModDupe is not null)
        {
            // 记录重复 Mod 信息，并准备“重命名后添加”的命令供对话框使用
            _duplicateMod = skinModDupe;
            DuplicateModFolderName = ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(skinModDupe.Name);
            DuplicateModPath = new Uri(skinModDupe.FullPath);
            OverwriteExistingMod = false;
            skinModDupe.Settings.TryGetSettings(out var skinSettings);

            if (skinSettings is not null && !skinSettings.CustomName.IsNullOrEmpty())
            {
                DuplicateModCustomName = skinSettings.CustomName;
            }

            ModFolderName = _modInstallation.ModFolder.Name;

            AddModDialogCommand = new AsyncRelayCommand(AddModAndRenameAsync, canExecute: canAddModAndRename);
            DuplicateModDialog?.Invoke(this, EventArgs.Empty);
            return;
        }

        try
        {
            var skinMod = await Task.Run(() => _modInstallation.AddModAsync(GetModOptions()));

            await Task.Run(() => HandleModPresetsAsync(skinMod));

            SuccessfulInstall(skinMod);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to add mod");
            ErrorOccurred(e);
        }
        finally
        {
            Finally();
        }
    }

    /// <summary>用新 Mod 覆盖已存在的同名 Mod。</summary>
    private async Task AddModAndReplaceAsync()
    {
        if (_modInstallation is null)
            return;

        if (_duplicateMod is null)
            return;

        try
        {
            var modOptions = GetModOptions(ModFolderName);
            var skinMod = await Task.Run(() => _modInstallation.AddAndReplaceAsync(_duplicateMod, modOptions));
            SuccessfulInstall(skinMod);

            await Task.Run(() => HandleModPresetsAsync(skinMod));
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to add mod");
            ErrorOccurred(e);
        }
        finally
        {
            Finally();
        }
    }

    /// <summary>根据用户选择，将新 Mod 替换预设中的重复 Mod 或待更新 Mod。</summary>
    private async Task HandleModPresetsAsync(ISkinMod newMod)
    {
        // 两个选项都勾选或都未勾选时无需处理
        if (ReplaceDuplicateModInPreset && ReplaceModToUpdateInPreset)
            return;

        if (!ReplaceDuplicateModInPreset && !ReplaceModToUpdateInPreset)
            return;

        ISkinMod? oldMod = null;

        if (ReplaceDuplicateModInPreset)
        {
            oldMod = _duplicateMod;
        }
        else if (ReplaceModToUpdateInPreset && _installOptions?.ExistingModIdToUpdate != null && _existingModToUpdate?.Id == _installOptions.ExistingModIdToUpdate.Value)
        {
            oldMod = _existingModToUpdate;
        }

        try
        {
            if (oldMod is not null)
                await ReplaceModInPresetAsync(newMod, oldMod).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // 预设更新失败不应影响 Mod 安装结果
            Logger.LogError(e, "An uncaught exception occurred while updating mod entries in presets");
            return;
        }
    }

    /// <summary>在所有可写预设中，将旧 Mod 条目替换为新 Mod，并向用户汇报结果。</summary>
    private async Task ReplaceModInPresetAsync(ISkinMod newMod, ISkinMod oldMod)
    {
        // oldMod 此时可能已被删除
        // 新 Mod 和旧 Mod 也可能已被重命名

        var readOnlyPresets = new List<ModPreset>();

        ModPreset[] presets;
        try
        {
            // 只读预设无法修改，单独收集以便在结果中提示用户
            presets = ModPresetService.GetPresets()
                .Where(p => p.Mods.Any(m => m.ModId == oldMod.Id))
                .Where(p =>
                {
                    var isReadOnly = p.IsReadOnly;

                    if (isReadOnly)
                        readOnlyPresets.Add(p);

                    return !isReadOnly;
                }).ToArray();
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to get presets");

            NotificationManager.ShowNotification(
                Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToGetPresetsCouldNotAutomaticallyUpdateModEntriesInPre", "Failed to get presets, could not automatically update mod entries in presets"), e.Message,
                TimeSpan.FromSeconds(5));

            return;
        }

        var presetsUpdated = new List<ModPreset>();
        foreach (var modPreset in presets)
        {
            try
            {
                var oldModEntry = modPreset.Mods.FirstOrDefault(m => m.ModId == oldMod.Id);
                if (oldModEntry is null)
                    continue;

                // 尽量沿用旧 Mod 缓存的偏好设置
                var modPreferences = oldMod.Settings.TryGetSettings(out var cachedModSettings)
                    ? cachedModSettings.Preferences
                    : null;

                await ModPresetService.ReplaceModEntryAsync(modPreset.Name, newMod.Id, oldMod.Id, modPreferences);
                presetsUpdated.Add(modPreset);
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Failed to update preset {presetName}", modPreset.Name);

                NotificationManager.ShowNotification(
                    $"Failed to update preset {modPreset.Name}, could not automatically update mod entries in preset. Please check your presets manually",
                    e.Message, TimeSpan.FromSeconds(5));
                return;
            }
        }

        var readOnlyPresetsWithMod = readOnlyPresets
            .Where(preset => preset.Mods.Any(mod => mod.ModId == oldMod.Id))
            .ToArray();

        // Mod 不在任何预设中
        if (readOnlyPresetsWithMod.Length == 0 && presetsUpdated.Count == 0)
            return;

        // 只读预设未更新时，提示为常驻通知（不限时长）
        var readOnlyPresetsMessage = readOnlyPresetsWithMod.Length == 0
            ? ""
            : "The following presets were not updated due to being read-only: " +
              string.Join(", ", readOnlyPresets.Select(p => p.Name));

        TimeSpan? notificationDuration = readOnlyPresetsMessage.Any() ? null : TimeSpan.FromSeconds(6);

        var presetsUpdatedMessage = presetsUpdated.Count == 0
            ? ""
            : "The mod was updated in the following presets: " +
              string.Join(", ", presets.Select(p => p.Name)) + "\n" +
              readOnlyPresetsMessage;

        var notification = new SimpleNotification(
            title: presetsUpdated.Count == 0 ? "Mod was not updated for any presets" : "Mod was updated for presets",
            message: presetsUpdatedMessage,
            notificationDuration);

        NotificationManager.ShowNotification(notification);
    }

    // 校验两个新名称非空、不相同且不与现有 Mod 文件夹冲突
    [MemberNotNullWhen(true, nameof(_modInstallation), nameof(_duplicateMod))]
    private bool canAddModAndRename()
    {
        if (_modInstallation is null)
            return false;

        if (ModFolderName.IsNullOrEmpty() || DuplicateModFolderName.IsNullOrEmpty())
            return false;

        if (ModFolderName.Equals(DuplicateModFolderName, StringComparison.OrdinalIgnoreCase))
            return false;

        if (_duplicateMod is null)
            return false;


        // 新名称若与旧名称不同，需确保不与角色下其他 Mod 重名
        if (!ModFolderHelpers.FolderNameEquals(DuplicateModFolderName, _duplicateMod.Name))
            foreach (var skinEntry in _characterModList.Mods)
            {
                if (ModFolderHelpers.FolderNameEquals(skinEntry.Mod.Name, DuplicateModFolderName))
                    return false;
            }

        if (!ModFolderHelpers.FolderNameEquals(ModFolderName, _modInstallation.ModFolder.Name))
            foreach (var skinEntry in _characterModList.Mods)
            {
                if (ModFolderHelpers.FolderNameEquals(skinEntry.Mod.Name, ModFolderName))
                    return false;
            }


        return true;
    }

    /// <summary>为新 Mod 与旧 Mod 指定新名称后执行安装。</summary>
    private async Task AddModAndRenameAsync()
    {
        if (!canAddModAndRename())
            return;
        try
        {
            var modOptions = GetModOptions(ModFolderName);
            var skinMod = await Task.Run(() => _modInstallation.RenameAndAddAsync(modOptions,
                _duplicateMod, DuplicateModFolderName, DuplicateModCustomName));
            SuccessfulInstall(skinMod);

            await Task.Run(() => HandleModPresetsAsync(skinMod));
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to add mod");
            ErrorOccurred(e);
        }
        finally
        {
            Finally();
        }
    }


    // 仅当链接是合法的 gamebanana.com HTTPS 地址时才允许重新获取信息
    private bool _canRetrieveModInfo()
    {
        return !IsRetrievingModInfo && !ModUrl.IsNullOrEmpty() &&
               Uri.TryCreate(ModUrl, UriKind.Absolute, out var modPageUrl) &&
               (modPageUrl.Scheme == Uri.UriSchemeHttps &&
                modPageUrl.Host.Equals("gamebanana.com", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>强制重新从 Mod 页面获取名称、作者与预览图。</summary>
    [RelayCommand(CanExecute = nameof(_canRetrieveModInfo))]
    private async Task ReRetrieveModInfo()
    {
        await GetModInfo(ModUrl, overrideCurrent: true).ConfigureAwait(false);
    }


    // 已获取的 Mod 页面信息缓存，避免重复请求同一链接
    private readonly Dictionary<Uri, ModPageInfo> _modPageDataCache = new();

    /// <summary>
    /// 根据 GameBanana 链接获取 Mod 信息，并在字段为空（或指定覆盖）时填充名称、作者、预览图。
    /// </summary>
    /// <param name="url">Mod 页面链接。</param>
    /// <param name="overrideCurrent">是否覆盖用户已填写的内容。</param>
    private async Task GetModInfo(string url, bool overrideCurrent = false)
    {
        if (url.IsNullOrEmpty() || IsRetrievingModInfo)
            return;

        var isValidUrl = Uri.TryCreate(url, UriKind.Absolute, out var modPageUrl) &&
                         (modPageUrl.Scheme == Uri.UriSchemeHttps &&
                          modPageUrl.Host.Equals("gamebanana.com", StringComparison.OrdinalIgnoreCase));

        if (!isValidUrl || modPageUrl is null)
            return;

        IsRetrievingModInfo = true;
        var ct = _cts.Token;
        try
        {
            if (!_modPageDataCache.TryGetValue(modPageUrl, out var modInfo))
            {
                modInfo = await Task.Run(() => GameBananaService.GetModInfoAsync(modPageUrl, ct), ct);

                _modPageDataCache.Add(modPageUrl, modInfo);
            }

            if ((overrideCurrent || CustomName.IsNullOrEmpty()) && !modInfo.ModName.IsNullOrEmpty())
                CustomName = modInfo.ModName;

            if ((overrideCurrent || Author.IsNullOrEmpty()) && !modInfo.AuthorName.IsNullOrEmpty())
                Author = modInfo.AuthorName;

            if (ModPreviewImagePath == PlaceholderImageUri || overrideCurrent)
            {
                var newImageUrl = modInfo.PreviewImages?.FirstOrDefault();

                try
                {
                    if (newImageUrl is not null)
                    {
                        var newImage = await Task.Run(() => ImageHandlerService.DownloadImageAsync(newImageUrl, ct),
                            ct);
                        ModPreviewImagePath = new Uri(newImage.Path);
                        ImageSource = "GB Mod Thumbnail";
                        if (LastSelectedImageFile is not null)
                        {
                            LastSelectedImageFile.RightIcon = null;
                            LastSelectedImageFile = null;
                        }
                    }
                }
                catch (Exception e)
                {
                    // 图片下载失败不影响其他信息的填充
                    Logger.LogError(e, "Failed to download image");
                    NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToDownloadImageFromModUrl", "Failed to download image from modUrl"), e.Message,
                        TimeSpan.FromSeconds(5));
                }
            }
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to retrieve mod info");
        }
        finally
        {
            IsRetrievingModInfo = false;
        }
    }

    /// <summary>切换“覆盖旧 Mod”选项时，同步主按钮文本与命令实现。</summary>
    private void OnOverwriteExistingModChanged()
    {
        if (OverwriteExistingMod)
        {
            PrimaryButtonText = AddReplaceText;
            AddModDialogCommand = new AsyncRelayCommand(AddModAndReplaceAsync);
            CanExecuteDialogCommand = true;
        }
        else
        {
            PrimaryButtonText = AddRenameText;
            AddModDialogCommand = new AsyncRelayCommand(AddModAndRenameAsync, canExecute: canAddModAndRename);
            CanExecuteDialogCommand = canAddModAndRename();
        }
    }

    // 将界面上的字段整理为安装选项；未选择图片时传 null 而不是占位图
    private AddModOptions GetModOptions(string? newModFolderName = null)
    {
        return new AddModOptions
        {
            NewModFolderName = newModFolderName,
            ModName = CustomName,
            ModUrl = ModUrl,
            Author = Author,
            Description = Description,
            ModImage = ModPreviewImagePath == PlaceholderImageUri ? null : ModPreviewImagePath
        };
    }

    /// <summary>释放安装会话并取消进行中的异步操作。</summary>
    public void Dispose()
    {
        _modInstallation?.Dispose();
        _modInstallation = null;
        if (_cts.IsCancellationRequested)
            return;
        _cts.Cancel();
        _cts.Dispose();
    }

    // 安装失败时：播放系统提示音、显示通知并请求关闭窗口（携带异常）
    private void ErrorOccurred(Exception e)
    {
        InstallerFinished?.Invoke(this, EventArgs.Empty);

        // 异步播放系统星号提示音，不阻塞当前线程
        PInvoke.PlaySound("SystemAsterisk", null,
            SND_FLAGS.SND_ASYNC | SND_FLAGS.SND_ALIAS | SND_FLAGS.SND_NODEFAULT);

        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccurred", "An error occurred"),
            Localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccurredWhileAddingTheModSeeLogsForMoreDetails", "An error occurred while adding the mod. See logs for more details"),
            TimeSpan.FromSeconds(10));

        CloseRequested?.Invoke(this, new CloseRequestedArgs(CloseReasons.Error, e));
    }


    /// <summary>切换“安装后启用 Mod”选项，并保存到安装器设置。</summary>
    [RelayCommand]
    private async Task EnableOnlyToggleAsync()
    {
        EnableThisMod = !EnableThisMod;

        var settings = await LocalSettingsService
            .ReadOrCreateSettingAsync<ModInstallerSettings>(ModInstallerSettings.Key)
            .ConfigureAwait(false);
        settings.EnableModOnInstall = EnableThisMod;
        await LocalSettingsService.SaveSettingAsync(ModInstallerSettings.Key, settings)
            .ConfigureAwait(false);
    }

    /// <summary>切换窗口置顶，保存设置并应用到当前窗口。</summary>
    [RelayCommand]
    private async Task ToggleAlwaysOnTopAsync()
    {
        var settings = await LocalSettingsService
            .ReadOrCreateSettingAsync<ModInstallerSettings>(ModInstallerSettings.Key)
            .ConfigureAwait(false);
        settings.ModInstallerWindowOnTop = AlwaysOnTop;
        await LocalSettingsService.SaveSettingAsync(ModInstallerSettings.Key, settings)
            .ConfigureAwait(false);

        var window = WindowManagerService.GetWindow(_characterModList);

        _dispatcherQueue?.TryEnqueue(() => window?.SetIsAlwaysOnTop(AlwaysOnTop));
    }

    /// <summary>启用新安装的 Mod，并禁用同一皮肤下其他已启用的 Mod。</summary>
    private async Task EnableOnlyMod(ISkinMod installedMod)
    {
        // 单皮肤角色（或非角色对象）无法区分皮肤，直接禁用其他所有已启用的 Mod
        if (_characterModList.Character is ICharacter { Skins.Count: <= 1 } ||
            _characterModList.Character is not ICharacter character)
        {
            var enabledMods = _characterModList.Mods
                .Where(mod => mod.IsEnabled && mod.Mod.Id != installedMod.Id).ToArray();
            foreach (var mod in enabledMods)
            {
                DisableMod(mod.Mod);
            }

            EnableMod(installedMod);

            Logger.LogDebug("Disabled {disabledMods} and enabled {enabledMod}",
                string.Join(',', enabledMods.Select(mod => mod.Mod.Name)),
                installedMod.Name);
            return;
        }

        var detectedSkin = await CharacterSkinService.GetFirstSkinForModAsync(installedMod, character)
            .ConfigureAwait(false);

        if (_inGameSkin is null)
        {
            if (detectedSkin is not null)
            {
                _inGameSkin = detectedSkin;
            }
            else
            {
                // 无法判断目标皮肤时不做任何禁用，避免误伤其他 Mod
                NotificationManager.QueueNotification("Could not determine skin for new mod",
                    "JASM could not determine what ingame skin this mod is for, therefore it can't determine what mods to disable.");
                return;
            }
        }

        // 仅禁用同一游戏内皮肤上的其他 Mod
        var disabledMods = new List<ISkinMod>();
        await foreach (var skinMod in CharacterSkinService.GetModsForSkinAsync(_inGameSkin).ConfigureAwait(false))
        {
            if (skinMod.Id == installedMod.Id)
                continue;
            DisableMod(skinMod);
            disabledMods.Add(skinMod);
        }

        // 推断出的皮肤与目标皮肤不一致时，写入皮肤覆盖设置使 Mod 生效到正确皮肤
        if (detectedSkin is not null && !detectedSkin.InternalNameEquals(_inGameSkin.InternalName))
        {
            var skinOverrideResult = await ModSettingsService
                .SetCharacterSkinOverrideLegacy(installedMod.Id, _inGameSkin.InternalName)
                .ConfigureAwait(false);

            if (skinOverrideResult is JasmError skinOverrideError)
                Logger.LogWarning("Failed to set skin override for mod {ModName}: {Error}", installedMod.Name,
                    skinOverrideError.Message);
        }


        EnableMod(installedMod);


        Logger.LogDebug("Disabled {disabledMods} and enabled {enabledMod}, also set skin override for mod to {SkinName}",
            string.Join(',', disabledMods.Select(mod => mod.Name)),
            installedMod.Name, _inGameSkin.InternalName.Id);
    }

    /// <summary>切换是否用新 Mod 替换预设中的重复 Mod（两者互斥）。</summary>
    [RelayCommand]
    private void ToggleReplaceDuplicateModInPreset()
    {
        ReplaceDuplicateModInPreset = !ReplaceDuplicateModInPreset;
        ReplaceModToUpdateInPreset = false;
    }

    /// <summary>切换是否用新 Mod 替换预设中的待更新 Mod（两者互斥）。</summary>
    [RelayCommand]
    private void ToggleReplaceModToUpdateInPreset()
    {
        ReplaceModToUpdateInPreset = !ReplaceModToUpdateInPreset;
        ReplaceDuplicateModInPreset = false;
    }


    // 若 Mod 当前为启用状态则禁用
    private void DisableMod(ISkinMod mod)
    {
        if (_characterModList.IsModEnabled(mod))
            _characterModList.DisableMod(mod.Id);
    }

    // 若 Mod 当前为禁用状态则启用
    private void EnableMod(ISkinMod mod)
    {
        if (!_characterModList.IsModEnabled(mod))
            _characterModList.EnableMod(mod.Id);
    }

    // 操作结束后将主窗口切到前台
    private void Finally()
    {
        UiDispatcher.TryEnqueue(() =>
        {
            WindowManagerService.MainWindow.BringToFront();
        });
    }
}

/// <summary>安装器目录树的根节点，枚举根目录下的文件系统项。</summary>
public partial class RootFolder : ObservableObject
{
    private readonly DirectoryInfo _folder;
    /// <summary>根目录的完整路径。</summary>
    public string Path => _folder.FullName;
    /// <summary>根目录名称。</summary>
    public string Name => _folder.Name;

    /// <summary>基于目录创建根节点，并枚举其直接子项。</summary>
    public RootFolder(DirectoryInfo folder)
    {
        _folder = folder;
        _folder.EnumerateFileSystemInfos().ForEach(fse => FileSystemItems.Add(new FileSystemItem(fse)));
    }

    /// <summary>根目录下的直接子项。</summary>
    [ObservableProperty]
    public partial ObservableCollection<FileSystemItem> FileSystemItems { get; set; } = new();

    /// <summary>在子树中按路径查找文件系统项（忽略大小写）。</summary>
    public FileSystemItem? GetByPath(string path)
    {
        foreach (var fileSystemItem in FileSystemItems)
        {
            if (fileSystemItem.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
                return fileSystemItem;

            var fs = fileSystemItem.GetByPath(path);

            if (fs is not null)
                return fs;
        }

        return null;
    }
}

/// <summary>安装器目录树中的文件/文件夹节点。</summary>
public partial class FileSystemItem : ObservableObject
{
    private readonly FileSystemInfo _fileSystemInfo;
    /// <summary>文件/文件夹的完整路径。</summary>
    public string Path => _fileSystemInfo.FullName;
    /// <summary>文件/文件夹的名称。</summary>
    public string Name => _fileSystemInfo.Name;

    /// <summary>是否为文件夹。</summary>
    public bool IsFolder => _fileSystemInfo is DirectoryInfo;

    /// <summary>是否为文件。</summary>
    public bool IsFile => _fileSystemInfo is FileInfo;

    /// <summary>树节点是否展开。</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>树节点是否被选中。</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>子项集合。</summary>
    [ObservableProperty]
    public partial ObservableCollection<FileSystemItem> FileSystemItems { get; set; } = new();


    /// <summary>左侧图标字符。</summary>
    [ObservableProperty]
    public partial string? LeftIcon { get; set; }
    /// <summary>右侧图标字符，用于标记已选中的根目录/图片等。</summary>
    [ObservableProperty]
    public partial string? RightIcon { get; set; }

    /// <summary>
    /// 创建文件系统项；文件夹会递归展开子项。
    /// </summary>
    /// <param name="fileSystemInfo">对应的文件系统信息。</param>
    /// <param name="recursionCount">当前递归深度，用于限制展开层级。</param>
    public FileSystemItem(FileSystemInfo fileSystemInfo, int recursionCount = 0)
    {
        _fileSystemInfo = fileSystemInfo;

        // 仅第一层默认展开
        if (recursionCount < 1)
        {
            IsExpanded = true;
        }

        // 限制递归深度，防止目录过大或存在符号链接时无限展开
        if (recursionCount > 5)
        {
            return;
        }

        if (fileSystemInfo is DirectoryInfo dir)
        {
            LeftIcon = "\uE8B7";
            dir.EnumerateFileSystemInfos()
                .ForEach(fse => FileSystemItems.Add(new FileSystemItem(fse, recursionCount + 1)));
        }
    }

    /// <summary>在子树中按路径查找文件系统项（忽略大小写）。</summary>
    public FileSystemItem? GetByPath(string path)
    {
        foreach (var fileSystemItem in FileSystemItems)
        {
            if (fileSystemItem.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
                return fileSystemItem;

            var found = fileSystemItem.GetByPath(path);
            if (found != null)
                return found;
        }

        return null;
    }
}