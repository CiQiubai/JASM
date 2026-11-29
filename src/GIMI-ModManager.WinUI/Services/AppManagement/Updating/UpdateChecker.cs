using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Models.Options;
using Microsoft.Extensions.Logging;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Services.AppManagement.Updating;

public sealed partial class UpdateChecker
{
    [Inject]
    public partial ILogger<UpdateChecker> Logger { get; set; }

    private readonly ILocalSettingsService _localSettingsService;
    private readonly Notifications.NotificationManager _notificationManager;

    public Version CurrentVersion { get; private set; }
    public Version? LatestRetrievedVersion { get; private set; }
    public event EventHandler<NewVersionEventArgs>? NewVersionAvailable;
    private Version? _ignoredVersion;
    public Version? IgnoredVersion => _ignoredVersion;
    private bool _disableChecker;
    private CancellationTokenSource _cancellationTokenSource;

    private const string ReleasesApiUrl = "https://api.github.com/repos/Jorixon/JASM/releases?per_page=2";

    public UpdateChecker(ILocalSettingsService localSettingsService,
        Notifications.NotificationManager notificationManager, CancellationToken cancellationToken = default)
    {
        _localSettingsService = localSettingsService;
        _notificationManager = notificationManager;
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var version = Assembly.GetExecutingAssembly().GetName().Version;

        if (version is null)
        {
            Logger.LogError("Failed to get current version");
            _disableChecker = true;
            CurrentVersion = new Version(0, 0, 0, 0);
            return;
        }

        CurrentVersion = version;
    }

    public async Task InitializeAsync()
    {
        var options = await _localSettingsService.ReadSettingAsync<UpdateCheckerOptions>(UpdateCheckerOptions.Key) ??
                      new UpdateCheckerOptions();
        if (options.IgnoreNewVersion is not null)
            _ignoredVersion = options.IgnoreNewVersion;

        if (options.IgnoreNewVersion is not null && options.IgnoreNewVersion <= CurrentVersion)
        {
            options.IgnoreNewVersion = null;
            await _localSettingsService.SaveSettingAsync(UpdateCheckerOptions.Key, options);
        }


        InitCheckerLoop(_cancellationTokenSource.Token);
    }

    public async Task IgnoreCurrentVersionAsync()
    {
        var options = await _localSettingsService.ReadSettingAsync<UpdateCheckerOptions>(UpdateCheckerOptions.Key) ??
                      new UpdateCheckerOptions();
        options.IgnoreNewVersion = LatestRetrievedVersion;
        await _localSettingsService.SaveSettingAsync(UpdateCheckerOptions.Key, options);
        _ignoredVersion = LatestRetrievedVersion;
        OnNewVersionAvailable(new Version());
    }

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
                    Logger.LogError(e, "Failed to check for updates. Stopping Update checker");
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
            Logger.LogWarning("No versions found, latestVersion is null");
            return;
        }

        if (CurrentVersion == latestVersion || LatestRetrievedVersion == latestVersion)
        {
            Logger.LogDebug("No new version available");
            return;
        }


        if (CurrentVersion < latestVersion)
        {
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
            Logger.LogError("Failed to get latest version from GitHub. Status Code: {StatusCode}, Reason: {ReasonPhrase}",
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


    public void CancelAndStop()
    {
        if (_cancellationTokenSource is null || _cancellationTokenSource.IsCancellationRequested)
            return;
        var cts = _cancellationTokenSource;
        _cancellationTokenSource = null!;
        cts.Cancel();
        cts.Dispose();
        Logger.LogDebug("JASM update checker stopped");
    }

    private void OnNewVersionAvailable(Version e)
    {
        NewVersionAvailable?.Invoke(this, new NewVersionEventArgs(e));
    }


    public class NewVersionEventArgs : EventArgs
    {
        public Version Version { get; }

        public NewVersionEventArgs(Version version)
        {
            Version = version;
        }
    }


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