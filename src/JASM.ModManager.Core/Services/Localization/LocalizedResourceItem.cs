namespace JASM.ModManager.Core.Services.Localization;

/// <summary>
/// 语言资源文件中的一个条目。<see cref="Uid"/> 是去掉了属性后缀的键，
/// <see cref="DependencyPropertyName"/> 是该值要应用的 XAML 依赖属性
/// （例如键 <c>Title.Text</c> 对应 <c>TextProperty</c>）。当键没有属性后缀时该值为空。
/// </summary>
/// <param name="Uid">去掉属性后缀的键。</param>
/// <param name="DependencyPropertyName">目标 XAML 依赖属性名。</param>
/// <param name="Value">本地化后的文本值。</param>
public sealed record LocalizedResourceItem(string Uid, string DependencyPropertyName, string Value);
