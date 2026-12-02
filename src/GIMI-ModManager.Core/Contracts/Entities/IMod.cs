namespace GIMI_ModManager.Core.Contracts.Entities;

/// <summary>
/// 模组的抽象。最初的设计意图是让模组既可以是文件夹，也可以是压缩包等其他形式。
/// </summary>
public interface IMod : IEqualityComparer<IMod>
{
    /// <summary>
    /// 包含文件夹/文件名在内的完整路径。
    /// </summary>
    public string FullPath { get; }

    /// <summary>
    /// 文件夹/文件名。
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 不包含文件夹/文件名的父目录路径。
    /// </summary>
    public string OnlyPath { get; }

    /// <summary>
    /// 将模组移动到指定文件夹，不改变文件夹名。
    /// 如果目标位于不同驱动器，则先复制再删除原目录。
    /// </summary>
    /// <param name="absPath">
    /// 目标文件夹的绝对路径。与 Linux 的 "mv" 不同，这里不能在此参数中指定新名称。
    /// </param>
    public void MoveTo(string absPath);

    /// <summary>
    /// 将模组复制到指定文件夹，不改变文件夹名，并返回新的 <see cref="IMod"/> 实例。
    /// </summary>
    /// <param name="absPath">目标文件夹的绝对路径。</param>
    /// <returns>复制得到的新模组实例。</returns>
    public IMod CopyTo(string absPath);

    /// <summary>
    /// 重命名模组文件夹，不改变其所在路径。
    /// </summary>
    /// <param name="newName">新的文件夹名。</param>
    public void Rename(string newName);

    /// <summary>
    /// 删除模组。
    /// </summary>
    /// <param name="moveToRecycleBin">为 <c>true</c> 时移入回收站，否则直接删除。</param>
    public void Delete(bool moveToRecycleBin = true);

    /// <summary>
    /// 判断模组对应的文件夹/文件是否存在。
    /// </summary>
    public bool Exists();

    /// <summary>
    /// 判断模组文件夹是否为空（不包含任何文件）。
    /// </summary>
    public bool IsEmpty();

    /// <summary>
    /// 通过比较模组内容判断两个模组是否相同。
    /// </summary>
    public bool DeepEquals(IMod? x, IMod? y);

    /// <summary>
    /// 计算模组内容的哈希值（同时包含文件路径与文件内容）。
    /// </summary>
    public byte[] GetContentsHash();

    /// <summary>
    /// 获取模组大小，单位为 GB。
    /// </summary>
    public float GetSizeInGB();

    /// <summary>
    /// 刷新缓存的目录信息（如已计算的大小）。
    /// </summary>
    public void Refresh();
}