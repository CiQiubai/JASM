using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Helpers;
using Microsoft.Extensions.Logging;

namespace JASM.ModManager.Core.Entities.Mods.SkinMod;

/// <summary>
/// 皮肤模组的默认实现，在文件夹模组基础上加载设置文件与合并 ini，支持按键切换。
/// </summary>
public class SkinMod : Mod, ISkinMod
{
    private string _modIniPath = string.Empty;
    private readonly string _configFileName = Constants.ModConfigFileName;
    private string _configFilePath = string.Empty;

    /// <summary>
    /// 模组唯一标识，从设置文件读取。
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// 该模组的设置管理器。
    /// </summary>
    public SkinModSettingsManager Settings { get; private set; } = null!;

    /// <summary>
    /// 按键切换管理器；模组没有合并 ini 时为 <c>null</c>。
    /// </summary>
    public SkinModKeySwapManager? KeySwaps { get; private set; }


    /// <summary>
    /// 获取展示名称：优先使用设置中的自定义名称，否则使用去掉禁用前缀的文件夹名。
    /// </summary>
    public string GetDisplayName()
    {
        var displayName = Settings.TryGetSettings(out var settings) && !settings.CustomName.IsNullOrEmpty()
            ? settings.CustomName
            : GetNameWithoutDisabledPrefix();

        return displayName;
    }

    /// <summary>
    /// 清空已缓存的设置与按键切换配置。
    /// </summary>
    public void ClearCache()
    {
        Settings.ClearSettings();
        KeySwaps?.ClearKeySwaps();
    }


    private SkinMod(DirectoryInfo modDirectory) : base(modDirectory)
    {
        Init();
    }


