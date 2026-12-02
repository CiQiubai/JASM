using FluentValidation;
namespace GIMI_ModManager.WinUI.Validators;

/// <summary>
/// 校验目标路径不为空。
/// </summary>
public class NotEmpty : AbstractValidator<IPathValidatable>
{
    /// <summary>
    /// 创建校验器。
    /// </summary>
    /// <param name="warning">为 <see langword="true"/> 时以警告而非错误级别报告失败。</param>
    public NotEmpty(bool warning = false)
    {
        RuleFor(x => x.Path).NotEmpty().WithMessage("Folder path cannot be empty")
            .WithSeverity(warning ? Severity.Warning : Severity.Error);
    }
}