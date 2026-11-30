using FluentValidation;
namespace GIMI_ModManager.WinUI.Validators;

public class FileExists : AbstractValidator<IPathValidatable>
{
    public FileExists(string message = "File does not exist", bool warning = false)
    {
        RuleFor(x => x.Path).Must(File.Exists)
            .WithMessage(message)
            .WithSeverity(warning ? Severity.Warning : Severity.Error);
    }
}