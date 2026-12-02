using GIMI_ModManager.Core.Helpers;

namespace GIMI_ModManager.Core.Services.GameBanana;

/// <summary>
/// 基于异步本地存储（<see cref="AsyncLocal{T}"/>）的作用域标记，用于在当前异步流程中临时跳过 Polly 限流。
/// </summary>
public static class IgnorePollyLimiterScope
{
    private static readonly AsyncLocal<bool> _ignorePollyLimiterScope = new();

    /// <summary>当前异步流程是否处于忽略限流状态。</summary>
    public static bool IsIgnored => _ignorePollyLimiterScope.Value;

    /// <summary>
    /// 进入忽略限流状态；释放返回的对象时恢复原状态。
    /// </summary>
    public static IDisposable Ignore()
    {
        _ignorePollyLimiterScope.Value = true;

        return new DisposableAction(() => _ignorePollyLimiterScope.Value = false);
    }
}