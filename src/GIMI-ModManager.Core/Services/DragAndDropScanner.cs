using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.Helpers;

namespace GIMI_ModManager.Core.Services;

// Extract process if archive file:
// 1. Copy archive to work folder in windows temp folder
// 2. Extract archive to windows temp folder
// 3. Move extracted files to work folder
// 4. Delete copied archive

public sealed class DragAndDropScanner
{
    private readonly string _tmpFolder;

    // Extracts files to this folder
    private string _workFolder;

    public DragAndDropScanner(IAppPathProvider? pathProvider = null)
    {
        _tmpFolder = (pathProvider ?? AppPathProvider.Default).TempDirectory;
        _workFolder = Path.Combine(_tmpFolder, Guid.NewGuid().ToString("N"));
    }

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
        else if (Directory.Exists(path)) // ModDragAndDropService handles loose folders, but this added just in case 
        {
            var modFolder = new Mod(new DirectoryInfo(path));
            modFolder.CopyTo(_workFolder);
        }
        else
            throw new Exception("No valid mod folder or archive found");


        return new DragAndDropScanResult()
        {
            ExtractedFolder = new Mod(new DirectoryInfo(_workFolder).Parent!)
        };
    }

    private void PrepareWorkFolder()
    {
        Directory.CreateDirectory(_tmpFolder);
        Directory.CreateDirectory(_workFolder);
    }
}

public class DragAndDropScanResult
{
    public IMod ExtractedFolder { get; init; } = null!;
    public string[] IgnoredMods { get; init; } = Array.Empty<string>();
}