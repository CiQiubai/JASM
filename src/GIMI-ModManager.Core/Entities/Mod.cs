
using GIMI_ModManager.Core.Contracts.Entities;
using Microsoft.VisualBasic.FileIO;
using System.Security.Cryptography;
using System.Text;
using SearchOption = System.IO.SearchOption;

namespace GIMI_ModManager.Core.Entities;

/// <summary>
/// 基于文件夹的模组实现，本质上是 <see cref="DirectoryInfo"/> 的轻量封装。
/// </summary>
public class Mod : IMod
{
    private protected DirectoryInfo _modDirectory;
    private float? _folderSizeInBytes;

    /// <summary>
    /// 模组文件夹的完整路径。
    /// </summary>
    public string FullPath => _modDirectory.FullName;

    /// <summary>
    /// 模组文件夹名。
    /// </summary>
    public string Name => _modDirectory.Name;

    /// <summary>
    /// 模组文件夹的父目录路径。
    /// </summary>
    public string OnlyPath => _modDirectory.Parent!.FullName;

    /// <summary>
    /// 使用模组文件夹创建模组实例。
    /// </summary>
    public Mod(DirectoryInfo modDirectory)
    {
        _modDirectory = modDirectory;
    }

    /// <summary>
    /// 模组文件夹是否存在。
    /// </summary>
    public bool Exists()
    {
        return _modDirectory.Exists;
    }

    /// <summary>
    /// 模组文件夹是否不包含任何文件。
    /// </summary>
    public bool IsEmpty()
    {
        return !_modDirectory.EnumerateFiles().Any();
    }


    /// <summary>
    /// 将模组移动到指定目录，保持文件夹名不变；跨驱动器时先复制再删除。
    /// </summary>
    public void MoveTo(string absPath)
    {
        if (!Path.IsPathFullyQualified(absPath))
            throw new ArgumentException("Path must be absolute.", nameof(absPath));

        // DirectoryInfo.MoveTo 不支持跨卷移动，因此跨驱动器时改为递归复制后删除原目录。
        if (Path.GetPathRoot(absPath) != Path.GetPathRoot(FullPath))
        {
            var newModDirectory = new DirectoryInfo(Path.Combine(absPath, Name));
            RecursiveCopyTo(_modDirectory, newModDirectory);
            _modDirectory.Delete(true);
            _modDirectory = newModDirectory;

            return;
        }


        _modDirectory.MoveTo(Path.Combine(absPath, Name));
    }

    /// <summary>
    /// 将模组复制到指定目录并返回新实例，保持文件夹名不变。
    /// </summary>
    public virtual IMod CopyTo(string absPath)
    {
        if (!Path.IsPathFullyQualified(absPath))
            throw new ArgumentException("Path must be absolute.", nameof(absPath));

        var newModDirectory = new DirectoryInfo(Path.Combine(absPath, Name));
        RecursiveCopyTo(_modDirectory, newModDirectory);
        return new Mod(newModDirectory);
    }

    /// <summary>
    /// 重命名模组文件夹；名称未变化时直接返回。
    /// </summary>
    public void Rename(string newName)
    {
        _modDirectory.Refresh();
        if (newName.Equals(_modDirectory.Name, StringComparison.CurrentCultureIgnoreCase))
            return;
        _modDirectory.MoveTo(Path.Combine(OnlyPath, newName));
    }

    /// <summary>
    /// 删除模组文件夹，默认移入回收站。
    /// </summary>
    public void Delete(bool moveToRecycleBin = true)
    {
        if (moveToRecycleBin)
        {
            // 使用 VisualBasic 文件 API 以支持回收站操作。
            FileSystem.DeleteDirectory(FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            return;
        }

        _modDirectory.Delete(true);
    }

    // 递归复制目录内容，供 CopyTo 和跨驱动器 MoveTo 使用。
    private void RecursiveCopyTo(DirectoryInfo oldModDirectory, DirectoryInfo newModDirectory)
    {
        newModDirectory.Create();
        foreach (var file in oldModDirectory.EnumerateFiles())
            file.CopyTo(Path.Combine(newModDirectory.FullName, file.Name));

        foreach (var directory in oldModDirectory.EnumerateDirectories())
        {
            var newSubDirectory = new DirectoryInfo(Path.Combine(newModDirectory.FullName, directory.Name));
            RecursiveCopyTo(directory, newSubDirectory);
        }
    }

    /// <summary>
    /// 按完整路径比较两个模组是否相同（不区分大小写）。
    /// </summary>
    public bool Equals(IMod? x, IMod? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (ReferenceEquals(x, null))
            return false;
        if (ReferenceEquals(y, null))
            return false;
        return string.Equals(x.FullPath, y.FullPath, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>
    /// 比较两个模组是否相同：先比较路径，路径不同时再比较内容哈希。
    /// </summary>
    public bool DeepEquals(IMod? x, IMod? y)
    {
        if (Equals(x, y))
            return true;
        if (x is null || y is null)
            return false;

        var xHash = x.GetContentsHash();
        var yHash = y.GetContentsHash();
        return xHash == yHash;
    }

    /// <summary>
    /// 计算模组目录的内容哈希：将每个文件的路径与内容依次输入 MD5。
    /// 因此路径不同或内容不同都会得到不同哈希。
    /// </summary>
    public byte[] GetContentsHash()
    {
        _modDirectory.Refresh();
        var filePaths = Directory.GetFiles(_modDirectory.FullName, "*", SearchOption.AllDirectories).ToArray();
        using var md5 = MD5.Create();
        foreach (var filePath in filePaths)
        {
            // 将文件路径也纳入哈希，避免仅文件名不同、内容相同的目录被视为相等。
            var pathBytes = Encoding.UTF8.GetBytes(filePath);
            md5.TransformBlock(pathBytes, 0, pathBytes.Length, pathBytes, 0);

            // 将文件内容纳入哈希。
            var contentBytes = File.ReadAllBytes(filePath);

            md5.TransformBlock(contentBytes, 0, contentBytes.Length, contentBytes, 0);
        }

        md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);

        return md5.Hash ?? Array.Empty<byte>();
    }

    /// <summary>
    /// 获取模组大小（GB）。首次计算后会缓存，直到调用 <see cref="Refresh"/>。
    /// </summary>
    public float GetSizeInGB()
    {
        if (_folderSizeInBytes is not null)
            return _folderSizeInBytes.Value / 1024f / 1024f / 1024f;

        _modDirectory.Refresh();
        var allFiles = _modDirectory.GetFiles("*", SearchOption.AllDirectories);
        _folderSizeInBytes = allFiles.Sum(f => f.Length);
        return _folderSizeInBytes.Value / 1024f / 1024f / 1024f;
    }

    /// <summary>
    /// 清除缓存的大小信息，下次获取时重新计算。
    /// </summary>
    public void Refresh()
    {
        _folderSizeInBytes = null;
    }

    /// <summary>
    /// 按完整路径计算哈希（不区分大小写）。
    /// </summary>
    public int GetHashCode(IMod obj)
    {
        return StringComparer.CurrentCultureIgnoreCase.GetHashCode(obj.FullPath);
    }

    public override string ToString()
    {
        return $"FolderName: {Name} | FullPath: {FullPath}";
    }
}