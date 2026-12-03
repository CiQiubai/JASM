namespace JASM.ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 属性元素的 JSON 配置模型。
/// </summary>
internal class JsonElement : JsonBaseNameable
{
    /// <summary>
    /// 元素图标文件名。
    /// </summary>
    public string? Image { get; set; }
}