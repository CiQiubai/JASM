using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SharpCompress.Archives;
using SharpCompress.Common;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System;

namespace JASM.AutoUpdater;

/// <summary>
/// 自动更新器主页面视图模型，负责检查、下载、解压并安装最新版本。
/// </summary>
public partial class MainPageVM : ObservableRecipient
{
    private readonly ILogger<MainPageVM> _logger;
    // 更新过程中的临时工作目录，位于系统临时目录下。
    private readonly string _workDir = Path.Combine(Path.GetTempPath(), "JASM_Auto_Updater");
    private string _zipPath = string.Empty;
    private DirectoryInfo _extractedJasmFolder = null!;
    private DirectoryInfo _installedJasmFolder = null!;
    private string _newJasmExePath = string.Empty;

    [ObservableProperty]
    public partial bool InStartupView { get; set; } = true;

    [ObservableProperty]
    public partial bool UpdateProcessStarted { get; set; } = false;
    [ObservableProperty]
    public partial string LatestVersion { get; set; } = "-----";
    [ObservableProperty]
    public partial Uri DefaultBrowserUri { get; set; } = new("https://github.com/Jorixon/JASM/releases");

    /// <summary>
    /// 按时间倒序展示的进度日志集合。
    /// </summary>
    public ObservableCollection<LogEntry> ProgressLog { get; } = new();

    /// <summary>
    /// 当前更新流程所处阶段的进度状态。
    /// </summary>
    public UpdateProgress UpdateProgress { get; } = new();

