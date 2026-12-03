using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;

/// <summary>
/// 详情页右侧模组详情面板的视图模型，负责加载并编辑模组的名称、图片、URL 与按键切换配置。
/// </summary>
public sealed partial class ModPaneVM
    : ObservableRecipient, IRecipient<ModChangedMessage>
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial ModSettingsService ModSettingsService { get; set; }
    [Inject]
    public partial ImageHandlerService ImageHandler { get; set; }
    [Inject]
    public partial ILogger<ModPaneVM> Logger { get; set; }

    /// <summary>窗口管理服务，用于给文件选择器绑定主窗口句柄。</summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    // 串行化模组加载与命令执行，避免并发读写同一模组设置
    private readonly AsyncLock _loadModLock = new();
    private CancellationToken _cancellationToken = new();
    private DispatcherQueue _dispatcherQueue = null!;

    /// <summary>
    /// 获取面板是否已完成初始化。
    /// </summary>
    public bool IsInitialized { get; private set; }

    /// <summary>
    /// 获取或设置忙碌状态协调器。
    /// </summary>
    public BusySetter BusySetter { get; set; } = null!;


    /// <summary>
    /// 获取或设置面板是否处于只读状态（未加载模组时只读）。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotReadOnly))]
    public partial bool IsReadOnly { get; set; } = true;

    /// <summary>
    /// 获取或设置当前是否正在编辑模组名称。
    /// </summary>
    [ObservableProperty]
    public partial bool IsEditingModName { get; set; }

    /// <summary>
    /// 获取面板是否可编辑。
    /// </summary>
    public bool IsNotReadOnly => !IsReadOnly;

    private Guid? _loadedModId;
    private CharacterSkinEntry? _loadedMod;

    /// <summary>
    /// 获取是否已成功加载模组。
    /// </summary>
    [MemberNotNullWhen(true, nameof(_loadedModId), nameof(_loadedMod))]
    public bool IsModLoaded => _loadedModId != null && ModModel.IsLoaded && _loadedMod != null;

    /// <summary>
    /// 获取或设置当前展示的模组字段模型。
    /// </summary>
    [ObservableProperty]
    public partial ModPaneFieldsVm ModModel { get; set; } = new();


    /// <summary>
    /// 请求异步加载指定模组；<c>null</c> 表示卸载当前模组。
    /// </summary>
    /// <param name="modId">要加载的模组 ID。</param>
    /// <param name="force">是否强制重新加载（即使已是当前模组）。</param>
    /// <returns>请求是否成功写入队列。</returns>
    public bool QueueLoadMod(Guid? modId, bool force = false) => _channel.Writer.TryWrite(new LoadModMessage { ModId = modId, Force = force });


    // 容量为 1 的通道：加载请求密集时丢弃最旧的请求
    private readonly Channel<LoadModMessage> _channel = Channel.CreateBounded<LoadModMessage>(
        new BoundedChannelOptions(1)
        {
            AllowSynchronousContinuations = false,
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

    private async Task ModLoaderLoopAsync()
    {
        // 在 UI 线程上运行。
        // 注意：本方法中任何 await 都不能使用 ConfigureAwait(false)——一旦锁被争用或加载耗时较长，
        // 续体就会跑到线程池上，随后的 IsReadOnly / ModModel 等绑定属性写入会跨线程，
        // 轻则绑定不刷新，重则抛 COMException/RPC_E_WRONG_THREAD。
        try
        {
            // 循环退出依靠 OnNavigatedFrom 中的 Writer.TryComplete()；
            // 不使用 ReadAllAsync(_cancellationToken) 是为了避免取消时把 OperationCanceledException
            // 抛进 EnqueueAsync 这个 fire-and-forget 任务里。
            await foreach (var loadModMessage in _channel.Reader.ReadAllAsync(CancellationToken.None))
            {
                if (_cancellationToken.IsCancellationRequested)
                    break;

                using var _ = await LockAsync();
                // 加载期间先切回只读，避免用户在数据未就绪时编辑
                IsReadOnly = true;
                IsEditingModName = false;
                try
                {
                    if (loadModMessage.ModId is null)
                    {
                        await UnloadModAsync();
                        NotifyAllCommands();
                        OnPropertyChanged(nameof(IsModLoaded));
                        continue;
                    }

                    await LoadModAsync(loadModMessage.ModId.Value, loadModMessage.Force);
                    NotifyAllCommands();
                    OnPropertyChanged(nameof(IsModLoaded));
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception e)
                {
                    NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorLoadingMod", "Error loading mod"), e.Message, null);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        // 循环由 fire-and-forget 方式启动，异常不能就此丢失
        catch (Exception e)
        {
            Logger.LogError(e, "Mod loader loop terminated unexpectedly");
        }
        finally
        {
            // 锁必须在循环退出后才释放：若在 OnNavigatedFrom 中直接 Dispose，
            // 正在执行的加载请求在 Release() 时会撞上已释放的信号量（ObjectDisposedException）。
            try
            {
                _loadModLock.Dispose();
            }
            catch (Exception e)
            {
                Logger.LogWarning(e, "Failed to dispose of load mod lock");
            }
        }
    }

    private async Task LoadModAsync(Guid modId, bool force)
    {
        // 已加载同一模组且未要求强制刷新时直接跳过
        if (modId == _loadedModId && force == false)
            return;

        // 文件读取放到后台线程，避免阻塞 UI
        var modPaneData = await Task.Run(async () =>
        {
            var modEntry = SkinManagerService.GetModEntryById(modId);
            if (modEntry == null)
                return null;

            var mod = modEntry.Mod;

            var modSettings =
                await mod.Settings.TryReadSettingsAsync(useCache: false, cancellationToken: _cancellationToken);

            if (modSettings is null)
                return null;

            // 按键切换配置读取失败不应阻断整个面板加载，仅提示用户
            ICollection<KeySwapSection>? keySwaps = null;
            try
            {
                if (mod.KeySwaps is not null)
                    keySwaps = (await mod.KeySwaps.ReadKeySwapConfiguration(_cancellationToken)).ToArray();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                NotificationManager.ShowNotification($"Failed to load keyswaps for mod {mod.GetDisplayName()}", e.Message, null);
            }

            return new { modEntry, modSettings, keySwaps };
        }, _cancellationToken);

        if (modPaneData is null)
            return;


        _loadedMod = modPaneData.modEntry;
        ModModel = ModPaneFieldsVm.FromModEntry(modPaneData.modEntry, modPaneData.modSettings, modPaneData.keySwaps ?? []);
        ModModel.PropertyChanged += ModModel_PropertyChanged;
        _loadedModId = modId;
        IsReadOnly = false;
    }

    private void ModModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) => SaveModSettingsCommand.NotifyCanExecuteChanged();
    private void BusySetter_HardBusyChanged(object? sender, EventArgs eventArgs) => NotifyAllCommands();

    private Task UnloadModAsync()
    {
        _loadedModId = null;
        _loadedMod = null;
        if (ModModel.IsLoaded)
            ModModel.PropertyChanged -= ModModel_PropertyChanged;
        ModModel = new ModPaneFieldsVm();
        return Task.CompletedTask;
    }


    // 加载模组的队列消息
    private readonly record struct LoadModMessage
    {
        public Guid? ModId { get; init; }
        public bool Force { get; init; }
    }

    /// <summary>
    /// 处理模组变更消息：若变更的是当前已加载的模组且消息来自其他组件，则强制重新加载。
    /// </summary>
    /// <param name="message">模组变更消息。</param>
    public void Receive(ModChangedMessage message)
    {
        if (!IsModLoaded)
            return;

        if (message.SkinEntry.Id != _loadedModId)
            return;

        if (message.sender == this)
            return;

        QueueLoadMod(message.SkinEntry.Id, true);
    }

    /// <summary>
    /// 初始化面板：启动加载循环、注册消息并订阅忙碌状态变化。
    /// </summary>
    /// <param name="dispatcherQueue">UI 线程调度队列。</param>
    /// <param name="navigationCt">导航取消令牌。</param>
    /// <returns>表示初始化完成的任务。</returns>
    public Task OnNavigatedToAsync(DispatcherQueue dispatcherQueue, CancellationToken navigationCt)
    {
        _dispatcherQueue = dispatcherQueue;
        _cancellationToken = navigationCt;
        _ = _dispatcherQueue.EnqueueAsync(ModLoaderLoopAsync);
        Messenger.RegisterAll(this);
        BusySetter.HardBusyChanged += BusySetter_HardBusyChanged;
        IsInitialized = true;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 页面离开时停止加载循环、注销消息并释放加载锁。
    /// </summary>
    public void OnNavigatedFrom()
    {
        // 只负责通知循环退出；锁的释放在 ModLoaderLoopAsync 的 finally 中完成
        _channel.Writer.TryComplete();
        Messenger.UnregisterAll(this);
    }

    private bool DefaultCanExecute => IsModLoaded && IsNotReadOnly && BusySetter.IsNotHardBusy;

    #region Commands

    private bool CanSetModIniFile() => DefaultCanExecute;

    /// <summary>
    /// 选择并设置模组的 ini 文件；选择前会先把模组文件夹路径复制到剪贴板方便用户定位。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSetModIniFile))]
    private async Task SetModIniFileAsync()
    {
        if (!IsModLoaded)
            return;
        try
        {
            var modFolderPath = _loadedMod.Mod.FullPath;

            var dataPackage = new DataPackage();
            dataPackage.SetText(modFolderPath);
            Clipboard.SetContent(dataPackage);

            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ModFolderPathCopiedToClipboard", "Mod folder path copied to clipboard"), "", TimeSpan.FromSeconds(3));
        }
        catch (Exception e)
        {
            Logger.LogError(e, "An error occured while trying to copy mod folder path to clipboard when setting .ini");
        }


        var filePicker = new FileOpenPicker();
        filePicker.SettingsIdentifier = "IniFilerPicker";
        filePicker.FileTypeFilter.Add(".ini");
        filePicker.CommitButtonText = "Set";
        // WinUI 文件选择器必须与窗口句柄关联后才能弹出
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(filePicker, hwnd);
        var file = await filePicker.PickSingleFileAsync();

        if (file is null)
        {
            Logger.LogDebug("User cancelled file picker.");
            return;
        }

        var result = await Task.Run(() => ModSettingsService.SetModIniAsync(_loadedMod.Id, file.Path));


        if (result.Notification is not null)
            NotificationManager.ShowNotification(result.Notification);

        _loadedMod.Mod.ClearCache();

        Messenger.Send(new ModChangedMessage(this, _loadedMod, null));
        QueueLoadMod(_loadedModId, true);
    }

    private bool CanClearSetModIniFile() => DefaultCanExecute;

    /// <summary>
    /// 清除模组当前设置的 ini 文件，必要时回退到自动检测合并 ini。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanClearSetModIniFile))]
    private async Task ClearSetModIniFileAsync()
    {
        await CommandWrapper(async () =>
        {
            if (!IsModLoaded)
                return;

            var autoDetect = ModModel.IgnoreMergedIni;
            var result = await Task.Run(() =>
                ModSettingsService.SetModIniAsync(_loadedModId.Value, string.Empty, autoDetect), _cancellationToken);


            if (result.Notification is not null)
                NotificationManager.ShowNotification(result.Notification);

            _loadedMod.Mod.ClearCache();

            Messenger.Send(new ModChangedMessage(this, _loadedMod, null));
            QueueLoadMod(_loadedModId, true);
        }).ConfigureAwait(false);
    }

    private bool CanPickImageUri() => DefaultCanExecute;

    /// <summary>
    /// 通过文件选择器为模组选择预览图片。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPickImageUri))]
    private async Task PickImageUriAsync()
    {
        if (!IsModLoaded)
            return;
        var filePicker = new FileOpenPicker();
        filePicker.CommitButtonText = "Set Image";
        filePicker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
        filePicker.SettingsIdentifier = "ImagePicker";
        foreach (var supportedImageExtension in Constants.SupportedImageExtensions)
            filePicker.FileTypeFilter.Add(supportedImageExtension);


        // WinUI 文件选择器必须与窗口句柄关联后才能弹出
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(filePicker, hwnd);

        var file = await filePicker.PickSingleFileAsync();

        if (file == null)
            return;
        var imageUri = new Uri(file.Path);
        ModModel.ImageUri = imageUri;
    }

    private bool CanPasteImage() => DefaultCanExecute;

    /// <summary>
    /// 从剪贴板读取图片并设为模组预览图。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPasteImage))]
    private async Task PasteImageFromClipboardAsync()
    {
        await CommandWrapper(async () =>
        {
            if (!IsModLoaded)
                return;

            var clipboardHasValidImageResult = await ImageHandler.ClipboardContainsImageAsync();

            if (!clipboardHasValidImageResult.Result)
            {
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ClipboardDoesNotContainAValidImage", "Clipboard does not contain a valid image"), "", null);
                return;
            }

            var imagePath = await ImageHandler.GetImageFromClipboardAsync(clipboardHasValidImageResult.DataPackage);

            if (imagePath == null)
            {
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/CouldNotRetrieveImageFromClipboard", "Could not retrieve image from clipboard"), "", null);
                return;
            }

            ModModel.ImageUri = imagePath;
        }).ConfigureAwait(false);
    }

    private bool CanCopyImageToClipboard() => DefaultCanExecute;

    /// <summary>
    /// 将当前模组预览图复制到剪贴板；图片文件不存在时不做任何操作。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCopyImageToClipboard))]
    private async Task CopyImageToClipboardAsync()
    {
        await CommandWrapper(async () =>
        {
            if (!File.Exists(ModModel.ImageUri.LocalPath))
                return;

            var file = await StorageFile.GetFileFromPathAsync(ModModel.ImageUri.LocalPath);
            if (file is null)
                return;


            await ImageHandlerService.CopyImageToClipboardAsync(file).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }


    private bool CanClearImage() => DefaultCanExecute && ModModel.ImageUri != ImageHandlerService.StaticPlaceholderImageUri;

    /// <summary>
    /// 将模组预览图重置为占位图。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanClearImage))]
    private void ClearImage()
    {
        if (!IsModLoaded)
            return;
        ModModel.ImageUri = ImageHandlerService.StaticPlaceholderImageUri;
    }

    private bool CanSaveModSettings() => DefaultCanExecute && ModModel.AnyChanges;

    /// <summary>
    /// 保存模组设置：图片、自定义名称、URL 与按键切换配置，并在成功后重新加载面板。
    /// </summary>
    /// <summary>
    /// 保存模组设置：图片、自定义名称、URL 与按键切换配置，并在成功后重新加载面板。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveModSettings))]
    private async Task SaveModSettingsAsync()
    {
        await CommandWrapper(async () =>
        {
            if (!CanSaveModSettings())
                return;

            var existingModSettings = await _loadedMod!.Mod.Settings.ReadSettingsAsync();

            var updateRequest = new UpdateSettingsRequest();

            if (ModModel.IsImageUriChanged)
                updateRequest.SetImagePath = ModModel.ImageUri;

            if (ModModel.IsModDisplayNameChanged)
                updateRequest.SetCustomName = ModModel.ModDisplayName;

            if (ModModel.IsModUrlChanged)
                updateRequest.SetModUrl = Uri.TryCreate(ModModel.ModUrl, UriKind.Absolute, out var url) ? url : null;

            Result<ModSettings>? result = null;
            Exception? savingKeySwapException = null;

            await Task.Run(async () =>
            {
                if (updateRequest.AnyUpdates)
                {
                    result = await ModSettingsService.SaveSettingsAsync(_loadedModId!.Value, updateRequest).ConfigureAwait(false);
                }

                if (!_loadedMod.Mod.Settings.HasMergedIni && !ModModel.KeySwaps.Any()
                    || _loadedMod.Mod.KeySwaps is null ||
                    !ModModel.IsKeySwapsChanged ||
                    existingModSettings.IgnoreMergedIni)
                    return;

                // TODO: Will need to redo keyswap handling at some point doing a quick solution here
                var keySwapSections = new List<KeySwapSection>();

                foreach (var modModelSkinModKeySwap in ModModel.KeySwaps)
                {
                    var variants = int.TryParse(modModelSkinModKeySwap.VariationsCount, out var variantsCount)
                        ? variantsCount
                        : -1;

                    var keySwapSection = new KeySwapSection()
                    {
                        SectionName = modModelSkinModKeySwap.SectionKey,
                        ForwardKey = modModelSkinModKeySwap.ForwardHotkey,
                        BackwardKey = modModelSkinModKeySwap.BackwardHotkey,
                        Variants = variants == -1 ? null : variants,
                        Type = modModelSkinModKeySwap.Type ?? "Unknown"
                    };

                    keySwapSections.Add(keySwapSection);
                }

                try
                {
                    await _loadedMod.Mod.KeySwaps.SaveKeySwapConfiguration(keySwapSections).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    savingKeySwapException = e;
                    Logger.LogError(e, "An error occured trying to save keyswaps for mod {ModPath}", _loadedMod.Mod.FullPath);
                }
            });

            if (result?.Notification is not null && savingKeySwapException is null)
                NotificationManager.ShowNotification(result.Notification);

            if (savingKeySwapException is not null)
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToSaveKeySwaps", "Failed to save key swaps"), savingKeySwapException.Message, null);

            _cancellationToken.ThrowIfCancellationRequested();


            Messenger.Send(new ModChangedMessage(this, _loadedMod, null));
            QueueLoadMod(_loadedModId, true);
        }).ConfigureAwait(false);
    }

    private bool CanOpenModFolder() => DefaultCanExecute;

    /// <summary>
    /// 使用系统文件管理器打开当前模组所在文件夹。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenModFolder))]
    private async Task OpenModFolderAsync()
    {
        await CommandWrapper(async () =>
        {
            if (!IsModLoaded)
                return;
            await Windows.System.Launcher.LaunchFolderAsync(
                await StorageFolder.GetFolderFromPathAsync(_loadedMod.Mod.FullPath));
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// 在编辑与只读状态之间切换模组名称编辑模式。
    /// </summary>
    [RelayCommand]
    private void ToggleEditingModName()
    {
        IsEditingModName = !IsEditingModName;
    }

    #endregion

    #region DragAndDropHandlers

    /// <summary>
    /// 判断拖入的网址是否可作为模组图片：需为 http/https 且扩展名受支持。
    /// </summary>
    /// <param name="url">拖入的网址。</param>
    /// <returns>是否允许设置为图片。</returns>
    public bool CanSetImageFromDragDropWeb(Uri? url)
    {
        if (!DefaultCanExecute)
            return false;

        if (url is null || !url.IsAbsoluteUri)
            return false;

        if (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp)
            return false;

        return Constants.SupportedImageExtensions.Contains(Path.GetExtension(url.AbsolutePath));
    }

    /// <summary>
    /// 下载拖入的网络图片并设为模组预览图。
    /// </summary>
    /// <param name="uri">图片地址。</param>
    public async Task SetImageFromDragDropWeb(Uri uri)
    {
        await CommandWrapper(async () =>
        {
            var image = await ImageHandler.DownloadImageAsync(uri, _cancellationToken);
            ModModel.ImageUri = new Uri(image.Path);
        }, true, useDefaultExceptionHandler: true).ConfigureAwait(false);
    }

    /// <summary>
    /// 判断拖入的文件是否可作为模组图片：必须且只能有一个受支持扩展名的文件。
    /// </summary>
    /// <param name="storageItems">拖入的存储项集合。</param>
    /// <returns>是否允许设置为图片。</returns>
    /// <summary>
    /// 判断拖入的文件是否可作为模组图片：必须且只能有一个受支持扩展名的文件。
    /// </summary>
    /// <param name="storageItems">拖入的存储项集合。</param>
    /// <returns>是否允许设置为图片。</returns>
    public bool CanSetImageFromDragDropStorageItem(IReadOnlyList<IStorageItem> storageItems)
    {
        if (!DefaultCanExecute)
            return false;

        if (storageItems.Count != 1)
            return false;

        var file = storageItems.First();

        if (!Uri.TryCreate(file.Path, UriKind.Absolute, out _))
            return false;

        return Constants.SupportedImageExtensions.Contains(Path.GetExtension(file.Name));
    }

    public async Task SetImageFromDragDropFile(IReadOnlyList<IStorageItem> storageItems)
    {
        await CommandWrapper(() =>
        {
            var file = storageItems.First();

            var filePath = new Uri(file.Path);

            ModModel.ImageUri = filePath;
            return Task.CompletedTask;
        }, true, useDefaultExceptionHandler: true).ConfigureAwait(false);
    }

    #endregion

    // 统一包装命令执行：获取加载锁、设置忙碌状态、忽略取消异常并处理其余异常
    // 统一包装命令执行：获取加载锁、设置忙碌状态、忽略取消异常并处理其余异常
    private async Task CommandWrapper(Func<Task> command, bool hardBusy = false, Action<Exception>? uncaughtErrorHandler = null,
        bool useDefaultExceptionHandler = false, [CallerMemberName] string commandName = "")
    {
        try
        {
            // 不能加 ConfigureAwait(false)：之后会写 BusySetter / 绑定属性，必须在 UI 线程上
            using var _ = await LockAsync();
            using var busy = hardBusy ? BusySetter.StartHardBusy() : BusySetter.StartSoftBusy();

            await command();
        }
        catch (TaskCanceledException)
        {
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            if (useDefaultExceptionHandler)
            {
                Logger.LogError(e, "An error occured while executing command {CommandName}", commandName);
                NotificationManager.ShowNotification($"An error occured running command {commandName}", e.Message, null);
                return;
            }

            if (uncaughtErrorHandler is null)
                throw;

            var ex = ExceptionDispatchInfo.Capture(e);
            uncaughtErrorHandler(ex.SourceException);
        }
    }

    private async Task CommandWrapper(Action command, bool hardBusy = false)
    {
        try
        {
            // 不能加 ConfigureAwait(false)：之后会写 BusySetter / 绑定属性，必须在 UI 线程上
            using var _ = await LockAsync();
            using var busy = hardBusy ? BusySetter.StartHardBusy() : BusySetter.StartSoftBusy();
            command();
        }
        catch (TaskCanceledException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }

    // 本 ViewModel 的所有调用方都在 UI 线程上，因此这里保持同步上下文，不使 ConfigureAwait(false)
    private async Task<IDisposable> LockAsync() =>
        await _loadModLock.LockAsync(cancellationToken: _cancellationToken);

    private IRelayCommand[]? _viewModelCommands;

    // 通过反射缓存所有 IRelayCommand 属性，避免每次通知时重复扫描类型
    private void NotifyAllCommands()
    {
        if (_viewModelCommands is null)
        {
            var commands = new List<IRelayCommand>();
            foreach (var propertyInfo in GetType()
                         .GetProperties()
                         .Where(p => p.PropertyType.IsAssignableTo(typeof(IRelayCommand))))
            {
                var value = propertyInfo.GetValue(this);

                if (value is IRelayCommand relayCommand)
                    commands.Add(relayCommand);
            }

            _viewModelCommands = commands.ToArray();
        }

        _viewModelCommands.ForEach(c => c.NotifyCanExecuteChanged());
    }
}

public partial class ModPaneFieldsVm : ObservableObject
{
    public bool IsLoaded { get; private init; }
    public ModPaneFieldsVm? UnchangedValue { get; private init; }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }
    [ObservableProperty]
    public partial Uri ImageUri { get; set; } = ImageHandlerService.StaticPlaceholderImageUri;
    public bool IsImageUriChanged => ImageUri != UnchangedValue?.ImageUri;
    [ObservableProperty]
    public partial string ModDisplayName { get; set; } = string.Empty;
    public bool IsModDisplayNameChanged => ModDisplayName != UnchangedValue?.ModDisplayName;
    [ObservableProperty]
    public partial string ModUrl { get; set; } = string.Empty;
    public bool IsModUrlChanged => ModUrl != UnchangedValue?.ModUrl;
    [ObservableProperty]
    public partial string? ModIniPath { get; set; } = null;
    public bool IsModIniPathChanged => ModIniPath != UnchangedValue?.ModIniPath;
    [ObservableProperty]
    public partial bool IgnoreMergedIni { get; set; } = true;
    public bool IsIgnoreMergedIniChanged => IgnoreMergedIni != UnchangedValue?.IgnoreMergedIni;

    public ObservableCollection<ModPaneFieldsKeySwapVm> KeySwaps { get; } = new();
    public bool IsKeySwapsChanged => AnyKeySwapChanges();

    public string IsKeySwapManagementEnabled => (!IgnoreMergedIni).ToString().ToLower();

    private ModPaneFieldsVm(CharacterSkinEntry modEntry, ModSettings modSettings, IEnumerable<KeySwapSection> keySwaps)
    {
        IsEnabled = modEntry.IsEnabled;
        ImageUri = modSettings.ImagePath ?? ImageHandlerService.StaticPlaceholderImageUri;
        ModDisplayName = modEntry.Mod.GetDisplayName();
        ModUrl = modSettings.ModUrl?.ToString() ?? "";
        ModIniPath = modSettings.MergedIniPath?.ToString();
        IgnoreMergedIni = modSettings.IgnoreMergedIni;

        foreach (var keySwap in keySwaps)
        {
            KeySwaps.Add(new ModPaneFieldsKeySwapVm()
            {
                ForwardHotkey = keySwap.ForwardKey,
                BackwardHotkey = keySwap.BackwardKey,
                SectionKey = keySwap.SectionName,
                Type = keySwap.Type,
                VariationsCount = keySwap.Variants?.ToString() ?? "Unknown"
            });

            KeySwaps.Last().PropertyChanged += (_, e) => { OnPropertyChanged(nameof(KeySwaps)); };
        }

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(AnyChanges))
                OnPropertyChanged(nameof(AnyChanges));
        };
    }

    public ModPaneFieldsVm()
    {
    }

    public static ModPaneFieldsVm FromModEntry(CharacterSkinEntry modEntry, ModSettings modSettings, ICollection<KeySwapSection> keySwaps)
    {
        return new ModPaneFieldsVm(modEntry, modSettings, keySwaps)
        {
            UnchangedValue = new ModPaneFieldsVm(modEntry, modSettings, keySwaps),
            IsLoaded = true
        };
    }

    public bool AnyChanges
    {
        get
        {
            var anyChanges = false;

            if (UnchangedValue is null)
                return false;

            anyChanges |= IsEnabled != UnchangedValue.IsEnabled;
            anyChanges |= ImageUri != UnchangedValue.ImageUri;
            anyChanges |= ModDisplayName != UnchangedValue.ModDisplayName;
            anyChanges |= ModUrl != UnchangedValue.ModUrl;
            anyChanges |= ModIniPath != UnchangedValue.ModIniPath;
            anyChanges |= IgnoreMergedIni != UnchangedValue.IgnoreMergedIni;

            if (KeySwaps.Count != UnchangedValue.KeySwaps.Count)
                return true;

            if (anyChanges)
                return true;

            anyChanges |= AnyKeySwapChanges();

            return anyChanges;
        }
    }

    private bool AnyKeySwapChanges()
    {
        var anyChanges = false;

        if (UnchangedValue is null)
            return false;

        if (UnchangedValue.IgnoreMergedIni)
            return false;

        if (KeySwaps.Count != UnchangedValue.KeySwaps.Count)
            return true;

        for (var i = 0; i < KeySwaps.Count; i++)
        {
            var oldKeySwap = UnchangedValue.KeySwaps[i];
            var newKeySwap = KeySwaps[i];

            anyChanges |= (oldKeySwap.ForwardHotkey ?? "") != (newKeySwap.ForwardHotkey ?? "");
            anyChanges |= (oldKeySwap.BackwardHotkey ?? "") != (newKeySwap.BackwardHotkey ?? "");
        }

        return anyChanges;
    }
}

[DebuggerDisplay("Section: {_sectionKey} - {_forwardHotkey} - {_backwardHotkey}")]
public partial class ModPaneFieldsKeySwapVm : ObservableObject
{
    [ObservableProperty]
    public partial string SectionKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Condition { get; set; }
    [ObservableProperty]
    public partial string? ForwardHotkey { get; set; }
    [ObservableProperty]
    public partial string? BackwardHotkey { get; set; }
    [ObservableProperty]
    public partial string? Type { get; set; }
    [ObservableProperty]
    public partial string VariationsCount { get; set; } = "Unknown";
}