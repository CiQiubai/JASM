using FluentValidation;
namespace GIMI_ModManager.WinUI.Validators.PreConfigured;

/// <summary>
/// 预配置的校验器集合，用于校验 Mods 文件夹：必须是绝对路径且文件夹存在。
/// </summary>
public static class ModsFolderValidator
{
    /// <summary>用于校验 Mods 文件夹路径的校验器集合。</summary>
    public static IEnumerable<AbstractValidator<IPathValidatable>> Validators => new AbstractValidator<IPathValidatable>[]
    {
        new IsValidPathFormat(),
        new FolderExists("Folder not found")
    };
}