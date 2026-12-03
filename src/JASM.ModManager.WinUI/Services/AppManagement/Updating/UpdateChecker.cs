using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models.Options;
using Microsoft.Extensions.Logging;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JASM.ModManager.WinUI.Services.AppManagement.Updating;

/// <summary>应用更新检查器：定期从 GitHub Releases 拉取最新版本并发出通知。</summary>
public sealed partial class UpdateChecker
{
    private readonly ILogger<UpdateChecker> _logger;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly Notifications.NotificationManager _notificationManager;

    /// <summary>当前应用的版本。</summary>
    public Version CurrentVersion { get; private set; }
    /// <summary>最近一次从远端获取到的版本。</summary>
    public Version? LatestRetrievedVersion { get; private set; }
    /// <summary>发现新版本时触发。</summary>
    public event EventHandler<NewVersionEventArgs>? NewVersionAvailable;
    private Version? _ignoredVersion;
    /// <summary>用户选择忽略的版本。</summary>
    public Version? IgnoredVersion => _ignoredVersion;
    private bool _disableChecker;
    private CancellationTokenSource _cancellationTokenSource;

    private const string ReleasesApiUrl = "https://api.github.com/repos/Jorixon/JASM/releases?per_page=2";

    /// <summary>创建更新检查器，并读取当前程序集版本。</summary>
    /// <param name="localSettingsService">本地设置服务。</param>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="cancellationToken">用于停止检查循环的取消令牌。</param>
    public UpdateChecker(ILocalSettingsService localSettingsService,
        Notifications.NotificationManager notificationManager, ILogger<UpdateChecker> logger,
        CancellationToken cancellationToken = default)
    {
        _localSettingsService = localSettingsService;
        _notificationManager = notificationManager;
        _logger = logger;
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var version = Assembly.GetExecutingAssembly().GetName().Version;

        if (version is null)
        {
            _logger.LogError("Failed to get current version");
            _disableChecker = true;
            CurrentVersion = new Version(0, 0, 0, 0);
            return;
        }

        CurrentVersion = version;
    }

    /// <summary>读取更新检查设置，并启动后台检查循环。</summary>
    public async Task InitializeAsync()
    {
        var options = await _localSettingsService.ReadSettingAsync<UpdateCheckerOptions>(UpdateCheckerOptions.Key) ??
                      new UpdateCheckerOptions();
        if (options.IgnoreNewVersion is not null)
            _ignoredVersion = options.IgnoreNewVersion;

        // 已忽略的版本不高于当前版本时，该忽略记录已无意义，清除之
        if (options.IgnoreNewVersion is not null && options.IgnoreNewVersion <= CurrentVersion)
        {
            options.IgnoreNewVersion = null;
            await _localSettingsService.SaveSettingAsync(UpdateCheckerOptions.Key, options);
        }


        InitCheckerLoop(_cancellationTokenSource.Token);
    }

    /// <summary>忽略当前已检索到的最新版本，不再提示更新。</summary>
    public async Task IgnoreCurrentVersionAsync()
    {
        var options = await _localSettingsService.ReadSettingAsync<UpdateCheckerOptions>(UpdateCheckerOptions.Key) ??
                      new UpdateCheckerOptions();
        options.IgnoreNewVersion = LatestRetrievedVersion;
        await _localSettingsService.SaveSettingAsync(UpdateCheckerOptions.Key, options);
        _ignoredVersion = LatestRetrievedVersion;
        OnNewVersionAvailable(new Version());
    }

    // 后台循环：每 2 小时检查一次更新；发生非取消类异常时停止循环
    private void InitCheckerLoop(CancellationToken cancellationToken)
    {
        Task.Factory.StartNew(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
                try
                {
                    await CheckForUpdatesAsync(cancellationToken);
                    await Task.Delay(TimeSpan.FromHours(2), cancellationToken);
                }
                catch (TaskCanceledException)
                {
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to check for updates. Stopping Update checker");
                    break;
                }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }


    private async Task CheckForUpdatesAsync(CancellationToken cancellationToken)
    {
        if (_disableChecker)
            return;

        var latestVersion = await GetLatestVersionAsync(cancellationToken);

        if (latestVersion is null)
        {
            _logger.LogWarning("No versions found, latestVersion is null");
            return;
        }

        if (CurrentVersion == latestVersion || LatestRetrievedVersion == latestVersion)
        {
            _logger.LogDebug("No new version available");
            return;
        }


        if (CurrentVersion < latestVersion)
        {
            // 用户已忽略的版本不低于新版本时，不重复提示
            if (_ignoredVersion is not null && _ignoredVersion >= latestVersion)
                return;
            LatestRetrievedVersion = latestVersion;
            OnNewVersionAvailable(latestVersion);
        }
    }

    private async Task<Version?> GetLatestVersionAsync(CancellationToken cancellationToken)
    {
        using var httpClient = CreateHttpClient();

        var result = await httpClient.GetAsync(ReleasesApiUrl, cancellationToken);
        if (!result.IsSuccessStatusCode)
        {
            _logger.LogError("Failed to get latest version from GitHub. Status Code: {StatusCode}, Reason: {ReasonPhrase}",
                result.StatusCode, result.ReasonPhrase);
            return null;
        }

        var text = await result.Content.ReadAsStringAsync(cancellationToken);
        var gitHubReleases =
            JsonSerializer.Deserialize<GitHubRelease[]>(text, Json.Options) ?? Array.Empty<GitHubRelease>();

        var latestReleases = gitHubReleases.Where(r => !r.PreRelease);
        var latestVersion = latestReleases.Select(r => new Version(r.TagName?.Trim('v') ?? "")).Max();
        return latestVersion;
    }

    private HttpClient CreateHttpClient()
    {
        var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        httpClient.DefaultRequestHeaders.Add("User-Agent", "JASM-Just_Another_Skin_Manager-Update-Checker");
        return httpClient;
    }


    /// <summary>取消并停止更新检查循环。</summary>
    public void CancelAndStop()
    {
        if (_cancellationTokenSource is null || _cancellationTokenSource.IsCancellationRequested)
            return;
        var cts = _cancellationTokenSource;
        _cancellationTokenSource = null!;
        cts.Cancel();
        cts.Dispose();
        _logger.LogDebug("JASM update checker stopped");
    }

    private void OnNewVersionAvailable(Version e)
    {
        NewVersionAvailable?.Invoke(this, new NewVersionEventArgs(e));
    }


    /// <summary>新版本可用事件的参数。</summary>
    public class NewVersionEventArgs : EventArgs
    {
        /// <summary>发现的新版本。</summary>
        public Version Version { get; }

        /// <summary>创建新版本事件参数。</summary>
        /// <param name="version">发现的新版本。</param>
        public NewVersionEventArgs(Version version)
        {
            Version = version;
        }
    }


    // GitHub Releases API 返回条目的最小映射
    private class GitHubRelease
    {
        [JsonPropertyName("target_commitish")]
        public string? TargetCommitish { get; set; }

        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("prerelease")]
        public bool PreRelease { get; set; }

        [JsonPropertyName("published_at")]
        public DateTime PublishedAt { get; set; } = DateTime.MinValue;
    }
}