using FluentValidation;
namespace JASM.ModManager.WinUI.Validators;

/// <summary>
/// 校验目标路径指向的文件存在。
/// </summary>
public class FileExists : AbstractValidator<IPathValidatable>
{
    /// <summary>
    /// 创建校验器。
    /// </summary>
    /// <param name="message">校验失败时的提示消息。</param>
    /// <param name="warning">为 <see langword="true"/> 时以警告而非错误级别报告失败。</param>
    public FileExists(string message = "File does not exist", bool warning = false)
    {
        RuleFor(x => x.Path).Must(File.Exists)
            .WithMessage(message)
            .WithSeverity(warning ? Severity.Warning : Severity.Error);
    }
}