    /// <summary>
    /// 从绝对路径创建并初始化皮肤模组。
    /// </summary>
    /// <param name="fullPath">模组文件夹的绝对路径。</param>
    /// <param name="forceGenerateNewId">为 <c>true</c> 时生成新的模组 ID 并写回设置文件。</param>
    /// <param name="loggerFactory">日志工厂，可选。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public static Task<ISkinMod> CreateModAsync(string fullPath, bool forceGenerateNewId = false,
        ILoggerFactory? loggerFactory = null, CancellationToken cancellationToken = default)
    {
        if (!Path.IsPathFullyQualified(fullPath))
            throw new ArgumentException("Path must be absolute.", nameof(fullPath));

        var modDirectory = new DirectoryInfo(fullPath);

        return CreateModAsync(modDirectory, forceGenerateNewId, loggerFactory, cancellationToken);
    }

    /// <summary>
    /// 从目录创建并初始化皮肤模组，包括加载设置文件与合并 ini。
    /// </summary>
    /// <param name="modFolder">模组文件夹，必须已存在。</param>
    /// <param name="forceGenerateNewId">为 <c>true</c> 时生成新的模组 ID 并写回设置文件。</param>
    /// <param name="loggerFactory">日志工厂，可选。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public static async Task<ISkinMod> CreateModAsync(DirectoryInfo modFolder, bool forceGenerateNewId = false,
        ILoggerFactory? loggerFactory = null, CancellationToken cancellationToken = default)
    {
        if (!modFolder.Exists)
            throw new DirectoryNotFoundException($"Directory not found at path: {modFolder.FullName}");


        var skinMod = new SkinMod(modFolder);
        skinMod.Settings = new SkinModSettingsManager(skinMod,
            loggerFactory?.CreateLogger<SkinModSettingsManager>());

        skinMod.Id = await skinMod.Settings.InitializeAsync(cancellationToken).ConfigureAwait(false);

        await skinMod.GetModIniPathAsync(cancellationToken).ConfigureAwait(false);

        if (!forceGenerateNewId)
            return skinMod;

        // TODO: 重做缓存的设置，目前的做法有些混乱。
        // 以前 settings 是延迟加载的，现在不是了。这带来了不必要的复杂度和额外的代码检查。
        var settings = await skinMod.Settings.ReadSettingsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        settings.Id = Guid.NewGuid();
        skinMod.Id = settings.Id;
        await skinMod.Settings.SaveSettingsAsync(settings, cancellationToken: cancellationToken).ConfigureAwait(false);


        return skinMod;
    }

    // 校验模组路径确实是文件夹，并初始化内部路径缓存。
    private void Init()
    {
        var modFolderAttributes = File.GetAttributes(_modDirectory.FullName);
        if (!modFolderAttributes.HasFlag(FileAttributes.Directory))
            throw new ArgumentException("Mod must be a folder.", nameof(_modDirectory.FullName));
        RefreshPaths();
    }

    // 刷新目录信息并重新计算配置文件与 ini 的完整路径。
    private void RefreshPaths()
    {
        _modDirectory.Refresh();
        _configFilePath = Path.Combine(FullPath, _configFileName);
        _modIniPath = Path.Combine(FullPath, _modIniPath);
    }

    /// <summary>
    /// 判断模组文件夹中是否只包含 JASM 自身生成的文件（以 <c>.JASM_</c> 开头）。
    /// </summary>
    public bool ContainsOnlyJasmFiles()
    {
        return _modDirectory.EnumerateFiles()
            .All(file => file.Name.StartsWith(".JASM_", StringComparison.CurrentCultureIgnoreCase));
    }

    // 在模组根目录中查找已知名称的 ini 文件（如 Script.ini、merged.ini、mod.ini）。
    private static string? HasMergedInIFile(DirectoryInfo modDirectory)
    {
        var mergedIniPath = modDirectory.EnumerateFiles("*.ini", SearchOption.TopDirectoryOnly)
            .FirstOrDefault(iniFiles =>
                Constants.ScriptIniNames.Any(iniNames =>
                    iniNames.Equals(iniFiles.Name, StringComparison.OrdinalIgnoreCase)))
            ?.FullName;

        return mergedIniPath;
    }

    /// <summary>
    /// 复制模组到指定目录，并重新初始化副本（重新读取其设置）。
    /// </summary>
    public override ISkinMod CopyTo(string absPath)
    {
        var newModFolder = base.CopyTo(absPath);
        return CreateModAsync(newModFolder.FullPath).GetAwaiter().GetResult();
    }

    /// <summary>
    /// 获取模组合并 ini 的路径，必要时自动检测并保存到设置中。
    /// 返回 <c>null</c> 表示模组没有可用的 ini，或用户已关闭按键切换。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<string?> GetModIniPathAsync(CancellationToken cancellationToken = default)
    {
        var settings = await Settings.ReadSettingsAsync(useCache: true, cancellationToken).ConfigureAwait(false);

        var modIniPath = settings.MergedIniPath?.LocalPath;

        // 空字符串表示用户已对该模组禁用按键切换，
        // 或者表示 JASM 不应改动 merged.ini 文件。
        if (modIniPath == string.Empty)
        {
            KeySwaps = null;
            return null;
        }

        if (modIniPath is null)
        {
            // 设置中尚未记录 ini 路径时，尝试自动检测并持久化。
            var iniPath = HasMergedInIFile(_modDirectory);

            if (iniPath is null)
            {
                KeySwaps = null;
                return null;
            }


            settings.MergedIniPath = new Uri(iniPath);
            await Settings.SaveSettingsAsync(settings, cancellationToken: cancellationToken).ConfigureAwait(false);
            modIniPath = iniPath;
        }

        // 记录的 ini 已被删除：清除设置并停止按键切换。
        if (!File.Exists(modIniPath))
        {
            settings.MergedIniPath = null;
            await Settings.SaveSettingsAsync(settings, cancellationToken: cancellationToken).ConfigureAwait(false);
            KeySwaps = null;
            return null;
        }

        KeySwaps ??= new SkinModKeySwapManager(this);


        return modIniPath;
    }

    /// <summary>
    /// 获取去掉禁用前缀后的文件夹名。
    /// </summary>
    public string GetNameWithoutDisabledPrefix() =>
        ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(_modDirectory.Name);

    public static bool operator ==(SkinMod? left, SkinMod? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (ReferenceEquals(left, null))
            return false;
        if (ReferenceEquals(right, null))
            return false;
        return left.Id.Equals(right.Id);
    }

    public static bool operator !=(SkinMod? left, SkinMod? right)
    {
        return !(left == right);
    }

    /// <summary>
    /// 按模组 ID 比较两个皮肤模组是否相同。
    /// </summary>
    public bool Equals(ISkinMod? x, ISkinMod? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (ReferenceEquals(x, null))
            return false;
        if (ReferenceEquals(y, null))
            return false;
        return x.Id.Equals(y.Id);
    }

    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj))
            return false;
        if (ReferenceEquals(this, obj))
            return true;
        if (obj.GetType() != GetType())
            return false;
        return Equals(this, (SkinMod)obj);
    }

    public bool Equals(ISkinMod? other)
    {
        return Equals(this, other);
    }

    public override int GetHashCode()
    {
        // ReSharper disable once NonReadonlyMemberInGetHashCode
        return Id.GetHashCode();
    }

    public int GetHashCode(ISkinMod obj)
    {
        return obj.Id.GetHashCode();
    }

    public override string ToString()
    {
        return GetDisplayName();
    }
}