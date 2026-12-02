using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;

namespace GIMI_ModManager.Core.Services;

/// <summary>
/// 用于判断某个模组属于哪个可修改对象（角色、武器等）。
/// 它通过“爬取”模组文件夹并将文件名与可修改对象的 ModFilesName 进行比对；
/// 更可靠的做法是读取模组文件哈希来判断，但当前实现基于文件名匹配。
/// </summary>
public class ModCrawlerService
{
    private readonly ILogger<ModCrawlerService> _logger;

    private readonly IGameService _gameService;

    /// <summary>
    /// 创建爬取服务。
    /// </summary>
    /// <param name="gameService">提供可修改对象与角色信息的游戏服务。</param>
    /// <param name="logger">日志记录器。</param>
    public ModCrawlerService(IGameService gameService, ILogger<ModCrawlerService> logger)
    {
        _gameService = gameService;
        _logger = logger;
    }


    /// <summary>
    /// 递归遍历文件夹中的所有文件，返回文件名匹配到的可修改对象集合（可能重复）。
    /// </summary>
    /// <param name="absPath">要扫描的文件夹绝对路径。</param>
    /// <param name="searchOnlyModdableObjects">可选的限定搜索范围，未提供时使用全部可修改对象。</param>
    /// <exception cref="DirectoryNotFoundException">文件夹不存在。</exception>
    public IEnumerable<IModdableObject> GetMatchingModdableObjects(
        string absPath, ICollection<IModdableObject>? searchOnlyModdableObjects = null)
    {
        var folder = new DirectoryInfo(absPath);
        if (!folder.Exists)
            throw new DirectoryNotFoundException($"Could not find folder {folder.FullName}");

        var moddableObjects = searchOnlyModdableObjects ?? _gameService.GetAllModdableObjects();

        foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            var moddableObject = moddableObjects.FirstOrDefault(mo => IsOfModType(file, mo));
            if (moddableObject is null)
                continue;

            _logger.LogTrace("Detected moddableObject {moddableObject} for file {file}", moddableObject.InternalName,
                file.FullName);

            yield return moddableObject;
        }
    }

    /// <summary>
    /// 递归遍历文件夹，返回文件名匹配到的角色皮肤子模组集合（可能重复）。
    /// </summary>
    /// <param name="absPath">要扫描的文件夹绝对路径。</param>
    /// <exception cref="DirectoryNotFoundException">文件夹不存在。</exception>
    public IEnumerable<ICharacterSkin> GetSubSkinsRecursive(string absPath)
    {
        var folder = new DirectoryInfo(absPath);
        if (!folder.Exists)
            throw new DirectoryNotFoundException($"Could not find folder {folder.FullName}");


        var subSkins = _gameService.GetCharacters().SelectMany(character => character.Skins)
            .OrderBy(skin => skin.IsDefault).ToArray();

        foreach (var file in RecursiveGetFiles(folder))
        {
            var subSkin = subSkins.FirstOrDefault(skin => IsOfSkinType(file, skin));
            if (subSkin is null)
                continue;

            _logger.LogTrace("Detected subSkin {subSkin} for folder {folder}", subSkin.InternalName, folder.FullName);

            yield return subSkin;
        }
    }

    /// <summary>
    /// 递归查找第一个匹配到的角色皮肤子模组。
    /// </summary>
    /// <param name="absPath">要扫描的文件夹绝对路径。</param>
    /// <param name="internalName">可选的限定角色内部名，提供时只在该角色的皮肤中查找。</param>
    /// <param name="cancellationToken">用于取消扫描的令牌。</param>
    /// <returns>匹配到的第一个皮肤；未找到时返回 <c>null</c>。</returns>
    /// <exception cref="DirectoryNotFoundException">文件夹不存在。</exception>
    public ICharacterSkin? GetFirstSubSkinRecursive(string absPath, string? internalName = null,
        CancellationToken cancellationToken = default)
    {
        var folder = new DirectoryInfo(absPath);
        if (!folder.Exists)
            throw new DirectoryNotFoundException($"Could not find folder {folder.FullName}");


        var characters = _gameService.GetCharacters();


        var subSkins = internalName.IsNullOrEmpty()
            ? characters.SelectMany(character => character.Skins)
            : characters.First(ch => ch.InternalNameEquals(internalName)).Skins;
        cancellationToken.ThrowIfCancellationRequested();

        // 将默认皮肤排在前面，使其在文件名同时匹配多个皮肤时优先被选中
        subSkins = subSkins.OrderBy(skin => skin.IsDefault).ToArray();


        foreach (var file in RecursiveGetFiles(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var subSkin = subSkins.FirstOrDefault(skin => IsOfSkinType(file, skin));
            if (subSkin is null)
                continue;

            _logger.LogTrace("Detected subSkin {subSkin} for folder {folder}", subSkin.InternalName, folder.FullName);

            return subSkin;
        }

        return null;
    }


    // 判断文件是否属于指定皮肤。
    private bool IsOfSkinType(FileInfo file, ICharacterSkin skin)
        => StartsWithModFilesName(file, skin.ModFilesName);

    // 判断文件是否属于指定可修改对象。
    private bool IsOfModType(FileInfo file, IModdableObject moddableObject)
        => StartsWithModFilesName(file, moddableObject.ModFilesName);

    /// <summary>
    /// 被识别为模组文件的扩展名集合。
    /// </summary>
    public static string[] ModExtensions { get; } = [".buf", ".dds", ".ib"];

    /// <summary>
    /// 判断文件的扩展名是否属于模组扩展名，且文件名（去除首尾空白）是否以 <paramref name="modFilesName"/> 开头。
    /// </summary>
    private bool StartsWithModFilesName(FileInfo file, string modFilesName)
    {
        if (modFilesName.IsNullOrEmpty())
            return false;

        var fileExtensionMatch = ModExtensions.Any(extension =>
            file.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase));


        var isMatch = fileExtensionMatch &&
                      file.Name.Trim().StartsWith(modFilesName, StringComparison.OrdinalIgnoreCase);

        if (isMatch)
            _logger.LogTrace("Mod Match: {FileName} ~= {ModFilesName}", file.Name, modFilesName);

        return isMatch;
    }


    // 手动递归枚举目录下的全部文件（先文件后子目录），以支持流式产出。
    private static IEnumerable<FileInfo> RecursiveGetFiles(DirectoryInfo directoryInfo)
    {
        var files = directoryInfo.GetFiles();

        foreach (var fileInfo in files)
            yield return fileInfo;

        foreach (var directory in directoryInfo.GetDirectories())
            foreach (var directoryFiles in RecursiveGetFiles(directory))
                yield return directoryFiles;
    }


    /// <summary>
    /// 查找第一个 JASM 模组配置文件。
    /// </summary>
    /// <param name="directoryInfo">搜索起始目录。</param>
    /// <param name="recursive">是否递归搜索子目录，默认是。</param>
    /// <returns>找到的配置文件；未找到时返回 <c>null</c>。</returns>
    public FileInfo? GetFirstJasmConfigFileAsync(DirectoryInfo directoryInfo, bool recursive = true)
    {
        var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

        return directoryInfo.GetFiles(Constants.ModConfigFileName, searchOption).FirstOrDefault();
    }

    /// <summary>
    /// 在目录中查找已合并的脚本 ini 文件。
    /// </summary>
    /// <param name="directoryInfo">搜索起始目录（含子目录）。</param>
    /// <returns>匹配的 ini 文件；未找到时返回 <c>null</c>。</returns>
    public FileInfo? GetMergedIniFile(DirectoryInfo directoryInfo)
    {
        foreach (var file in directoryInfo.EnumerateFiles("*.ini", SearchOption.AllDirectories))
        {
            if (Constants.ScriptIniNames.Any(iniNames =>
                    iniNames.Equals(file.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                return file;
        }

        return null;
    }

    /// <summary>
    /// 在目录中查找 ShaderFixes 文件夹。
    /// </summary>
    /// <param name="directoryInfo">搜索起始目录（含子目录）。</param>
    /// <returns>匹配的文件夹；未找到时返回 <c>null</c>。</returns>
    public DirectoryInfo? GetShaderFixesFolder(DirectoryInfo directoryInfo)
    {
        foreach (var dir in directoryInfo.EnumerateDirectories("*", SearchOption.AllDirectories))
        {
            if (dir.Name.Trim().Equals(Constants.ShaderFixesFolderName, StringComparison.OrdinalIgnoreCase))
                return dir;
        }

        return null;
    }
}