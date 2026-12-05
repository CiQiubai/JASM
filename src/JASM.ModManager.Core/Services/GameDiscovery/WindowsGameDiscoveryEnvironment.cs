using System.Runtime.Versioning;
using JASM.ModManager.Core.Contracts.Services;

namespace JASM.ModManager.Core.Services.GameDiscovery;

/// <summary>
/// 基于真实 Windows 环境的目录来源。非 Windows 或读取失败时返回空集合。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsGameDiscoveryEnvironment : IGameDiscoveryEnvironment
{
    private const string XxmiLauncherFolderName = "XXMI Launcher";

    /// <inheritdoc />
    public IReadOnlyList<string> ProgramFilesDirectories
    {
        get
        {
            var directories = new List<string>();

            Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            Add(Environment.GetEnvironmentVariable("ProgramW6432"));

            return directories;

            void Add(string? path)
            {
                if (string.IsNullOrWhiteSpace(path))
                    return;

                if (directories.Contains(path, StringComparer.OrdinalIgnoreCase))
                    return;

                directories.Add(path);
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> DriveRoots
    {
        get
        {
            var roots = new List<string>();

            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                            roots.Add(drive.RootDirectory.FullName);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // 单个磁盘读取失败不影响其它磁盘。
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return [];
            }

            return roots;
        }
    }

    /// <inheritdoc />
    public string LocalAppDataDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <inheritdoc />
    public string RoamingAppDataDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <inheritdoc />
    public string ProgramDataDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    /// <summary>
    /// <c>XXMI Launcher</c> 的候选根目录（程序目录、ProgramData 与 LocalAppData）。
    /// </summary>
    public IEnumerable<string> XxmiLauncherDirectories()
    {
        foreach (var root in ProgramFilesDirectories)
            yield return Path.Combine(root, XxmiLauncherFolderName);

        if (!string.IsNullOrWhiteSpace(ProgramDataDirectory))
            yield return Path.Combine(ProgramDataDirectory, XxmiLauncherFolderName);

        if (!string.IsNullOrWhiteSpace(LocalAppDataDirectory))
            yield return Path.Combine(LocalAppDataDirectory, XxmiLauncherFolderName);
    }
}