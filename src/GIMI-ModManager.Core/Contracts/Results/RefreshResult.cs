using GIMI_ModManager.Core.Contracts.Entities;

namespace GIMI_ModManager.Core.Contracts.Results;

/// <summary>
/// <see cref="Services.ISkinManagerService.RefreshModsAsync"/> 的执行结果。
/// </summary>
public readonly struct RefreshResult
{
    /// <summary>
    /// 创建刷新结果。
    /// </summary>
    /// <param name="modsUntracked">已不再被跟踪的模组文件夹名。</param>
    /// <param name="modsTracked">本次新开始跟踪的模组。</param>
    /// <param name="modsDuplicate">因重名而被重命名的模组。</param>
    /// <param name="errors">刷新过程中遇到的错误信息。</param>
    public RefreshResult(IReadOnlyCollection<string> modsUntracked, IReadOnlyCollection<ISkinMod> modsTracked,
        IReadOnlyCollection<DuplicateMods> modsDuplicate, IReadOnlyCollection<string> errors)
    {
        ModsUntracked = modsUntracked;
        ModsTracked = modsTracked;
        ModsDuplicate = modsDuplicate;
        Errors = errors;
    }

    /// <summary>
    /// 已不再被跟踪的模组文件夹名。
    /// </summary>
    public IReadOnlyCollection<string> ModsUntracked { get; }

    /// <summary>
    /// 本次新开始跟踪的模组。
    /// </summary>
    public IReadOnlyCollection<ISkinMod> ModsTracked { get; }

    /// <summary>
    /// 刷新过程中遇到的错误信息。
    /// </summary>
    public IReadOnlyCollection<string> Errors { get; }

    /// <summary>
    /// 因重名而被重命名的模组。
    /// </summary>
    public IReadOnlyCollection<DuplicateMods> ModsDuplicate { get; }

    /// <summary>
    /// 重名模组的重命名记录。
    /// </summary>
    public readonly struct DuplicateMods
    {
        /// <summary>
        /// 创建重名记录。
        /// </summary>
        /// <param name="existingFolderName">已存在的文件夹名。</param>
        /// <param name="renamedFolderName">重命名后的新文件夹名。</param>
        public DuplicateMods(string existingFolderName, string renamedFolderName)
        {
            ExistingFolderName = existingFolderName;
            RenamedFolderName = renamedFolderName;
        }

        /// <summary>
        /// 已存在的文件夹名。
        /// </summary>
        public string ExistingFolderName { get; }

        /// <summary>
        /// 重命名后的新文件夹名。
        /// </summary>
        public string RenamedFolderName { get; }
    }
}
