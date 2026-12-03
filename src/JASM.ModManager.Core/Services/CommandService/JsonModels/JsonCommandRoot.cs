using System.Text.Json.Serialization;

namespace JASM.ModManager.Core.Services.CommandService.JsonModels;

/// <summary>
/// 命令配置文件的根节点 JSON 模型。
/// </summary>
internal class JsonCommandRoot
{
    /// <summary>普通命令定义列表。</summary>
    public JsonCommandDefinition[] Commands { get; set; } = [];

    /// <summary>启动游戏的命令，为空时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonCommandDefinition? StartGameCommand { get; set; }

    /// <summary>启动模型导入器的命令，为空时不写入 JSON。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonCommandDefinition? StartGameModelImporter { get; set; }
}