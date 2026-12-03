using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;

namespace JASM.ModManager.WinUI.Services;

/// <summary>
/// 全局搜索服务：持有游戏服务与皮肤管理器服务，供应用范围内的搜索功能使用。
/// </summary>
public sealed class GlobalSearchService
{
    private readonly IGameService _gameService;
    private readonly ISkinManagerService _skinManagerService;

    /// <summary>创建全局搜索服务。</summary>
    /// <param name="gameService">提供游戏与角色信息的服务。</param>
    /// <param name="skinManagerService">提供模组/皮肤管理能力的服务。</param>
    public GlobalSearchService(IGameService gameService, ISkinManagerService skinManagerService)
    {
        _gameService = gameService;
        _skinManagerService = skinManagerService;
    }
}