using Microsoft.UI.Xaml;
using Serilog;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using WinUIEx;
using UnhandledExceptionEventArgs = Microsoft.UI.Xaml.UnhandledExceptionEventArgs;

// 如需了解更多关于 WinUI、WinUI 项目结构以及我们的项目模板的信息，请参见：http://aka.ms/winui-project-info.

namespace JASM.AutoUpdater;

/// <summary>
/// 提供应用程序特定的行为，以补充默认的 Application 类。
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// 初始化单例应用程序对象。这是最先执行的自定义代码，逻辑上相当于 main() 或 WinMain()。
    /// </summary>
    public App()
    {
        InitializeComponent();


        var logger = CreateLogger();

        Log.Logger = logger;
        LoggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(logger, dispose: false);
    }

    /// <summary>
    /// 供其他类型创建分类日志器的全局日志工厂。
    /// </summary>
    internal static Microsoft.Extensions.Logging.ILoggerFactory LoggerFactory { get; private set; } = null!;

    private static ILogger CreateLogger() => new LoggerConfiguration()
        .Enrich.FromLogContext()
        .MinimumLevel.Information()
        .WriteTo.File(_logFilePath)
        .WriteTo.Console()
        .CreateLogger();

    // 日志写入可执行文件所在目录下的 logs 子目录。
    private static readonly string _logFilePath =
        $@"{Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)}\logs\auto-updater-log.txt";

    /// <summary>
    /// 应用程序启动时调用。
    /// </summary>
    /// <param name="args">有关启动请求和进程的详细信息。</param>
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Information("AutoUpdater OnLaunched");

        _mainWindow = new MainWindow();
        _mainWindow.Activate();
        _mainWindow.SetWindowSize(900, 600);
        // 更新器窗口固定尺寸：禁止最大化、最小化和调整大小。
        _mainWindow.IsMaximizable = false;
        _mainWindow.IsMinimizable = false;
        _mainWindow.IsResizable = false;
        _mainWindow.Title = "JASM Auto Updater";

        var arguments = Environment.GetCommandLineArgs();

        // 第一个命令行参数（若存在）视为当前已安装的 JASM 版本号。
        _mainWindow.Content = new MainPage(arguments.Skip(1).FirstOrDefault() ?? string.Empty);
        _mainWindow.BringToFront();

        UnhandledException += OnUnhandledException;
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled exception");
        Log.Information("------");
        // 先关闭并刷新日志，避免弹窗期间日志文件被占用。
        Log.CloseAndFlush();

        e.Handled = true;

        // 使用原生 Win32 MessageBox 询问用户是退出程序还是忽略错误继续。
        var result = PInvoke.MessageBox(
            new HWND(WinRT.Interop.WindowNative.GetWindowHandle(_mainWindow)),
            $"Check the logs file for more info: {_logFilePath}\n\n" +
            $"Press Yes to close the program. Press No to ignore the error and continue",
            $"An error occured: {e.Exception.GetType()} | {e.Exception.Message ?? "null"}",
            MESSAGEBOX_STYLE.MB_ICONSTOP | MESSAGEBOX_STYLE.MB_YESNO | MESSAGEBOX_STYLE.MB_APPLMODAL |
            MESSAGEBOX_STYLE.MB_SETFOREGROUND);

        if (result == MESSAGEBOX_RESULT.IDYES)
        {
            Current.Exit();
            return;
        }

        // 用户选择忽略错误：重建日志器，并在 UI 线程上停止更新流程。
        Log.Logger = CreateLogger();
        LoggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(Log.Logger, dispose: false);

        var mainPage = _mainWindow.Content as MainPage;
        _mainWindow.DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                mainPage?.ViewModel?.Stop("An unknown error occured..");
            }
            catch (Exception)
            {
                return;
            }
        });

        return;
    }

    internal static MainWindow _mainWindow = null!;
}