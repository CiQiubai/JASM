using GIMI_ModManager.Core.Contracts.Entities;

namespace GIMI_ModManager.WinUI.Services.ModHandling;

/// <summary>
/// GameBanana 模组详情窗口的抽象句柄，使 <see cref="ModDragAndDropService"/> 能在不引用
/// <c>Views</c> 的情况下创建窗口。
/// </summary>
public interface IGbModPageWindow
{
    /// <summary>将窗口置于最前并激活。</summary>
    void BringToFront();
}

/// <summary>GameBanana 模组详情窗口的工厂，用于在不引用视图层的情况下创建窗口。</summary>
public interface IGbModPageWindowFactory
{
    /// <summary>创建 GameBanana 模组详情窗口。</summary>
    /// <param name="gameBananaUri">要打开的 GameBanana 页面地址。</param>
    /// <param name="moddableObject">该窗口关联的可修改对象（角色或模组）。</param>
    /// <param name="windowKey">窗口的唯一键，用于复用已打开的窗口。</param>
    /// <returns>窗口句柄。</returns>
    IGbModPageWindow Create(Uri gameBananaUri, IModdableObject moddableObject, string windowKey);
}
