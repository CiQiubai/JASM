// 在目标框架为 netstandard2.0 时使用 record / init 访问器所需的 polyfill。
namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// 使编译器能够在 netstandard2.0 下支持 init-only 属性与 record 的 polyfill 类型。
    /// </summary>
    internal static class IsExternalInit
    {
    }
}
