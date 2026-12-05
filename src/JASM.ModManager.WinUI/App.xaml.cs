using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.AppLifecycle;
using JASM.ModManager.Core.Services.CommandService;
using JASM.ModManager.Core.Services.GameBanana;
using JASM.ModManager.Core.Services.GameDiscovery;
using JASM.ModManager.Core.Services.GameDiscovery.Sources;
using JASM.ModManager.Core.Services.Localization;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.WinUI.Activation;
using JASM.ModManager.WinUI.Composition;
using JASM.ModManager.WinUI.Configuration;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Localization;
using JASM.ModManager.WinUI.Models.Options;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.AppManagement.Updating;
using JASM.ModManager.WinUI.Services.ModExport;
using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using JASM.ModManager.WinUI.ViewModels;
using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;
using JASM.ModManager.WinUI.ViewModels.CharacterGalleryViewModels;
using JASM.ModManager.WinUI.ViewModels.CharacterManagerViewModels;
using JASM.ModManager.WinUI.ViewModels.SettingsViewModels;
using JASM.ModManager.WinUI.Views;
using JASM.ModManager.WinUI.Views.CharacterDetailsPages;
using JASM.ModManager.WinUI.Views.CharacterManager;
using JASM.ModManager.WinUI.Views.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Polly;
using Polly.RateLimiting;
using Polly.Retry;
using Serilog;
using Serilog.Events;
using Serilog.Templates;
using System.Diagnostics;
using System.Reflection;
using System.Threading.RateLimiting;

namespace JASM.ModManager.WinUI;

// 关于 WinUI 3 的更多信息，请参阅 https://docs.microsoft.com/windows/apps/winui/winui3/。
/// <summary>
/// 应用入口类：构建并配置依赖注入容器、日志、HTTP 客户端与页面注册，同时负责全局异常处理。
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// 应用主窗口；由容器在激活阶段创建，全局异常处理用它让错误窗口随主窗口关闭。
    /// </summary>
    private MainWindow? _mainWindow;

    private readonly IHost _host;

    /// <summary>
    /// 创建应用实例并完成组合根配置（日志、服务、HTTP 客户端、页面与选项校验）。
    /// </summary>
    /// <param name="args">命令行参数。</param>
    public App(string[] args)
    {
        InitializeComponent();

        // 主窗口不在构造函数中创建：App 构造期间创建首个 Window 会让 WinUI 同步重入 OnLaunched，
        // 此时组合根（_host）尚未构建完成。窗口改由容器在激活阶段按需创建，见 OnLaunched。

        var hostBuilder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        hostBuilder.Services.AddSerilog((context, configuration) =>
        {
            configuration.MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning);

            // 限流拒绝属于预期行为，不写入日志
            configuration.Filter.ByExcluding(logEvent => logEvent.Exception is RateLimiterRejectedException);
            configuration.Enrich.FromLogContext();

            configuration.ReadFrom.Configuration(hostBuilder.Configuration);
            // 日志行格式：时间、级别、去命名空间的来源类名、消息与异常
            var mt = new ExpressionTemplate("[{@t:yyyy-MM-dd'T'HH:mm:ss} {@l:u3} {Substring(SourceContext, LastIndexOf(SourceContext, '.') + 1)}] {@m}\n{@x}");
            configuration.WriteTo.File(formatter: mt, context.GetRequiredService<IAppPathProvider>().LogFilePath);
            // 仅在调试器附加时额外输出到调试窗口
            if (Debugger.IsAttached)
                configuration.WriteTo.Debug();
        });

        var services = hostBuilder.Services;

        // 激活处理器被单例 ActivationService 捕获，注册为单例以避免 captive dependency
        // 首次启动激活处理器：其他处理器都未接手本次激活时导航到启动设置页
        services.AddSingleton<ActivationHandler<LaunchActivatedEventArgs>, FirstTimeStartupActivationHandler>();

        // 常规启动激活处理器：配置已就绪时初始化服务并进入角色列表页
        services.AddSingleton<IActivationHandler, RegularStartupActivationHandler>();

        // 服务
        // 时钟接缝：Core 服务通过 TimeProvider 取时间而不是直接调用 DateTime.Now，
        // 这样测试中才能控制重试延迟与时间戳。
        services.AddSingleton(TimeProvider.System);

        // 关闭流程状态机：取代原先散落在 App 上的三个静态标志位。
        services.AddSingleton<AppLifecycleState>();

        // 调试构建使用独立的设置目录，避免开发版与已安装版本共享状态。
        // 构建配置的切换点集中放在这里，即组合根中。
        var settingsFolderSuffix =
