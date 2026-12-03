using JASM.ModManager.Core.Helpers;
using System.Diagnostics;

namespace JASM.ModManager.Core.Services.CommandService.Models;

/// <summary>
/// 创建命令后返回的对象，用于跟踪并与其底层进程交互。
/// </summary>
public sealed class ProcessCommand
{
    private readonly Process _process;
    private readonly CommandContext _context;

    internal InternalCreateCommandOptions InternalCreateOptions { get; }

    /// <summary>本次命令的执行选项。</summary>
    public CommandExecutionOptions Options => InternalCreateOptions.ExecutionOptions;

    /// <summary>本次运行的唯一标识。</summary>
    public Guid RunId => _context.RunId;

    /// <summary>对应的命令定义标识。</summary>
    public Guid CommandDefinitionId => InternalCreateOptions.CommandDefinitionId;

    /// <summary>命令的显示名称。</summary>
    public string DisplayName => InternalCreateOptions.DisplayName;

    /// <summary>实际执行的完整命令行（文件名 + 参数）。</summary>
    public string FullCommand => _process.StartInfo.FileName + " " + _process.StartInfo.Arguments;

    internal ProcessCommand(Process process, InternalCreateCommandOptions options,
        CommandContext context)
    {
        _process = process;
        InternalCreateOptions = options;
        _context = context;

        CanWriteInputReadOutput = InternalCreateOptions.ExecutionOptions.CanRedirectInputOutput();
    }

    /// <summary>命令是否已启动过。</summary>
    public bool HasBeenStarted { get; private set; }

    /// <summary>是否可以写入标准输入并读取输出（取决于执行选项）。</summary>
    public bool CanWriteInputReadOutput { get; private set; }

    /// <summary>进程是否已退出。</summary>
    public bool HasExited { get; private set; }

    /// <summary>进程当前是否仍在运行。</summary>
    public bool IsRunning => !HasExited;

    /// <summary>进程退出码；尚未退出时保持默认占位值。</summary>
    public int ExitCode { get; private set; } = 1337;

    /// <summary>命令成功启动时触发。</summary>
    public event EventHandler? Started;

    /// <summary>进程退出时触发。</summary>
    public event EventHandler? Exited;

    /// <summary>收到标准输出数据时触发。</summary>
    public event EventHandler<DataReceivedEventArgs>? OutputDataReceived;

    /// <summary>收到标准错误数据时触发。</summary>
    public event EventHandler<DataReceivedEventArgs>? ErrorDataReceived;


    /// <summary>
    /// 启动底层进程，并订阅输出与退出事件。
    /// </summary>
    /// <returns>进程是否成功启动。</returns>
    /// <exception cref="InvalidOperationException">命令已启动过，或使用 Shell 执行时工作目录不存在。</exception>
    public bool Start()
    {
        if (HasBeenStarted)
            throw new InvalidOperationException("Cannot start a command that has already been started");

        _process.Exited += ExitHandler;


        var currentWorkingDirectory = Environment.CurrentDirectory;

        // UseShellExecute / RunAsAdmin 时 .NET 会忽略 StartInfo.WorkingDirectory，
        // 因此临时切换进程级当前目录，启动后再恢复。
        if ((Options.UseShellExecute || Options.RunAsAdmin) && !_process.StartInfo.WorkingDirectory.IsNullOrEmpty())
        {
            if (Directory.Exists(_process.StartInfo.WorkingDirectory))
            {
                Environment.CurrentDirectory = _process.StartInfo.WorkingDirectory;
            }
            else
            {
                throw new InvalidOperationException(
                    "Working directory does not exist for a command using shell execute");
            }
        }

        bool result;
        try
        {
            result = _process.Start();
        }
        catch (Exception)
        {
            _process.Exited -= ExitHandler;
            throw;
        }
        finally
        {
            Environment.CurrentDirectory = currentWorkingDirectory;
        }

        HasBeenStarted = true;
        _context.StartTime = DateTime.Now;

        if (CanWriteInputReadOutput)
        {
            _process.OutputDataReceived += (_, args) => OutputDataReceived?.Invoke(this, args);
            _process.ErrorDataReceived += (_, args) => ErrorDataReceived?.Invoke(this, args);

            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
        }

        Started?.Invoke(this, EventArgs.Empty);

        _process.Refresh();
        return result;
    }

    // 进程退出回调：记录退出码与结束时间，释放进程资源并通知订阅者。
    private void ExitHandler(object? sender, EventArgs args)
    {
        HasExited = true;
        ExitCode = _process.ExitCode;
        _context.EndTime = DateTime.Now;
        _process.Dispose();
        Exited?.Invoke(this, args);
    }

    /// <summary>
    /// 异步等待进程退出；若已退出则立即返回。
    /// </summary>
    /// <param name="cancellationToken">取消令牌；取消时不再等待（不会终止进程）。</param>
    public async Task WaitForExitAsync(CancellationToken cancellationToken = default)
    {
        if (HasExited)
            return;

        // Process.WaitForExitAsync 基于 Exited 事件注册回调，不会占用线程池线程；
        // 旧实现用 Task.Run 包装同步 WaitForExit，属于 sync-over-async。
        try
        {
            await _process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // 进程已在等待开始前退出（ExitHandler 已释放 Process），视为完成。
        }
    }


    /// <summary>
    /// 向进程标准输入写入文本。
    /// </summary>
    /// <param name="input">要写入的内容。</param>
    /// <param name="appendNewLine">是否在末尾追加换行符，默认追加。</param>
    /// <exception cref="InvalidOperationException">进程不支持输入重定向或已退出。</exception>
    public async Task WriteInputAsync(string? input, bool appendNewLine = true)
    {
        if (!CanWriteInputReadOutput)
            throw new InvalidOperationException("Cannot write input to a process that uses shell execute");

        if (HasExited)
            throw new InvalidOperationException("Cannot write input to a process that has exited");

        var inputToWrite = input + (appendNewLine ? Environment.NewLine : string.Empty);

        await _process.StandardInput.WriteAsync(inputToWrite).ConfigureAwait(false);
    }


    /// <summary>
    /// 终止进程并等待其退出。
    /// </summary>
    /// <returns>进程退出码。</returns>
    public async Task<int> KillAsync()
    {
        if (HasExited)
            return ExitCode;

        _process.Kill();
        await WaitForExitAsync().ConfigureAwait(false);
        return ExitCode;
    }
}