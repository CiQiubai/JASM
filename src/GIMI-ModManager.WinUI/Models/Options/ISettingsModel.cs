namespace GIMI_ModManager.WinUI.Models.Options;

/// <summary>
/// 带自身设置存储键的持久化设置模型的标记接口。
/// 特意不命名为 <c>IOptions</c>：该名称会与宿主使用的
/// <c>Microsoft.Extensions.Options.IOptions&lt;T&gt;</c> 冲突。
/// </summary>
public interface ISettingsModel
{
    /// <summary>
    /// 该设置在设置存储中使用的键。
    /// </summary>
    public string Key { get; }
}
