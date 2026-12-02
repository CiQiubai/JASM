namespace GIMI_ModManager.Core.Contracts.Entities;

/// <summary>
/// 所有可模组化对象的基接口。每个实例在模组目录中拥有独立的文件夹。
/// </summary>
public interface IModdableObject : INameable, IEquatable<IModdableObject>, IImageSupport
{
    /// <summary>
    /// 用于自动检测模组的文件/文件夹名称，属于静态数据，不应修改。
    /// 为空表示不进行自动模组检测。
    /// </summary>
    public string ModFilesName { get; internal set; }

    /// <summary>
    /// 为 <c>true</c> 时允许多个模组同时启用。
    /// </summary>
    public bool IsMultiMod { get; internal set; }

    /// <summary>
    /// 该对象所属的模组分类。
    /// </summary>
    public ICategory ModCategory { get; }

    /// <summary>
    /// 为 <c>true</c> 表示该对象由用户自定义创建，而非来自游戏数据。
    /// </summary>
    public bool IsCustomModObject { get; }
}
