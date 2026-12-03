namespace JASM.ModManager.Core.GamesService.JsonModels;

/// <summary>
/// 武器的 JSON 配置模型。
/// </summary>
internal class JsonWeapon : JsonBaseModdableObject
{
    /// <summary>
    /// 武器稀有度。
    /// </summary>
    public int Rarity { get; set; }

    /// <summary>
    /// 武器类型的内部名。
    /// </summary>
    public string Type { get; set; } = string.Empty;
}