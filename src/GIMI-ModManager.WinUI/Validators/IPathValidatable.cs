namespace GIMI_ModManager.WinUI.Validators;

/// <summary>
/// The only thing the path validators need from their target: a filesystem path to check.
/// Keeps <c>Validators</c> independent of <c>ViewModels</c> (rule R6 in docs/architecture.md §2).
/// </summary>
public interface IPathValidatable
{
    string? Path { get; }
}
