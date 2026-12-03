using FluentValidation;

namespace JASM.ModManager.WinUI.Validators.PreConfigured;

/// <summary>
/// 预配置的校验器集合，用于校验 GIMI 根目录：必须是绝对路径、文件夹存在，且包含名称匹配的有效可执行文件（如 mi.exe）。
/// </summary>
public static class GimiFolderRootValidators
{
    /// <summary>
    /// 创建用于校验 GIMI 根目录的校验器集合。
    /// </summary>
    /// <param name="validMiExeFilenames">可接受的可执行文件名称（如 mi.exe）集合。</param>
    /// <returns>校验器集合；可执行文件缺失仅作为警告，因为该检查较为宽松。</returns>
    public static ICollection<AbstractValidator<IPathValidatable>> Validators(IEnumerable<string> validMiExeFilenames)
    {
        return new AbstractValidator<IPathValidatable>[]
        {
            new IsValidPathFormat(),
            new FolderExists(),
            // 仅在缺少可执行文件时给出警告，避免阻断用户配置
            new ContainsAnyFileSystemEntryWithNames(validMiExeFilenames, warning: true)
        };
    }
}