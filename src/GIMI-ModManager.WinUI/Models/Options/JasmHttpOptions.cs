using System.ComponentModel.DataAnnotations;

namespace GIMI_ModManager.WinUI.Models.Options;

/// <summary>
/// Bound from the <c>Jasm:Http</c> section of <c>appsettings.json</c> and applied to the default
/// <see cref="System.Net.Http.HttpClient"/> resilience pipeline. Validated at startup so a bad
/// configuration fails fast instead of surfacing as a mysterious retry pattern.
/// </summary>
public sealed class JasmHttpOptions
{
    public const string Section = "Jasm:Http";

    [Range(0, 10)]
    public int MaxRetryAttempts { get; set; } = 3;

    [Range(1, 60_000)]
    public int RetryDelayMilliseconds { get; set; } = 500;
}