#if DEBUG
            "_Debug";
#else
            string.Empty;
#endif
        services.AddSingleton(new LocalSettingsServiceOptions { FolderSuffix = settingsFolderSuffix });

        // 路径在此处一次性解析，保证所有使用方共享相同的根目录。调试构建使用独立的临时目录，
        // 因此开发实例在退出时不会误删已安装版本的临时文件。
        services.AddSingleton<IAppPathProvider>(new AppPathProvider(
            tempDirectory: Path.Combine(Path.GetTempPath(), AppPathProvider.TempFolderName + settingsFolderSuffix)));

        services.AddSingleton<ILocalSettingsService, LocalSettingsService>();
        services.AddSingleton<IThemeSelectorService, ThemeSelectorService>();
        services.AddSingleton<INavigationViewService, NavigationViewService>();

        services.AddSingleton<IActivationService, ActivationService>();
        services.AddSingleton<INavigationService, NavigationService>();

        // 主窗口延迟创建：容器首次解析时（OnLaunched 激活阶段）才真正创建窗口，
        // 避免在 App 构造函数内创建 Window 触发 WinUI 对 OnLaunched 的同步重入。
        services.AddSingleton<MainWindow>(_ => new MainWindow());
        services.AddSingleton<IUiDispatcher, UiDispatcher>();
        services.AddSingleton<IWindowManagerService, WindowManagerService>();
        services.AddSingleton<NotificationManager>();
        services.AddSingleton<ModNotificationManager>();
        services.AddSingleton<IGbModPageWindowFactory, GbModPageWindowFactory>();
        services.AddSingleton<IModInstallerWindowFactory, ModInstallerWindowFactory>();
        services.AddTransient<ModDragAndDropService>();
        services.AddSingleton<CharacterSkinService>();

        services.AddSingleton<ElevatorService>();
        services.AddSingleton<GenshinProcessManager>();
        services.AddSingleton<ThreeDMigtoProcessManager>();

        services.AddSingleton<UpdateChecker>();
        services.AddSingleton<AutoUpdaterService>();

        services.AddSingleton<ImageHandlerService>();
        services.AddSingleton<SelectedGameService>();

        services.AddSingleton<LifeCycleService>();
        services.AddSingleton<BusyService>();
        services.AddSingleton<JsonExporterService>();

        // 核心服务
        services.AddSingleton<IFileService, FileService>();
        services.AddSingleton<IGameService, GameService>();
        services.AddSingleton<ISkinManagerService, SkinManagerService>();
        services.AddSingleton<ModCrawlerService>();
        services.AddSingleton<ModSettingsService>();
        services.AddSingleton<ModPresetHandlerService>();
        services.AddSingleton<KeySwapService>();

        // 游戏自动发现：环境/注册表抽象 + 探测来源 + 编排服务
        services.AddSingleton<IGameDiscoveryEnvironment, WindowsGameDiscoveryEnvironment>();
        services.AddSingleton<IRegistryReader, RegistryReader>();
        services.AddSingleton<GameInstallationProbe>();
        services.AddSingleton<IGameInstallationSource, RegistryInstallationSource>();
        services.AddSingleton<IGameInstallationSource, LauncherConfigInstallationSource>();
        services.AddSingleton<IGameInstallationSource, LauncherLibraryInstallationSource>();
        services.AddSingleton<IGameInstallationSource, KnownFolderInstallationSource>();
        services.AddSingleton<IGameDiscoveryService, GameDiscoveryService>();

        // 基于 resw 的工厂让部署后的 Strings/<culture> 文件仍可编辑。
        // 它替换了 AddLocalization 默认注册的 ResourceManagerStringLocalizerFactory，
        // 而 UidLocalizer 负责驱动 XAML 中使用的 Uids 附加属性。
        services.AddLocalization();
        services.AddSingleton<ReswStringLocalizerFactory>();
        services.AddSingleton<IStringLocalizerFactory>(sp => sp.GetRequiredService<ReswStringLocalizerFactory>());
        services.AddSingleton<IResourceCatalog>(sp => sp.GetRequiredService<ReswStringLocalizerFactory>());
        services.AddSingleton<ILanguageLocalizer, Localizer>();
        services.AddSingleton<UidLocalizer>();

        services.AddSingleton<ModPresetService>();
        services.AddSingleton<UserPreferencesService>();
        services.AddSingleton<ArchiveService>();
        services.AddSingleton<ModArchiveRepository>();
        services.AddSingleton<GameBananaCoreService>();
        services.AddSingleton<CommandService>();
        services.AddSingleton<CommandHandlerService>();

        services.AddTransient<HttpLoggerHandler>();
        services.AddSingleton<GameBananaService>();

        // 调试时偶见的 "Exception thrown: 'System.IO.IOException' in System.Net.Sockets.dll" 是首次异常
        // （first-chance）通知而非未处理异常：连接被对端重置时 SocketsHttpHandler 先抛出 IOException，
        // 再包装成 HttpRequestException 交给上层，由 Polly 重试兜底，不会导致崩溃。
        // 如需消除干扰，可在调试器的“异常设置”中取消勾选 System.IO.IOException。

        services.AddHttpClient<IApiGameBananaClient, ApiGameBananaClient>(client =>
            {
                client.DefaultRequestHeaders.Add("User-Agent", "JASM-Just_Another_Skin_Manager-Update-Checker");
                client.DefaultRequestHeaders.Add("Jasm-Version", $"{Assembly.GetExecutingAssembly().GetName().Version!}");
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler()
            {
                // 连接最多复用 10 分钟，避免长期复用已被中间设备回收的连接。
                PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                // 默认无限等待，由操作系统决定超时；这里显式限定，避免连接阶段长时间挂起。
                ConnectTimeout = TimeSpan.FromSeconds(15)
            })
            // IHttpClientFactory 默认每 2 分钟回收一次处理器，会先于 PooledConnectionLifetime 生效，
            // 使上面的连接复用策略形同虚设。设为无限后，连接存活期完全由 PooledConnectionLifetime 控制。
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .AddHttpMessageHandler<HttpLoggerHandler>();

        // 管道 key 必须与类型化客户端的名称一致：HttpClientName == nameof(IApiGameBananaClient)，
        // 也正是 AddHttpClient<TClient, TImplementation> 未显式命名时的默认名称，否则客户端取不到管道。
        services.AddResiliencePipeline(ApiGameBananaClient.HttpClientName, (builder, context) =>
        {
            // 令牌桶限流：每秒补充一次令牌，调试构建每秒补充 1 个，发布构建每秒补充 5 个
            var limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions()
            {
                QueueProcessingOrder = QueueProcessingOrder.NewestFirst,
                QueueLimit = 20,
                TokenLimit = 5,
                AutoReplenishment = true,
#if DEBUG
                TokensPerPeriod = 1,
#else
                TokensPerPeriod = 5,
#endif
                ReplenishmentPeriod = TimeSpan.FromSeconds(1)
            });

            // 限流器位于外层，内层重试采用线性退避，最多重试 8 次。
            // 注意：RetryStrategyOptions 的默认 ShouldHandle 只匹配异常（不含 OperationCanceledException），
            // 不会重试 429/5xx 等状态码响应；这些响应由 ApiGameBananaClient 判定后直接抛出。
            builder
                .AddRateLimiter(limiter)
                .AddRetry(new RetryStrategyOptions()
                {
                    BackoffType = DelayBackoffType.Linear,
                    UseJitter = true,
                    MaxRetryAttempts = 8,
                    Delay = TimeSpan.FromMilliseconds(200)
                });

            builder.TelemetryListener = null;
            // 该回调只在容器释放（ServiceProvider.DisposeAsync）时触发；本应用不释放 host，
            // 因此进程存活期间不会执行，限流器及其令牌补充定时器随进程结束一并回收。
            context.OnPipelineDisposed(() =>
            {
                Log.Debug("Disposing rate limiter");
                limiter.Dispose();
            });
        });
        services.AddSingleton<ModUpdateAvailableChecker>();
        services.AddSingleton<ModInstallerService>();


        services.AddHttpClient(Options.DefaultName, (client) =>
            {
                client.DefaultRequestHeaders.Add("User-Agent", "JASM-Just_Another_Skin_Manager");
                client.DefaultRequestHeaders.Add("Jasm-Version", $"{Assembly.GetExecutingAssembly().GetName().Version!}");
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            })
            .AddHttpMessageHandler<HttpLoggerHandler>()
            .AddResilienceHandler("JasmDefaultHttpClient", (builder, context) =>
            {
                var httpOptions = context.ServiceProvider.GetRequiredService<IOptions<JasmHttpOptions>>().Value;

                builder.AddRetry(new HttpRetryStrategyOptions
                {
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    MaxRetryAttempts = httpOptions.MaxRetryAttempts,
                    Delay = TimeSpan.FromMilliseconds(httpOptions.RetryDelayMilliseconds)
                });
            });

        // 视图与 ViewModel
        // 可导航页面与其 PageService 映射一起注册，避免页面注册表与容器中的注册出现不一致。
        // AddPage<VM, Page>() 会同时注册这两个类型。
        services.AddPages(pages => pages
            .AddPage<StartupViewModel, StartupPage>()
            .AddPage<SettingsViewModel, SettingsPage>()
            .AddPage<NotificationsViewModel, NotificationsPage>()
            .AddPage<CharactersViewModel, CharactersPage>()
            .AddPage<CharacterDetailsViewModel, CharacterDetailsPage>()
            .AddPage<DebugViewModel, DebugPage>()
            .AddPage<CharacterManagerViewModel, CharacterManagerPage>()
            .AddPage<EditCharacterViewModel, EditCharacterPage>()
            .AddPage<EasterEggVM, EasterEggPage>()
            .AddPage<ModsOverviewVM, ModsOverviewPage>()
            .AddPage<ModInstallerVM, ModInstallerPage>()
            .AddPage<PresetViewModel, PresetPage>()
            .AddPage<PresetDetailsViewModel, PresetDetailsPage>()
            .AddPage<ModSelectorViewModel, ModSelector>()
            .AddPage<CharacterGalleryViewModel, CharacterGalleryPage>()
            .AddPage<CommandsSettingsViewModel, CommandsSettingsPage>()
            .AddPage<CreateCharacterViewModel, CreateCharacterPage>());

        // 非导航目标的视图（外壳页、对话框、子视图模型）
        // ShellPage 被单例 ActivationService 捕获，注册为单例以避免 captive dependency
        services.AddSingleton<ShellPage>();
        services.AddSingleton<ShellViewModel>();
        services.AddTransient<CommandProcessViewer>();
        services.AddTransient<CommandProcessViewerViewModel>();
        services.AddTransient<CreateCommandView>();
        services.AddTransient<CreateCommandViewModel>();
        services.AddTransient<ModPaneVM>();
        services.AddTransient<ModGridVM>();
        services.AddTransient<ContextMenuVM>();

        // 配置
        services.AddOptions<JasmHttpOptions>()
            .Bind(hostBuilder.Configuration.GetSection(JasmHttpOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<ModRandomizationService>();

        _host = hostBuilder.Build();

        // 主机不会被启动，因此 ValidateOnStart 不会自动执行。
        // 主动读取一次该选项即可触发数据注解校验。
        _ = _host.Services.GetRequiredService<IOptions<JasmHttpOptions>>().Value;

        InjectServiceLocator.Services = _host.Services;

        UnhandledException += App_UnhandledException;
    }

    // 错误窗口打开时自增、关闭时自减，用于避免同时弹出过多错误窗口骚扰用户
    private int _errorWindowsOpen = 0;

    /// <summary>
    /// 全局未处理异常处理器：记录错误、弹出错误窗口并通知用户，异常过多时直接退出应用。
    /// </summary>
    /// <param name="sender">事件源。</param>
    /// <param name="e">未处理异常事件参数。</param>
    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Log.Error(e.Exception, """

                               --------------------------------------------------------------------
                                    _   _    ____  __  __                                        
                                   | | / \  / ___||  \/  |                                       
                                _  | |/ _ \ \___ \| |\/| |                                       
                               | |_| / ___ \ ___) | |  | |                                       
                                \___/_/   \_\____/|_|  |_| _ _   _ _____ _____ ____  _____ ____  
                               | ____| \ | |/ ___/ _ \| | | | \ | |_   _| ____|  _ \| ____|  _ \ 
                               |  _| |  \| | |  | | | | | | |  \| | | | |  _| | |_) |  _| | | | |
                               | |___| |\  | |__| |_| | |_| | |\  | | | | |___|  _ <| |___| |_| |
                               |_____|_|_\_|\____\___/_\___/|_|_\_| |_| |_____|_| \_\_____|____/ 
                                  / \  | \ | | | | | | \ | | |/ / \ | |/ _ \ \      / / \ | |    
                                 / _ \ |  \| | | | | |  \| | ' /|  \| | | | \ \ /\ / /|  \| |    
                                / ___ \| |\  | | |_| | |\  | . \| |\  | |_| |\ V  V / | |\  |    
                               /_/___\_\_| \_|__\___/|_|_\_|_|\_\_| \_|\___/  \_/\_/  |_| \_|    
                               | ____|  _ \|  _ \ / _ \|  _ \                                    
                               |  _| | |_) | |_) | | | | |_) |                                   
                               | |___|  _ <|  _ <| |_| |  _ <                                    
                               |_____|_| \_\_| \_\\___/|_| \_\                                   
                               --------------------------------------------------------------------
                               """);

        var localizer = _host.Services.GetRequiredService<ILanguageLocalizer>();

        // 显示错误对话框，窗口关闭时通过回调递减计数
        var window = new ErrorWindow(e.Exception, () => _errorWindowsOpen--, _mainWindow)
        {
            IsAlwaysOnTop = true,
            Title = localizer.GetLocalizedStringOrDefault("/Errors/UnhandledExceptionWindowTitle") ??
                    "JASM - Unhandled Exception",
            SystemBackdrop = new MicaBackdrop()
        };

        window.Activate();
        _errorWindowsOpen++;
        window.CenterOnScreen();

        _host.Services.GetRequiredService<NotificationManager>()
            .ShowNotification(
                localizer.GetLocalizedStringOrDefault("/Errors/UnhandledExceptionNotificationTitle") ??
                "An error occured!",
                localizer.GetLocalizedStringOrDefault("/Errors/UnhandledExceptionNotificationMessage") ??
                "JASM may be in an unstable state could crash at any moment. It is suggested to restart the app.",
                TimeSpan.FromMinutes(60));

        if (_errorWindowsOpen > 4)
        {
            // 同时打开的错误窗口过多时直接退出应用，避免不断弹出窗口骚扰用户
            Environment.Exit(1);
        }
    }


    /// <summary>
    /// 应用启动回调：初始化本地化、注册 Uid 本地化器，并交由激活服务处理启动参数。
    /// </summary>
    /// <param name="args">启动激活参数。</param>
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 让 WebView2 在自有窗口中使用视觉承载（Visual Hosting），否则嵌入的浏览器可能无法正常显示
        Environment.SetEnvironmentVariable("WEBVIEW2_USE_VISUAL_HOSTING_FOR_OWNED_WINDOWS", "1");
        await _host.Services.GetRequiredService<ILanguageLocalizer>().InitializeAsync();
        _host.Services.GetRequiredService<UidLocalizer>(); // 解析该单例即完成订阅 Uids 与 LanguageChanged

        // 主窗口在激活阶段由容器创建：在 App 构造函数内创建 Window 会被 WinUI 同步重入 OnLaunched，
        // 此时组合根尚未构建完成（_host 为 null）。
        _mainWindow = _host.Services.GetRequiredService<MainWindow>();

        base.OnLaunched(args);
        await _host.Services.GetRequiredService<IActivationService>().ActivateAsync(args).ConfigureAwait(false);
    }
}