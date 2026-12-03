using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.WinUI.Models;

namespace JASM.ModManager.WinUI.Services.ModHandling;

/// <summary>
/// 模态模组安装窗口的抽象句柄，使 <see cref="ModInstallerService"/> 与 <see cref="InstallMonitor"/>
/// 能在不引用 <c>Views</c> 的情况下驱动窗口。
/// </summary>
public interface IModInstallerWindow
{
    /// <summary>托管的页面请求关闭窗口时触发，此时窗口尚未真正关闭。</summary>
    event EventHandler<CloseRequestedArgs>? CloseRequested;

    /// <summary>窗口因任何原因关闭后触发。</summary>
    event EventHandler? Closed;

    /// <summary>关闭窗口。</summary>
    void Close();
}

/// <summary>模组安装窗口的工厂，用于在不引用视图层的情况下创建窗口。</summary>
public interface IModInstallerWindowFactory
{
    /// <summary>异步创建模组安装窗口。</summary>
    /// <param name="modList">目标角色的模组列表。</param>
    /// <param name="modFolder">待安装模组所在的文件夹。</param>
    /// <param name="inGameSkin">关联的游戏内皮肤，可为空。</param>
    /// <param name="options">安装选项，可为空。</param>
    /// <returns>模组安装窗口句柄。</returns>
    Task<IModInstallerWindow> CreateAsync(ICharacterModList modList, DirectoryInfo modFolder,
        ICharacterSkin? inGameSkin, InstallOptions? options);
}
