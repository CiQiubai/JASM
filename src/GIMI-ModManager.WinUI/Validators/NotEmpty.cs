using FluentValidation;
namespace GIMI_ModManager.WinUI.Validators;

public class NotEmpty : AbstractValidator<IPathValidatable>
{
    public NotEmpty(bool warning = false)
    {
        RuleFor(x => x.Path).NotEmpty().WithMessage("Folder path cannot be empty")
            .WithSeverity(warning ? Severity.Warning : Severity.Error);
    }
}