    /// <summary>
    /// 已安装的 JASM 版本；无法解析时回退为 0.0.0.0。
    /// </summary>
    public Version InstalledVersion { get; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = false;
    [ObservableProperty]
    public partial bool FinishedSuccessfully { get; set; } = false;

    [ObservableProperty]
    public partial bool Stopped { get; set; }
    [ObservableProperty]
    public partial string? StopReason { get; set; }

    /// <summary>
    /// 创建视图模型。
    /// </summary>
    /// <param name="installedJasmVersion">已安装的 JASM 版本号字符串。</param>
    /// <param name="logger">日志记录器。</param>
    public MainPageVM(string installedJasmVersion, ILogger<MainPageVM> logger)
    {
        _logger = logger;
        // 版本号无法解析时使用 0.0.0.0，以强制走一次更新。
        InstalledVersion = Version.TryParse(installedJasmVersion, out var version) ? version : new Version(0, 0, 0, 0);
    }

    /// <summary>
    /// 执行完整的更新流程：检查版本、下载、解压、安装，并在结束后清理临时目录。
    /// </summary>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task StartUpdateAsync(CancellationToken cancellationToken)
    {
        UpdateProgress.Reset();
        IsLoading = true;
        InStartupView = false;
        UpdateProcessStarted = true;
        Stopped = false;
        StopReason = null;

        Log(InstalledVersion.Equals(new Version(0, 0, 0, 0))
            ? "Could not determine installed JASM version..."
            : $"Installed JASM version: {InstalledVersion}");


        try
        {
            var release = await IsNewerVersionAvailable(cancellationToken);
            UpdateProgress.NextStage();
            if (Stopped || release is null)
                return;

            // 各阶段之间稍作停顿，让用户能看清进度状态的变化。
            await Task.Delay(1000, cancellationToken);
            await DownloadLatestVersion(release, cancellationToken);
            UpdateProgress.NextStage();

            if (Stopped)
            {
                CleanUp();
                return;
            }

            await Task.Delay(1000, cancellationToken);
            await UnzipLatestVersion(cancellationToken);
            UpdateProgress.NextStage();

            if (Stopped)
            {
                CleanUp();
                return;
            }

            await Task.Delay(1000, cancellationToken);
            await InstallLatestVersion();
            if (Stopped)
            {
                CleanUp();
                return;
            }

            UpdateProgress.NextStage();
        }
        catch (TaskCanceledException)
        {
            Stop("User cancelled");
        }
        catch (OperationCanceledException)
        {
            Stop("User cancelled");
        }
        catch (Exception e)
        {
            Log("An error occurred!", e.Message);
            _logger.LogError(e, "An error occurred! Full error");
            Stop(e.Message);
        }
        finally
        {
            IsLoading = false;
        }

        if (Stopped)
        {
            CleanUp();
            return;
        }

        CleanUp();
        Finish();
    }


    private void Finish()
    {
        IsLoading = false;
        FinishedSuccessfully = true;
    }

    /// <summary>
    /// 查询 GitHub 上最新的正式版本，并判断其是否高于已安装版本。
    /// </summary>
    /// <returns>可更新的版本信息；无需更新或查找失败时返回 <see langword="null"/>。</returns>
    private async Task<GitHubRelease?> IsNewerVersionAvailable(CancellationToken cancellationToken)
    {
        var newestVersionFound = await GetLatestVersionAsync(cancellationToken);

        Log($"Newest version found: {newestVersionFound?.TagName}");

        var release = new GitHubRelease()
        {
            Version = new Version(newestVersionFound?.TagName?.Trim('v') ?? ""),
            PreRelease = newestVersionFound?.PreRelease ?? false,
            PublishedAt = newestVersionFound?.PublishedAt ?? DateTime.MinValue
        };

        if (release.Version <= InstalledVersion)
        {
            Stop("Installed version is newer than or equal to the newest version found on GitHub");
            return null;
        }

        // 发布资产中以 "JASM_" 开头的即为程序压缩包。
        var getJasmAsset = newestVersionFound?.Assets?.FirstOrDefault(a => a.Name?.StartsWith("JASM_") ?? false);

        if (getJasmAsset?.BrowserDownloadUrl is null)
        {
            Stop(
                "Could not find JASM archive in the newest release on GitHub. This may be due to the developer having to manually upload the zip which can take a few minutes. " +
                "If the problem persists, then you may have to update JASM manually");
            return null;
        }

        release.DownloadUrl = new Uri(getJasmAsset.BrowserDownloadUrl);
        release.BrowserUrl = new Uri(newestVersionFound?.HtmlUrl ?? "https://github.com/Jorixon/JASM/releases");
        release.FileName = getJasmAsset.Name ?? "JASM.zip";

        LatestVersion = release.Version.ToString();

        DefaultBrowserUri = release.BrowserUrl;

        return release;
    }

    /// <summary>
    /// 将更新流程标记为已停止，并记录停止原因。
    /// </summary>
    /// <param name="stopReason">停止原因的描述文本。</param>
    public void Stop(string stopReason)
    {
        Stopped = true;
        StopReason = stopReason;
    }

    /// <summary>
    /// 下载最新版本的压缩包到临时工作目录。
    /// </summary>
    private async Task DownloadLatestVersion(GitHubRelease gitHubRelease, CancellationToken cancellationToken)
    {
        // 每次下载前重建工作目录，避免残留旧文件。
        if (Directory.Exists(_workDir))
        {
            Directory.Delete(_workDir, true);
        }

        Directory.CreateDirectory(_workDir);


        _zipPath = Path.Combine(_workDir, gitHubRelease.FileName);
        if (File.Exists(_zipPath))
        {
            File.Delete(_zipPath);
        }

        var httpClient = CreateHttpClient();
        httpClient.DefaultRequestHeaders.Add("Accept", "application/octet-stream");

        Log("Downloading latest version...");
        var result = await httpClient.GetAsync(gitHubRelease.DownloadUrl, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!result.IsSuccessStatusCode)
        {
            Stop($"Failed to download latest version. Status Code: {result.StatusCode}, Reason: {result.ReasonPhrase}");
            return;
        }

        await using var stream = await result.Content.ReadAsStreamAsync(cancellationToken);

        await using var fileStream = File.Create(_zipPath);
        await stream.CopyToAsync(fileStream, cancellationToken);
        Log($"Latest version downloaded from {gitHubRelease.DownloadUrl}");
    }

    /// <summary>
    /// 将下载的压缩包解压到工作目录，并定位其中的 JASM 应用程序文件夹。
    /// </summary>
    private async Task UnzipLatestVersion(CancellationToken cancellationToken)
    {
        Log("Extracting downloaded archive...");

        try
        {
            // 解压为 CPU 密集型 IO 操作，放到线程池执行以免阻塞 UI 线程。
            await Task.Run(() => ExtractArchive(_zipPath, _workDir, cancellationToken), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            Stop($"Failed to extract downloaded archive: {e.Message}");
            return;
        }

        // 压缩包内通常包含一个以 "JASM" 开头的顶层文件夹。
        _extractedJasmFolder = new DirectoryInfo(_workDir).EnumerateDirectories().FirstOrDefault(folder =>
            folder.Name.StartsWith("JASM", StringComparison.CurrentCultureIgnoreCase))!;

        if (_extractedJasmFolder is null)
        {
            Stop("Failed to find JASM folder in extracted archive");
            return;
        }

        Log($"JASM Application folder extracted successfully. Path: {_extractedJasmFolder.FullName}");
    }

    private static void ExtractArchive(string archivePath, string extractPath, CancellationToken cancellationToken)
    {
        // .zip 交给系统内置实现，其他格式（7z、rar 等）交给 SharpCompress。
        if (Path.GetExtension(archivePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archivePath, extractPath, overwriteFiles: true);
            return;
        }

        using var archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.IsDirectory)
                continue;
            entry.WriteToDirectory(extractPath, new ExtractionOptions
            {
                ExtractFullPath = true,
                Overwrite = true,
                PreserveFileTime = false
            });
        }
    }

