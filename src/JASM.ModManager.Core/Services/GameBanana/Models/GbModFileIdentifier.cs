namespace JASM.ModManager.Core.Services.GameBanana.Models;

/// <summary>
/// 表示 GameBanana 上某个模组文件的唯一标识（模组 Id + 文件 Id）。
/// </summary>
/// <param name="ModId">所属模组的 Id。</param>
/// <param name="ModFileId">模组文件的 Id。</param>
public record GbModFileIdentifier(GbModId ModId, GbModFileId ModFileId);