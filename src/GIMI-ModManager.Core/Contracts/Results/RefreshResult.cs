using GIMI_ModManager.Core.Contracts.Entities;

namespace GIMI_ModManager.Core.Contracts.Results;

/// <summary>
/// Outcome of <see cref="Services.ISkinManagerService.RefreshModsAsync"/>.
/// </summary>
public readonly struct RefreshResult
{
    public RefreshResult(IReadOnlyCollection<string> modsUntracked, IReadOnlyCollection<ISkinMod> modsTracked,
        IReadOnlyCollection<DuplicateMods> modsDuplicate, IReadOnlyCollection<string> errors)
    {
        ModsUntracked = modsUntracked;
        ModsTracked = modsTracked;
        ModsDuplicate = modsDuplicate;
        Errors = errors;
    }

    public IReadOnlyCollection<string> ModsUntracked { get; }
    public IReadOnlyCollection<ISkinMod> ModsTracked { get; }

    public IReadOnlyCollection<string> Errors { get; }

    public IReadOnlyCollection<DuplicateMods> ModsDuplicate { get; }

    public readonly struct DuplicateMods
    {
        public DuplicateMods(string existingFolderName, string renamedFolderName)
        {
            ExistingFolderName = existingFolderName;
            RenamedFolderName = renamedFolderName;
        }

        public string ExistingFolderName { get; }
        public string RenamedFolderName { get; }
    }
}