    /// <summary>
    /// 用解压出的新版本替换已安装的 JASM：先删除旧文件，再递归复制新文件。
    /// </summary>
    private async Task InstallLatestVersion()
    {
        // 自动更新器位于 JASM 目录的子目录中，因此取其父目录作为安装根目录。
        _installedJasmFolder = new DirectoryInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory)).Parent!;
        if (_installedJasmFolder is null)
        {
            Stop("Failed to find installed JASM folder in path");
            return;
        }

        const string jasmExe = "JASM - Just Another Skin Manager.exe";
        _newJasmExePath = Path.Combine(_installedJasmFolder.FullName, jasmExe);

        var containsJasmExe = false;
        var containsSystemFiles = false;
        var systemFileFound = string.Empty;
        // 属于用户数据、删除前需额外提醒的文件夹/文件。
        var warningFiles = new List<string>();

        foreach (var fileSystemInfo in _installedJasmFolder.EnumerateFileSystemInfos())
        {
            if (fileSystemInfo.Name.Equals(jasmExe,
                    StringComparison.CurrentCultureIgnoreCase))
            {
                containsJasmExe = true;
            }

            if (SystemEntries.WindowsEntries.Any(fileEntry => fileSystemInfo.Name.Equals(fileEntry,
                    StringComparison.CurrentCultureIgnoreCase)))
            {
                containsSystemFiles = true;
                systemFileFound = fileSystemInfo.Name;
            }

            if (fileSystemInfo.Name.Equals("3DMigoto Loader.exe", StringComparison.CurrentCultureIgnoreCase))
            {
                warningFiles.Add(fileSystemInfo.Name);
            }

            if (fileSystemInfo.Name.Equals("3dmigoto", StringComparison.CurrentCultureIgnoreCase))
            {
                warningFiles.Add(fileSystemInfo.Name);
            }

            if (fileSystemInfo.Name.Equals("Mods", StringComparison.CurrentCultureIgnoreCase))
            {
                warningFiles.Add("Mods");
            }
        }

        if (!containsJasmExe)
        {
            Stop(
                $"Failed to find '{jasmExe}' in installed JASM folder. Path: {_installedJasmFolder}");
            return;
        }

        if (containsSystemFiles)
        {
            Stop(
                $"JASM folder seems to contain windows system files, this should never happen. File Found: '{systemFileFound}' at " +
                $"Path: {_installedJasmFolder}");
            return;
        }

        var result = await ShowDeleteWarning(warningFiles);

        if (result is ContentDialogResult.Secondary or ContentDialogResult.None)
        {
            Stop("User cancelled");
            return;
        }

        var autoUpdaterFolder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);

        Log("Deleting old files...", $"Path: {_installedJasmFolder.FullName}");

        // 更新器自身、WebView2 用户数据以及日志目录需要保留，避免删除正在运行或用户数据。
        string[] doNotDeleteFiles = ["Elevator.exe", "JASM - Just Another Skin Manager.exe.WebView2", "logs"];

        foreach (var fileSystemInfo in _installedJasmFolder.EnumerateFileSystemInfos())
        {
            // 跳过自动更新器自身的文件夹。
            if (fileSystemInfo.Name.StartsWith(autoUpdaterFolder.Name,
                    StringComparison.CurrentCultureIgnoreCase))
            {
                continue;
            }

            if (doNotDeleteFiles.Any(fileEntry => fileSystemInfo.Name.Equals(fileEntry,
                    StringComparison.CurrentCultureIgnoreCase)))
            {
                _logger.LogInformation("Not deleting file: {FileName}", fileSystemInfo.Name);
                continue;
            }

            if (fileSystemInfo is DirectoryInfo directoryInfo)
                directoryInfo.Delete(true);
            else
                fileSystemInfo.Delete();
        }

        Log("Copying new files...", $"Path: {_installedJasmFolder.FullName}");

        await Task.Run(() => { CopyFilesRecursively(_extractedJasmFolder, _installedJasmFolder); });

        Log("JASM updated successfully");
    }

    // 参考：https://stackoverflow.com/questions/58744/copy-the-entire-contents-of-a-directory-in-c-sharp
    private static void CopyFilesRecursively(DirectoryInfo source, DirectoryInfo target)
    {
        foreach (var dir in source.GetDirectories())
            CopyFilesRecursively(dir, target.CreateSubdirectory(dir.Name));
        foreach (var file in source.GetFiles())
            file.CopyTo(Path.Combine(target.FullName, file.Name));
    }

    private void CleanUp()
    {
        Log("Cleaning up work dir...", _workDir);
        if (Directory.Exists(_workDir))
        {
            Directory.Delete(_workDir, true);
        }

        Log("Clean up finished");
    }

    // 取自 GIMI-ModManager.WinUI/Services/UpdateChecker.cs；只取最近两个发布以避免多余数据。
    private const string ReleasesApiUrl = "https://api.github.com/repos/Jorixon/JASM/releases?per_page=2";

    /// <summary>
    /// 调用 GitHub Releases API 获取最新的非预发布版本。
    /// </summary>
    /// <returns>最新正式版本；请求失败时返回 <see langword="null"/>。</returns>
    private async Task<ApiGitHubRelease?> GetLatestVersionAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Checking for latest version...");

        using var httpClient = CreateHttpClient();

        var result = await httpClient.GetAsync(ReleasesApiUrl, cancellationToken);
        if (!result.IsSuccessStatusCode)
        {
            return null;
        }

        var text = await result.Content.ReadAsStringAsync(cancellationToken);

        var gitHubReleases =
            (JsonSerializer.Deserialize<ApiGitHubRelease[]>(text)) ?? Array.Empty<ApiGitHubRelease>();

        var latestReleases = gitHubReleases.Where(r => !r.PreRelease);
        // 按解析出的版本号降序排列，取最高的一个作为最新版本。
        var latestVersion = latestReleases.OrderByDescending(r => new Version(r.TagName?.Trim('v') ?? ""));

        return latestVersion.FirstOrDefault();
    }

    /// <summary>
    /// 创建带 GitHub API 版本头与 User-Agent 的 HttpClient。
    /// </summary>
    private HttpClient CreateHttpClient()
    {
        var httpClient = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 2
        });
        httpClient.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        httpClient.DefaultRequestHeaders.Add("User-Agent", "JASM-Just_Another_Skin_Manager-Update-Checker");
        return httpClient;
    }

    /// <summary>
    /// GitHub Releases API 返回的发布对象。
    /// </summary>
    private class ApiGitHubRelease
    {
        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("target_commitish")]
        public string? TargetCommitish { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }

        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("prerelease")]
        public bool PreRelease { get; set; }

        [JsonPropertyName("published_at")]
        public DateTime PublishedAt { get; set; } = DateTime.MinValue;

        [JsonPropertyName("assets")]
        public ApiAssets[]? Assets { get; set; }
    }

    /// <summary>
    /// 供安装流程使用的精简发布信息。
    /// </summary>
    private class GitHubRelease
    {
        public Version Version { get; set; } = null!;
        public bool PreRelease { get; set; }
        public DateTime PublishedAt { get; set; } = DateTime.MinValue;

        public Uri BrowserUrl { get; set; } = null!;
        public Uri DownloadUrl { get; set; } = null!;
        public string FileName { get; set; } = null!;
    }

    // 将日志同时写入 Serilog 与 UI 绑定的进度集合（新条目插入到顶部）。
    private void Log(string logMessage, string? footer = null)
    {
        _logger.LogInformation("Install Step {StepIndex} | Msg: {Message} | footer: {Footer}", (ProgressLog.Count + 1),
            logMessage, footer);

        var logEntry = new LogEntry
        {
            Message = logMessage,
            Footer = footer,
            TimeStamp = DateTime.Now
        };
        ProgressLog.Insert(0, logEntry);
    }

    /// <summary>
    /// 启动更新后的 JASM 主程序，并在短暂延迟后退出更新器。
    /// </summary>
    [RelayCommand]
    private async Task StartJasm()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = _newJasmExePath,
            UseShellExecute = true
        });
        await Task.Delay(500);
        Application.Current.Exit();
    }


    /// <summary>
    /// 弹出确认对话框，警告旧文件将被永久删除，并允许用户先打开安装目录查看。
    /// </summary>
    /// <param name="warningFiles">属于用户数据、将被一并删除的文件/文件夹。</param>
    /// <returns>用户的选择结果；主按钮表示继续，次按钮或关闭表示取消。</returns>
    private async Task<ContentDialogResult> ShowDeleteWarning(ICollection<string> warningFiles)
    {
        var content = new ContentDialog
        {
            Title = "Warning",
            PrimaryButtonText = "Continue",
            DefaultButton = ContentDialogButton.Primary,
            SecondaryButtonText = "Cancel",
            XamlRoot = App._mainWindow.Content.XamlRoot
        };

        var stackPanel = new StackPanel();

        stackPanel.Children.Add(new TextBlock
        {
            Text =
                "All files/folders in the installed JASM folder will be deleted permanently!\n" +
                "This excludes the update folder itself. This action cannot be undone.\n" +
                $"JASM Directory: {_installedJasmFolder.FullName}",
            TextWrapping = TextWrapping.WrapWholeWords,
            IsTextSelectionEnabled = true,
            Margin = new Thickness(0, 0, 0, 10)
        });

        if (warningFiles.Count != 0)
            stackPanel.Children.Add(new TextBlock
            {
                Text = "These files/folders do not belong to JASM and will be deleted as well:\n" +
                       string.Join("\n", warningFiles),
                IsTextSelectionEnabled = true,
                TextWrapping = TextWrapping.WrapWholeWords,
                Margin = new Thickness(0, 0, 0, 10)
            });

        stackPanel.Children.Add(new Button()
        {
            Content = "Open installed JASM folder...",
            Margin = new Thickness(0, 8, 0, 8),
            Command = new AsyncRelayCommand(async () =>
            {
                await Launcher.LaunchFolderAsync(
                    await StorageFolder.GetFolderFromPathAsync(_installedJasmFolder.FullName));
            })
        });

        content.Content = stackPanel;

        return await content.ShowAsync();
    }
}

