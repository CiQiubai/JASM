using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.Services.CommandService.JsonModels;

/// <summary>
/// 命令定义的 JSON 序列化模型。
/// </summary>
internal class JsonCommandDefinition
{
    /// <summary>命令唯一标识。</summary>
    public required Guid Id { get; set; }

    /// <summary>创建时间。</summary>
    public required DateTime CreateTime { get; set; }

    /// <summary>显示名称。</summary>
    public required string DisplayName { get; set; }

    /// <summary>要执行的命令。</summary>
    public required string Command { get; set; }

    /// <summary>命令参数，为空时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Arguments { get; set; }

    /// <summary>工作目录，为空时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WorkingDirectory { get; set; }

    /// <summary>是否使用 Shell 执行。</summary>
    public required bool UseShellExecute { get; set; }

    /// <summary>是否创建窗口。</summary>
    public required bool CreateWindow { get; set; }

    /// <summary>是否以管理员身份运行。</summary>
    public required bool RunAsAdmin { get; set; }

    /// <summary>主应用退出时是否终止该进程。</summary>
    public required bool KillOnMainAppExit { get; set; }
}