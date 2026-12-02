using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Models.Settings;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.ModHandling;
using Microsoft.UI.Xaml.Media;

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 将 <see cref="ModInstallerPage"/> 与 <see cref="WindowEx"/> 组合成服务层可使用的
/// <see cref="IModInstallerWindow"/> 句柄。
/// 该类型位于 <c>Views</c> 命名空间，使 <c>Services</c> 无需引用 <c>Views</c>。
/// </summary>
public sealed class ModInstallerWindowFactory(
    IWindowManagerService windowManagerService,
    ILocalSettingsService localSettingsService)
    : IModInstallerWindowFactory
{
    private static ILanguageLocalizer Localizer => InjectServiceLocator.Get<ILanguageLocalizer>();

    /// <summary>
    /// 创建模组安装窗口并向窗口管理器注册。
    /// </summary>
    /// <param name="modList">模组要安装到的角色模组列表。</param>
    /// <param name="modFolder">待安装的模组文件夹。</param>
    /// <param name="inGameSkin">可选，关联的游戏内皮肤。</param>
    /// <param name="options">可选，安装选项。</param>
    /// <returns>可用于关闭窗口的 <see cref="IModInstallerWindow"/> 句柄。</returns>
    public async Task<IModInstallerWindow> CreateAsync(ICharacterModList modList, DirectoryInfo modFolder,
        ICharacterSkin? inGameSkin, InstallOptions? options)
    {
        // 文件夹名为 GUID 时（下载缓存目录），取其中第一个子目录名作为模组标题
        var modTitle = Guid.TryParse(modFolder.Name, out _)
            ? modFolder.EnumerateDirectories().FirstOrDefault()?.Name
            : modFolder.Name;

        modTitle ??= modFolder.Name;

        var modInstallerSettings =
            await localSettingsService.ReadOrCreateSettingAsync<ModInstallerSettings>(ModInstallerSettings.Key);

        var modInstallPage = new ModInstallerPage(modList, modFolder, inGameSkin, options);
        var modInstallWindow = new WindowEx
        {
            SystemBackdrop = new MicaBackdrop(),
            Title = Localizer.GetFormattedStringOrDefault("/Dialogs/ModInstallerWindowTitle",
                "Mod Installer Helper: {0}", modTitle),
            Content = modInstallPage,
            Width = 1200,
            Height = 750,
            MinHeight = 415,
            MinWidth = 1024,
            IsAlwaysOnTop = modInstallerSettings.ModInstallerWindowOnTop
        };
        windowManagerService.CreateWindow(modInstallWindow, modList);

        return new ModInstallerWindowHandle(modInstallPage, modInstallWindow);
    }

    /// <summary>
    /// 安装窗口句柄，将页面请求关闭与窗口实际关闭关联起来。
    /// </summary>
    private sealed class ModInstallerWindowHandle : IModInstallerWindow
    {
        private readonly WindowEx _window;

        /// <summary>
        /// 页面请求关闭时触发。
        /// </summary>
        public event EventHandler<CloseRequestedArgs>? CloseRequested;

        /// <summary>
        /// 窗口关闭后触发。
        /// </summary>
        public event EventHandler? Closed;

        /// <summary>
        /// 订阅页面的关闭请求，并转发窗口的关闭事件。
        /// </summary>
        /// <param name="page">安装页面。</param>
        /// <param name="window">承载该页面的窗口。</param>
        public ModInstallerWindowHandle(ModInstallerPage page, WindowEx window)
        {
            _window = window;

            page.CloseRequested += (_, e) =>
            {
                CloseRequested?.Invoke(this, e);
                Close();
            };

            _window.Closed += (_, _) => Closed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 关闭安装窗口。
        /// </summary>
        public void Close() => _window.Close();
    }
}
