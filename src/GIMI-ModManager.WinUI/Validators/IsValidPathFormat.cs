using FluentValidation;
namespace GIMI_ModManager.WinUI.Validators;

/// <summary>
/// 校验目标路径是完整限定的绝对路径（而非相对路径）。
/// </summary>
public class IsValidPathFormat : AbstractValidator<IPathValidatable>
{
    /// <summary>
    /// 创建校验器。
    /// </summary>
    /// <param name="warning">为 <see langword="true"/> 时以警告而非错误级别报告失败。</param>
    public IsValidPathFormat(bool warning = false)
    {
        RuleFor(x => x.Path)
            .Must(path => path is not null && Path.IsPathFullyQualified(path))
            .WithMessage("Path is not valid")
            .WithSeverity(warning ? Severity.Warning : Severity.Error);
    }
}