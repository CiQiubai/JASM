using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using WindowsInput;


// 退出码：
// 0：成功
// 1：未处理的异常
// 2：参数错误

// 命令：
// -2：存活检查
// -1：退出
// 0：刷新当前生效的原神 Mod（兼容旧客户端）
// 0 <进程名>：刷新指定游戏的 Mod，进程名必须在白名单内

/// <summary>
/// 以更高权限运行的辅助进程：通过命名管道接收命令，并向前台游戏窗口发送刷新热键。
/// </summary>
internal class Program
{
    /// <summary>
    /// 允许刷新的游戏进程名白名单（不含 .exe）。
    /// </summary>
    private static readonly HashSet<string> AllowedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "GenshinImpact",
        "StarRail",
        "Client-Win64-Shipping",
        "ZenlessZoneZero",
        "BH3",
        "Endfield"
    };

    /// <summary>裸 <c>0</c> 命令的向后兼容目标。</summary>
    private const string DefaultProcessName = "GenshinImpact";

    /// <summary>
    /// 程序入口。要求第一个参数为目标 Windows 用户名，用于限制管道访问权限。
    /// </summary>
    public static void Main(string[] args)
    {
        var userName = "";
        try
        {
            userName = args.First();
        }
        catch
        {
            Console.Error.WriteLine("Please provide a username");
            Environment.Exit(2);
        }

        try
        {
            StartPipeServer(userName);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            Environment.Exit(1);
        }
    }


    /// <summary>
    /// 创建并持续运行命名管道服务器，循环处理客户端发来的单行命令。
    /// </summary>
    static void StartPipeServer(string userName)
    {
        // 将用户名解析为 SID，仅授予该用户对管道的完全控制权限。
        var specificUserAccount = new NTAccount(userName);
        var specificUserSid = (SecurityIdentifier)specificUserAccount.Translate(typeof(SecurityIdentifier));

        var ps = new PipeSecurity();

        var userAccessRule = new PipeAccessRule(specificUserSid,
            PipeAccessRights.FullControl, AccessControlType.Allow);
        ps.AddAccessRule(userAccessRule);

        while (true)
        {
            // 每次连接都新建管道实例，仅允许一个连接。
            using var pipeServer = NamedPipeServerStreamConstructors.New("MyPipess", PipeDirection.In, 1,
                PipeTransmissionMode.Message,
                PipeOptions.Asynchronous, pipeSecurity: ps);
            Console.WriteLine("Waiting for connection...");

            pipeServer.WaitForConnection();
            Console.WriteLine("Connected!");
            Console.WriteLine("----------------------");


            using var reader = new StreamReader(pipeServer);
            var command = reader.ReadLine();
            Console.WriteLine("Received command: " + command);
            Console.WriteLine("From user: " + pipeServer.GetImpersonationUserName());

            switch (command)
            {
                case "-2":
                    // 存活检查：无需任何操作，保持进程运行即可。
                    break;
                case "-1":
                    Console.WriteLine("Exiting");
                    Environment.Exit(0);
                    return;
                default:
                    if (!TryParseRefreshCommand(command, out var processName))
                    {
                        Console.Error.WriteLine($"Unknown command: {command}");
                        break;
                    }

                    Console.WriteLine($"Refreshing {processName} Mods");
                    RefreshMods(processName);
                    break;
            }
        }
    }

    /// <summary>
    /// 解析刷新命令：<c>0</c> 或 <c>0 &lt;进程名&gt;</c>。
    /// 进程名必须是白名单内的固定值，不接受任意输入。
    /// </summary>
    private static bool TryParseRefreshCommand(string? command, out string processName)
    {
        processName = DefaultProcessName;

        if (string.IsNullOrWhiteSpace(command))
            return false;

        var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts[0] != "0")
            return false;

        // 裸 0：兼容旧客户端，固定刷新原神
        if (parts.Length == 1)
            return true;

        if (parts.Length != 2 || !AllowedProcessNames.Contains(parts[1]))
            return false;

        processName = parts[1];
        return true;
    }

    [DllImport("User32.dll")]
    static extern int SetForegroundWindow(IntPtr point);


    /// <summary>
    /// 将指定游戏的窗口置于前台，并模拟按下 F10 以刷新 Mod。
    /// </summary>
    static void RefreshMods(string processName)
    {
        var ptr = GetGameProcess(processName);

        if (ptr == null)
            return;


        _ = SetForegroundWindow(ptr.Value);

        // 按下与松开之间保留间隔，确保游戏能识别完整的按键事件。
        new InputSimulator().Keyboard
            .KeyDown(VirtualKeyCode.F10)
            .Sleep(100)
            .KeyUp(VirtualKeyCode.F10)
            .Sleep(100);
    }


    /// <summary>
    /// 查找指定游戏进程的主窗口句柄；进程不存在或存在多个实例时返回 <see langword="null"/>。
    /// </summary>
    static IntPtr? GetGameProcess(string processName)
    {
        var processes = Process.GetProcessesByName(processName);

        foreach (var process in processes)
        {
            Console.WriteLine("Title: " + process.MainWindowTitle);
        }

        // 存在多个同名进程时无法确定目标窗口，直接失败。
        if (processes.Length > 1)
        {
            Console.Error.WriteLine($"Multiple {processName}.exe processes found");
            return null;
        }

        var ptr = processes.FirstOrDefault()?.MainWindowHandle;
        if (ptr is null || ptr.Value == IntPtr.Zero)
        {
            Console.Error.WriteLine($"{processName}.exe process not found");
            return null;
        }

        return ptr;
    }
}

/*[DllImport("user32.dll")]
static extern bool PostMessage(IntPtr hWnd, UInt32 Msg, int wParam, int lParam);

const UInt32 WM_KEYDOWN = 0x0100;
const int VK_F10 = 0x79;

async Task RefreshGenshinMods()
{
    var ptr = GetGenshinProcess().MainWindowHandle;


    SetForegroundWindow(ptr);
    await Task.Delay(100);

    var success = PostMessage(ptr, WM_KEYDOWN, VK_F10, 0);

    Console.WriteLine(!success ? "Failed to send message" : "Sent message");
}*/

/*async Task RefreshGenshinModsWinInput()
{
    var ptr = GetGenshinProcess().MainWindowHandle;

    SetForegroundWindow(ptr);
    await Task.Delay(1000);

    await WindowsInput.Simulate.Events()
        .Click(KeyCode.F10)
        .Invoke();
}*/