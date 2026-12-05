using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;

namespace JASM.ModManager.Core.Services.GameDiscovery.Sources;

/// <summary>
/// 返回用户已保存的导入器根目录，优先级最高。
/// </summary>
/// <param name="configuredImporterRoot">已保存的导入器根；为空时不产生候选。</param>
public sealed class ConfiguredPathInstallationSource(string? configuredImporterRoot) : IGameInstallationSource
{
    /// <summary>来源权重。</summary>
    public const int Weight = 1000;

    /// <inheritdoc />
    public string Name => nameof(ConfiguredPathInstallationSource);

    /// <inheritdoc />
    public IReadOnlyList<GameInstallationCandidate> GetCandidates(GameDiscoveryOptions options)
    {
        var root = GameInstallationProbe.Normalize(configuredImporterRoot);

        return root is null
            ? []
            : [new GameInstallationCandidate(null, root, GameDiscoverySource.ConfiguredPath)];
    }
}