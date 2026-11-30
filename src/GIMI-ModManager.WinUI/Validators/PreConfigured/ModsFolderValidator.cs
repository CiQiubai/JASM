using FluentValidation;
namespace GIMI_ModManager.WinUI.Validators.PreConfigured;

public static class ModsFolderValidator
{
    public static IEnumerable<AbstractValidator<IPathValidatable>> Validators => new AbstractValidator<IPathValidatable>[]
    {
        new IsValidPathFormat(),
        new FolderExists("Folder not found")
    };
}