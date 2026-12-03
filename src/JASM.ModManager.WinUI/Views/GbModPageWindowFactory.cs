using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.Services.ModHandling;

namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 将 <see cref="GbModPageWindow"/> 与窗口管理器的注册组合起来，对外提供
/// 服务层可使用的 <see cref="IGbModPageWindow"/> 句柄。
/// 该类型位于 <c>Views</c> 命名空间，使 <c>Services</c> 无需引用 <c>Views</c>。
/// </summary>
public sealed class GbModPageWindowFactory(IWindowManagerService windowManagerService) : IGbModPageWindowFactory
{
    /// <summary>
    /// 创建 GameBanana 模组页面窗口，并向窗口管理器注册后返回其句柄。
    /// </summary>
    /// <param name="gameBananaUri">要展示的 GameBanana 页面地址。</param>
    /// <param name="moddableObject">与该页面关联的可修改对象。</param>
    /// <param name="windowKey">用于在窗口管理器中唯一标识该窗口的键。</param>
    /// <returns>可用于将窗口置前的 <see cref="IGbModPageWindow"/> 句柄。</returns>
    public IGbModPageWindow Create(Uri gameBananaUri, IModdableObject moddableObject, string windowKey)
    {
        var window = new GbModPageWindow(gameBananaUri, moddableObject);
        windowManagerService.CreateWindow(window, identifier: windowKey);
        return new Handle(window);
    }

    /// <summary>
    /// 对窗口的最小包装，避免把具体的 <see cref="GbModPageWindow"/> 类型暴露给服务层。
    /// </summary>
    private sealed class Handle(GbModPageWindow window) : IGbModPageWindow
    {
        /// <summary>
        /// 将该窗口带到前台。
        /// </summary>
        public void BringToFront() => window.BringToFront();
    }
}
