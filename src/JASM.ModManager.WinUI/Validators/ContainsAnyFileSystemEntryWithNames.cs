using FluentValidation;

namespace JASM.ModManager.WinUI.Validators;

/// <summary>
/// 校验目标路径是一个存在的文件夹，且其中至少有一个文件系统条目（文件或子文件夹）的名称以给定名称之一结尾。
/// </summary>
public class ContainsAnyFileSystemEntryWithNames : AbstractValidator<IPathValidatable>
{
    /// <summary>
    /// 创建校验器。
    /// </summary>
    /// <param name="filenames">允许的文件/文件夹名称集合。</param>
    /// <param name="customMessage">自定义失败消息，未提供时使用默认文案。</param>
    /// <param name="warning">为 <see langword="true"/> 时以警告而非错误级别报告失败。</param>
    public ContainsAnyFileSystemEntryWithNames(IEnumerable<string> filenames, string? customMessage = null, bool warning = false)
    {
        var fileNamesArray = filenames.ToArray();
        // 预先把名称转成小写，使后续匹配不区分大小写
        var filenamesLowerArray = fileNamesArray.Select(name => name.ToLower()).ToArray();

        customMessage ??=
            $"Folder does not contain any entry with the specified names: {string.Join(" Or ", fileNamesArray)}";

        RuleFor(x => x.Path)
            .Must(path =>
                path is not null &&
                Directory.Exists(path) &&
                // 用 EndsWith 匹配条目路径末尾，即比较文件/文件夹名称本身；
                // 用 Enumerate 版本可配合 Any 短路，避免像 GetFileSystemEntries 那样一次性枚举全部条目
                Directory.EnumerateFileSystemEntries(path)
                    .Any(entry => filenamesLowerArray.Any(name => entry.ToLower().EndsWith(name)))
            )
            .WithMessage(customMessage)
            .WithSeverity(warning ? Severity.Warning : Severity.Error);
    }
}