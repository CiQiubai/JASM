using System.Runtime.Versioning;
using System.Security;
using JASM.ModManager.Core.Contracts.Services;
using Microsoft.Win32;

namespace JASM.ModManager.Core.Services.GameDiscovery;

/// <summary>
/// 只读注册表访问实现。任何读取失败都视为"不存在"，不向上抛出。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryReader : IRegistryReader
{
    /// <inheritdoc />
    public string? GetValue(RegistryRoot root, string keyPath, string? valueName,
        RegistryViewKind view = RegistryViewKind.Default)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(keyPath))
            return null;

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(ToHive(root), ToView(view));
            using var key = baseKey.OpenSubKey(keyPath);
            return key?.GetValue(valueName) as string;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> EnumerateSubKeyNames(RegistryRoot root, string keyPath,
        RegistryViewKind view = RegistryViewKind.Default)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(keyPath))
            return [];

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(ToHive(root), ToView(view));
            using var key = baseKey.OpenSubKey(keyPath);
            return key?.GetSubKeyNames() ?? [];
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return [];
        }
    }

    private static bool IsExpected(Exception ex) =>
        ex is SecurityException or UnauthorizedAccessException or IOException
            or ObjectDisposedException or ArgumentException or PlatformNotSupportedException;

    private static RegistryHive ToHive(RegistryRoot root) => root switch
    {
        RegistryRoot.LocalMachine => RegistryHive.LocalMachine,
        _ => RegistryHive.CurrentUser
    };

    private static RegistryView ToView(RegistryViewKind view) => view switch
    {
        RegistryViewKind.Registry32 => RegistryView.Registry32,
        RegistryViewKind.Registry64 => RegistryView.Registry64,
        _ => RegistryView.Default
    };
}