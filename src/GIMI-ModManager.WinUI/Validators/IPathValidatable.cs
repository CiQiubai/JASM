namespace GIMI_ModManager.WinUI.Validators;

/// <summary>
/// 路径校验器对其目标唯一的需求：一个待检查的文件系统路径。
/// 该接口使 <c>Validators</c> 不依赖 <c>ViewModels</c>（见 docs/architecture.md §2 的规则 R6）。
/// </summary>
public interface IPathValidatable
{
    /// <summary>待校验的文件系统路径。</summary>
    string? Path { get; }
}
