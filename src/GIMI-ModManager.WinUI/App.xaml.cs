using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.Services;
using GIMI_ModManager.Core.Services.AppLifecycle;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.GameBanana;
using GIMI_ModManager.Core.Services.Localization;
using GIMI_ModManager.Core.Services.ModPresetService;
using GIMI_ModManager.WinUI.Activation;
using GIMI_ModManager.WinUI.Composition;
using GIMI_ModManager.WinUI.Configuration;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Localization;
using GIMI_ModManager.WinUI.Models.Options;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.AppManagement.Updating;
using GIMI_ModManager.WinUI.Services.ModExport;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.ViewModels;
using GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels;
using GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels.SubViewModels;
using GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels;
using GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;
using GIMI_ModManager.WinUI.ViewModels.SettingsViewModels;
using GIMI_ModManager.WinUI.Views;
using GIMI_ModManager.WinUI.Views.CharacterDetailsPages;
using GIMI_ModManager.WinUI.Views.CharacterManager;
using GIMI_ModManager.WinUI.Views.Settings;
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

namespace GIMI_ModManager.WinUI;

// 关于 WinUI 3 的更多信息，请参阅 https://docs.microsoft.com/windows/apps/winui/winui3/。
/// <summary>
/// 应用入口类：构建并配置依赖注入容器、日志、HTTP 客户端与页面注册，同时负责全局异常处理。
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// 应用主窗口；在构造函数中创建，供窗口管理与 UI 线程调度复用。
    /// 仅在程序集内部可见，外部通过 <see cref="IWindowManagerService"/> / <see cref="IUiDispatcher"/> 访问。
    /// </summary>
    internal static MainWindow MainWindow { get; private set; } = null!;

    private readonly IHost _host;

    /// <summary>
    /// 创建应用实例并完成组合根配置（日志、服务、HTTP 客户端、页面与选项校验）。
    /// </summary>
    /// <param name="args">命令行参数。</param>
    public App(string[] args)
    {
        InitializeComponent();

        // 窗口在组合根中显式创建：此时 XAML 框架已初始化，且实例可注册到 DI。
        // 这避免静态字段初始化早于 App 构造，从而把启动失败变成不可恢复的 TypeInitializationException。
        MainWindow = new MainWindow();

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

        // 默认激活处理器
        services.AddTransient<ActivationHandler<LaunchActivatedEventArgs>, DefaultActivationHandler>();

        // 其他激活处理器
        services.AddTransient<IActivationHandler, FirstTimeStartupActivationHandler>();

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

        services.AddSingleton(MainWindow);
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

        // 开发者备注：尽管已按文档配置，仍会偶尔出现 "Exception thrown: 'System.IO.IOException' in System.Net.Sockets.dll"。
        // 已查阅大量 Microsoft 文档并尝试过 IHttpClientFactory，均未定位到原因。

        services.AddHttpClient<IApiGameBananaClient, ApiGameBananaClient>(client =>
            {
                client.DefaultRequestHeaders.Add("User-Agent", "JASM-Just_Another_Skin_Manager-Update-Checker");
                client.DefaultRequestHeaders.Add("Jasm-Version", $"{Assembly.GetExecutingAssembly().GetName().Version!}");
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler()
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(10)
            }).AddHttpMessageHandler<HttpLoggerHandler>();

        // 开发者备注：不确定 Polly 8.x 的配置方式是否完全正确，但限流确实生效，暂可接受。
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

            // 限流器位于外层，内层重试采用线性退避，最多重试 8 次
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
            context.OnPipelineDisposed(() =>
            {
                // 开发者备注：该回调实际上从未被调用，无法确认此处释放逻辑是否生效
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
        services.AddTransient<ShellPage>();
        services.AddTransient<ShellViewModel>();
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

        // 显示错误对话框，窗口关闭时通过回调递减计数
        var window = new ErrorWindow(e.Exception, () => _errorWindowsOpen--)
        {
            IsAlwaysOnTop = true,
            Title = "JASM - Unhandled Exception",
            SystemBackdrop = new MicaBackdrop()
        };

        window.Activate();
        _errorWindowsOpen++;
        window.CenterOnScreen();

        _host.Services.GetRequiredService<NotificationManager>()
            .ShowNotification("An error occured!",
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
        base.OnLaunched(args);
        await _host.Services.GetRequiredService<IActivationService>().ActivateAsync(args).ConfigureAwait(false);
    }
}