/// <summary>
/// GitHub 发布中的下载资产。
/// </summary>
internal class ApiAssets
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("browser_download_url")]
    public string? BrowserDownloadUrl { get; set; }
}

/// <summary>
/// 显示在进度日志列表中的一条记录。
/// </summary>
public class LogEntry
{
    public string Message { get; set; } = string.Empty;
    public string? Footer { get; set; }
    public DateTime TimeStamp { get; set; } = DateTime.Now;
}

/// <summary>
/// 更新流程的四个阶段状态，用于驱动界面上的进度指示。
/// </summary>
public partial class UpdateProgress : ObservableObject
{
    [ObservableProperty]
    public partial bool CheckingForLatestUpdate { get; set; } = false;

    [ObservableProperty]
    public partial bool DownloadingLatestUpdate { get; set; } = false;

    [ObservableProperty]
    public partial bool ExtractingLatestUpdate { get; set; } = false;

    [ObservableProperty]
    public partial bool InstallingLatestUpdate { get; set; } = false;

    /// <summary>
    /// 重置所有阶段状态。
    /// </summary>
    public void Reset()
    {
        CheckingForLatestUpdate = false;
        DownloadingLatestUpdate = false;
        ExtractingLatestUpdate = false;
        InstallingLatestUpdate = false;
    }

    /// <summary>
    /// 推进到下一个尚未完成的阶段（检查 → 下载 → 解压 → 安装）。
    /// </summary>
    public void NextStage()
    {
        if (!CheckingForLatestUpdate)
        {
            CheckingForLatestUpdate = true;
        }
        else if (!DownloadingLatestUpdate)
        {
            DownloadingLatestUpdate = true;
        }
        else if (!ExtractingLatestUpdate)
        {
            ExtractingLatestUpdate = true;
        }
        else if (!InstallingLatestUpdate)
        {
            InstallingLatestUpdate = true;
        }
    }
}