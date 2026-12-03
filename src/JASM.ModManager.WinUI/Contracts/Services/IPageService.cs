namespace JASM.ModManager.WinUI.Contracts.Services;

/// <summary>
/// 页面服务：根据页面键（通常是 ViewModel 的完整类型名）查找对应的页面类型。
/// </summary>
public interface IPageService
{
    /// <summary>获取页面键对应的页面类型。</summary>
    /// <param name="key">页面键。</param>
    /// <returns>对应的页面类型。</returns>
    Type GetPageType(string key);
}