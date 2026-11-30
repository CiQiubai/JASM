using FluentValidation;

namespace GIMI_ModManager.WinUI.Validators.PreConfigured;

public static class GimiFolderRootValidators
{
    public static ICollection<AbstractValidator<IPathValidatable>> Validators(IEnumerable<string> validMiExeFilenames)
    {
        return new AbstractValidator<IPathValidatable>[]
        {
            new IsValidPathFormat(),
            new FolderExists(),
            new ContainsAnyFileSystemEntryWithNames(validMiExeFilenames, warning: true)
        };
    }
}