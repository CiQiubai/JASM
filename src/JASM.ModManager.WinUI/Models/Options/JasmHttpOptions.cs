using System.ComponentModel.DataAnnotations;

namespace JASM.ModManager.WinUI.Models.Options;

/// <summary>
/// 从 <c>appsettings.json</c> 的 <c>Jasm:Http</c> 节绑定，并应用到默认
/// <see cref="System.Net.Http.HttpClient"/> 的重试弹性管道。启动时会进行校验，
/// 以便配置错误时立即失败，而不是表现为难以理解的重复重试行为。
/// </summary>
public sealed class JasmHttpOptions
{
    /// <summary>
    /// 配置节名称。
    /// </summary>
    public const string Section = "Jasm:Http";

    /// <summary>
    /// 最大重试次数，取值范围 0 到 10。
    /// </summary>
    [Range(0, 10)]
    public int MaxRetryAttempts { get; set; } = 3;

    /// <summary>
    /// 每次重试前的延迟（毫秒），取值范围 1 到 60000。
    /// </summary>
    [Range(1, 60_000)]
    public int RetryDelayMilliseconds { get; set; } = 500;
}
