namespace JASM.ModManager.Core.Contracts.Services;

/// <summary>
/// 自动探测所需的系统目录抽象，使探测来源可以在不依赖真实机器布局的情况下测试。
/// </summary>
public interface IGameDiscoveryEnvironment
{
    /// <summary>
    /// 程序安装目录候选（<c>Program Files</c>、<c>Program Files (x86)</c> 等）。
    /// </summary>
    IReadOnlyList<string> ProgramFilesDirectories { get; }

    /// <summary>
    /// 本机固定磁盘根目录（如 <c>C:\</c>）。
    /// </summary>
    IReadOnlyList<string> DriveRoots { get; }

    /// <summary>
    /// 当前用户的本地应用数据目录（<c>%LOCALAPPDATA%</c>）。
    /// </summary>
    string LocalAppDataDirectory { get; }

    /// <summary>
    /// 当前用户的漫游应用数据目录（<c>%APPDATA%</c>），HoYoPlay / Kuro 启动器在此保存安装信息。
    /// </summary>
    string RoamingAppDataDirectory { get; }

    /// <summary>
    /// 所有用户共享的程序数据目录（<c>%ProgramData%</c>）。
    /// </summary>
    string ProgramDataDirectory { get; }
}