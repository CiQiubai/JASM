using System.Diagnostics;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.Services.CommandService.Models;

/// <summary>
/// 命令执行选项，映射到 <see cref="ProcessStartInfo"/> 的相应配置。
/// 对象可被标记为只读，此后所有 setter 都会抛出异常。
/// </summary>
public class CommandExecutionOptions
{
    private bool _useShellExecute;
    private bool _createWindow;
    private bool _runAsAdmin;
    private string? _workingDirectory;
    private string? _arguments;
    private string _command = "";

    /// <summary>是否为只读；为 <c>true</c> 时禁止修改任何属性。</summary>
    [JsonIgnore]
    public bool IsReadOnly { get; internal set; }

    // 只读检查的辅助方法：未只读时才写入字段。
    private void ThrowIfReadOnly<T>(ref T value, T valueToSet)
    {
        if (IsReadOnly)
            throw new InvalidOperationException("The object is read-only");

        value = valueToSet;
    }


    /// <inheritdoc cref="ProcessStartInfo.UseShellExecute"/>
    public bool UseShellExecute
    {
        get => _useShellExecute;
        set => ThrowIfReadOnly(ref _useShellExecute, value);
    }

    /// <inheritdoc cref="ProcessStartInfo.CreateNoWindow"/>
    public bool CreateWindow
    {
        get => _createWindow;
        set => ThrowIfReadOnly(ref _createWindow, value);
    }

    /// <summary>
    /// 若为 true，则以管理员身份执行命令；这要求 <see cref="UseShellExecute"/> 为 true。
    /// </summary>
    public bool RunAsAdmin
    {
        get => _runAsAdmin;
        set => ThrowIfReadOnly(ref _runAsAdmin, value);
    }


    /// <summary>
    /// 工作目录；为 <c>null</c> 时使用 JASM 的工作目录。
    /// </summary>
    public string? WorkingDirectory
    {
        get => _workingDirectory;
        set => ThrowIfReadOnly(ref _workingDirectory, value);
    }

    /// <summary>
    /// 命令参数；变量替换在执行命令时进行。
    /// </summary>
    public string? Arguments
    {
        get => _arguments;
        set => ThrowIfReadOnly(ref _arguments, value);
    }

    /// <summary>
    /// 可执行文件的完整路径，或位于用户 PATH 中的命令名。
    /// </summary>
    public required string Command
    {
        get => _command;
        set
        {
            if (value is null)
                throw new ArgumentNullException(nameof(Command));

            ThrowIfReadOnly(ref _command, value);
        }
    }

    /// <summary>
    /// 判断当前配置是否允许重定向标准输入输出。
    /// 只有不使用 Shell、不创建窗口且不以管理员运行时才可重定向。
    /// </summary>
    public bool CanRedirectInputOutput()
    {
        return !UseShellExecute && !CreateWindow && !RunAsAdmin;
    }


    /// <summary>
    /// 创建当前选项的副本。
    /// </summary>
    public CommandExecutionOptions Clone()
    {
        return new CommandExecutionOptions()
        {
            Command = Command,
            Arguments = Arguments,
            WorkingDirectory = WorkingDirectory,
            CreateWindow = CreateWindow,
            RunAsAdmin = RunAsAdmin,
            UseShellExecute = UseShellExecute
        };
    }

    /// <summary>
    /// 判断命令、参数或工作目录中是否包含特殊变量。
    /// 未指定变量集合时按变量名做精确匹配，否则按子串包含判断。
    /// </summary>
    /// <param name="specialVariables">可选的限定变量名集合，未提供时检查全部特殊变量。</param>
    /// <returns>存在匹配的特殊变量时返回 <c>true</c>。</returns>
    public bool HasAnySpecialVariables(IEnumerable<string>? specialVariables = null)
    {
        var strings = new[] { Command, Arguments, WorkingDirectory };

        if (specialVariables is null)
            return strings.Any(s => SpecialVariables.AllVariables.Contains(s));

        // 仅保留合法变量名，再判断各字段是否包含其中之一。
        specialVariables = specialVariables.Where(s => SpecialVariables.AllVariables.Contains(s));

        return strings.Where(s => s is not null).Any(s => specialVariables.Any(s!.Contains));
    }
}