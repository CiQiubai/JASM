using FluentValidation;
namespace JASM.ModManager.WinUI.Validators;

/// <summary>
/// 校验目标路径是一个存在的文件夹，且其中包含名称以给定名称结尾的文件系统条目（文件或子文件夹）。
/// </summary>
public class ContainsFileSystemEntryWithName : AbstractValidator<IPathValidatable>
{
    /// <summary>
    /// 创建校验器。
    /// </summary>
    /// <param name="filename">要查找的文件/文件夹名称。</param>
    /// <param name="customMessage">自定义失败消息，未提供时使用默认文案。</param>
    /// <param name="warning">为 <see langword="true"/> 时以警告而非错误级别报告失败。</param>
    public ContainsFileSystemEntryWithName(string filename, string? customMessage = null, bool warning = false)
    {
        // 转为小写以实现不区分大小写的名称匹配
        filename = filename.ToLower();
        customMessage ??= $"Folder does not contain {filename}";
        RuleFor(x => x.Path)
            .Must(path =>
                path is not null &&
                Directory.Exists(path) &&
                // 比较条目路径末尾，即文件/文件夹名称本身；
                // 用 Enumerate 版本可配合 Any 短路，避免一次性枚举全部条目
                Directory.EnumerateFileSystemEntries(path).Any(entry => entry.ToLower().EndsWith(filename))
            )
            .WithMessage(customMessage)
            .WithSeverity(warning ? Severity.Warning : Severity.Error);
    }
}