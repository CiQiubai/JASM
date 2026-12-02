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

// To learn more about WinUI 3, see https://docs.microsoft.com/windows/apps/winui/winui3/.
public partial class App : Application
{
    public static WindowEx MainWindow { get; } = new MainWindow();
    public static UIElement? AppTitlebar { get; set; }

    private readonly IHost _host;

    public App(string[] args)
    {
        InitializeComponent();

        var hostBuilder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        hostBuilder.Services.AddSerilog((context, configuration) =>
        {
            configuration.MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning);

            configuration.Filter.ByExcluding(logEvent => logEvent.Exception is RateLimiterRejectedException);
            configuration.Enrich.FromLogContext();

            configuration.ReadFrom.Configuration(hostBuilder.Configuration);
            var mt = new ExpressionTemplate("[{@t:yyyy-MM-dd'T'HH:mm:ss} {@l:u3} {Substring(SourceContext, LastIndexOf(SourceContext, '.') + 1)}] {@m}\n{@x}");
            configuration.WriteTo.File(formatter: mt, context.GetRequiredService<IAppPathProvider>().LogFilePath);
            if (Debugger.IsAttached)
                configuration.WriteTo.Debug();
        });

        var services = hostBuilder.Services;

        // Default Activation Handler
        services.AddTransient<ActivationHandler<LaunchActivatedEventArgs>, DefaultActivationHandler>();

        // Other Activation Handlers
        services.AddTransient<IActivationHandler, FirstTimeStartupActivationHandler>();

        // Services
        // Clock seam: Core services take TimeProvider instead of calling DateTime.Now, which is what
        // makes retry delays and timestamps controllable from tests.
        services.AddSingleton(TimeProvider.System);

        // Shutdown state machine: replaces the three static flags that used to live on App.
        services.AddSingleton<AppLifecycleState>();

        // Debug builds get their own settings folder so a dev build never shares state with an
        // installed copy. The build-configuration switch lives here, in the composition root.
        var settingsFolderSuffix =
#if DEBUG
            "_Debug";
#else
            string.Empty;
#endif
        services.AddSingleton(new LocalSettingsServiceOptions { FolderSuffix = settingsFolderSuffix });

        // Paths are resolved once here so every consumer shares the same roots. Debug builds get their
        // own temp folder, so a dev instance can never delete an installed copy's scratch files on shutdown.
        services.AddSingleton<IAppPathProvider>(new AppPathProvider(
            tempDirectory: Path.Combine(Path.GetTempPath(), AppPathProvider.TempFolderName + settingsFolderSuffix)));

        services.AddSingleton<ILocalSettingsService, LocalSettingsService>();
        services.AddSingleton<IThemeSelectorService, ThemeSelectorService>();
        services.AddSingleton<INavigationViewService, NavigationViewService>();

        services.AddSingleton<IActivationService, ActivationService>();
        services.AddSingleton<INavigationService, NavigationService>();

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

        // Core Services
        services.AddSingleton<IFileService, FileService>();
        services.AddSingleton<IGameService, GameService>();
        services.AddSingleton<ISkinManagerService, SkinManagerService>();
        services.AddSingleton<ModCrawlerService>();
        services.AddSingleton<ModSettingsService>();
        services.AddSingleton<ModPresetHandlerService>();
        services.AddSingleton<KeySwapService>();

        // The resw-backed factory keeps the loose Strings/<culture> files editable after deployment.
        // It replaces the default ResourceManagerStringLocalizerFactory registered by AddLocalization,
        // and UidLocalizer drives the Uids attached property used by XAML.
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

        // Even though I've followed the docs, I keep getting "Exception thrown: 'System.IO.IOException' in System.Net.Sockets.dll"
        // I've read just about every microsoft docs page httpclients, and I can't figure out what I'm doing wrong
        // Also tried with httpclientfactory, but that didn't work either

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

        // I'm preeeetty sure this is not correctly set up, not used to polly 8.x.x
        // But it does rate limit, so I guess it's fine for now
        services.AddResiliencePipeline(ApiGameBananaClient.HttpClientName, (builder, context) =>
        {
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
                // This is never called, so I'm not sure if this is correct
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

        // Views and ViewModels
        // Navigable pages are registered together with their PageService mapping, so the page registry
        // and the container can never drift apart. AddPage<VM, Page>() also registers both types.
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

        // Views that are not navigation targets (shell, dialogs, sub-view models).
        services.AddTransient<ShellPage>();
        services.AddTransient<ShellViewModel>();
        services.AddTransient<CommandProcessViewer>();
        services.AddTransient<CommandProcessViewerViewModel>();
        services.AddTransient<CreateCommandView>();
        services.AddTransient<CreateCommandViewModel>();
        services.AddTransient<ModPaneVM>();
        services.AddTransient<ModGridVM>();
        services.AddTransient<ContextMenuVM>();

        // Configuration
        services.AddOptions<JasmHttpOptions>()
            .Bind(hostBuilder.Configuration.GetSection(JasmHttpOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<ModRandomizationService>();

        _host = hostBuilder.Build();

        // The host is never started, so ValidateOnStart would never run on its own.
        // Reading the value once applies the data-annotation validation eagerly.
        _ = _host.Services.GetRequiredService<IOptions<JasmHttpOptions>>().Value;

        InjectServiceLocator.Services = _host.Services;

        UnhandledException += App_UnhandledException;
    }

    // Incremented when an error window is opened, decremented when it is closed
    // Just avoid spamming the user with error windows
    private int _errorWindowsOpen = 0;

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

        // show error dialog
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
            // If there are too many error windows open, just close the app
            // This is to prevent the app from spamming the user with error windows
            Environment.Exit(1);
        }
    }


    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Environment.SetEnvironmentVariable("WEBVIEW2_USE_VISUAL_HOSTING_FOR_OWNED_WINDOWS", "1");
        await _host.Services.GetRequiredService<ILanguageLocalizer>().InitializeAsync();
        _host.Services.GetRequiredService<UidLocalizer>(); // subscribes to Uids + LanguageChanged
        NotImplemented.NotificationManager = _host.Services.GetRequiredService<NotificationManager>();
        base.OnLaunched(args);
        await _host.Services.GetRequiredService<IActivationService>().ActivateAsync(args).ConfigureAwait(false);
    }
}