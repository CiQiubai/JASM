using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.Helpers;

namespace JASM.ModManager.Core.Services;

// 归档文件的处理流程：
// 1. 将归档文件复制到系统临时目录下的工作目录
// 2. 将归档解压到临时目录
// 3. 将解压出的文件移动到工作目录
// 4. 删除复制的归档文件

/// <summary>
/// 拖放扫描器：将拖入的归档或文件夹整理到临时工作目录中，供后续导入流程使用。
/// </summary>
public sealed class DragAndDropScanner
{
    private readonly string _tmpFolder;

    // 文件最终被提取到该工作目录
    private string _workFolder;

    /// <summary>
    /// 创建扫描器实例。
    /// </summary>
    /// <param name="pathProvider">可选的路径提供者，未提供时使用 <see cref="AppPathProvider.Default"/>。</param>
    public DragAndDropScanner(IAppPathProvider? pathProvider = null)
    {
        _tmpFolder = (pathProvider ?? AppPathProvider.Default).TempDirectory;
        // 每次扫描使用独立的 GUID 工作目录，避免多次拖放之间相互覆盖。
        _workFolder = Path.Combine(_tmpFolder, Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// 扫描指定路径：若为归档则解压，若为文件夹则复制，最终返回整理后的模组文件夹。
    /// </summary>
    /// <param name="path">被拖放的归档文件或文件夹路径。</param>
    /// <returns>包含整理结果与已忽略模组列表的扫描结果。</returns>
    /// <exception cref="Exception">路径既不是有效归档也不是有效文件夹。</exception>
    public DragAndDropScanResult ScanAndGetContents(string path)
    {
        PrepareWorkFolder();

        _workFolder = Path.Combine(_workFolder, Path.GetFileName(path));

        if (ArchiveExtractor.IsArchive(path))
        {
            var copiedArchive = new FileInfo(path);
            copiedArchive = copiedArchive.CopyTo(Path.Combine(_tmpFolder, Path.GetFileName(path)), true);

            ArchiveExtractor.ExtractToDirectory(copiedArchive.FullName, _workFolder);
        }
        else if (Directory.Exists(path)) // 松散文件夹通常由 ModDragAndDropService 处理，这里作为兜底再支持一次
        {
            var modFolder = new Mod(new DirectoryInfo(path));
            modFolder.CopyTo(_workFolder);
        }
        else
            throw new Exception("No valid mod folder or archive found");


        // _workFolder 指向临时目录/文件名，其父目录即本次扫描的工作目录。
        return new DragAndDropScanResult()
        {
            ExtractedFolder = new Mod(new DirectoryInfo(_workFolder).Parent!)
        };
    }

    /// <summary>
    /// 确保临时目录与本次工作目录均已创建。
    /// </summary>
    private void PrepareWorkFolder()
    {
        Directory.CreateDirectory(_tmpFolder);
        Directory.CreateDirectory(_workFolder);
    }
}

/// <summary>
/// 拖放扫描的结果。
/// </summary>
public class DragAndDropScanResult
{
    /// <summary>整理后得到的模组文件夹。</summary>
    public IMod ExtractedFolder { get; init; } = null!;

    /// <summary>扫描过程中被忽略的模组名称列表。</summary>
    public string[] IgnoredMods { get; init; } = Array.Empty<string>();
}