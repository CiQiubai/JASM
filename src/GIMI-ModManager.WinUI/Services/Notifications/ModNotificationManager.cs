using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.GamesService.Models;
using GIMI_ModManager.WinUI.Contracts.Services;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.WinUI.Services.Notifications;

/// <summary>
/// 模组通知管理器：维护常驻（持久化到 ModNotifications.json）与仅内存两类模组通知。
/// </summary>
public partial class ModNotificationManager(
    ILocalSettingsService localSettingsService,
    ISkinManagerService skinManagerService)
{
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<ModNotificationManager> Logger { get; set; }

    private readonly List<ModNotification> _inMemoryModNotifications = new();
    private readonly List<ModNotification> _modNotifications = new();

    private bool _isInitialized;
    private FileInfo _modNotificationsFile = null!;

    private const string ModNotificationsFileName = "ModNotifications.json";

    /// <summary>模组通知被添加或移除时触发。</summary>
    public event EventHandler<ModNotificationEvent>? OnModNotification;

    private readonly JsonSerializerOptions _jsonSerializerOptions = new()
    {
        AllowTrailingCommas = true,
        WriteIndented = true
    };


    /// <summary>首次使用时加载通知文件；文件不存在或格式非法时创建/重建文件。</summary>
    private async Task InitializeAsync()
    {
        if (_isInitialized)
            return;

        var appDataFolder = new DirectoryInfo(localSettingsService.ApplicationDataFolder);
        if (!appDataFolder.Exists)
            appDataFolder.Create();


        _modNotificationsFile = new FileInfo(Path.Combine(appDataFolder.FullName, ModNotificationsFileName));

        // 文件不存在时创建一个空的通知根对象
        if (!_modNotificationsFile.Exists)
        {
            var fileStream = _modNotificationsFile.Create();

            await JsonSerializer.SerializeAsync(fileStream, new ModNotificationsRoot("1.0"), _jsonSerializerOptions)
                .ConfigureAwait(false);
            await fileStream.DisposeAsync().ConfigureAwait(false);
            return;
        }

        var fileContent = await File.ReadAllTextAsync(_modNotificationsFile.FullName);
        var modNotificationRoot = ParseModNotificationsRoot(fileContent);

        if (modNotificationRoot is null)
        {
            // 备份损坏的文件，避免用户数据直接丢失
            Logger.LogWarning("Mod notifications file is in an invalid format. Creating a new one");
            _modNotificationsFile.CopyTo(_modNotificationsFile.FullName + ".invalid", true);
            modNotificationRoot = new ModNotificationsRoot("1.0");
            var fileStream = _modNotificationsFile.Create();
            await JsonSerializer.SerializeAsync(fileStream, modNotificationRoot, _jsonSerializerOptions)
                .ConfigureAwait(false);
            await fileStream.DisposeAsync().ConfigureAwait(false);
        }


        _modNotifications.AddRange(modNotificationRoot.ModNotifications);
        _modNotifications.ForEach(x => x.IsPersistent = true);

        _isInitialized = true;
    }

    /// <summary>解析通知文件：先按新格式解析，失败后尝试旧格式并转换。</summary>
    /// <returns>解析结果；两种格式都失败时返回 <see langword="null"/>。</returns>
    private ModNotificationsRoot? ParseModNotificationsRoot(string jsonContent)
    {
        try
        {
            var root = JsonSerializer.Deserialize<ModNotificationsRoot>(jsonContent, _jsonSerializerOptions);
            if (root?.Version is not null)
                return root;
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error while reading mod notifications file. Checking Legacy format");
        }


        // 新格式解析失败，尝试旧格式（已标记为 Obsolete，仅用于兼容）
#pragma warning disable CS0618 // Type or member is obsolete
        ModNotificationsRootLegacy? modNotificationsRootLegacy = null;
        try
        {
            modNotificationsRootLegacy =
                JsonSerializer.Deserialize<ModNotificationsRootLegacy>(jsonContent, _jsonSerializerOptions);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Error while reading mod notifications file in legacy format");
            // 已忽略
            // 文件不是旧格式也无所谓
        }
#pragma warning restore CS0618 // Type or member is obsolete


        // 旧格式没有 Version 字段，据此区分旧数据
        if (modNotificationsRootLegacy is not null && modNotificationsRootLegacy.Version is null)
        {
            try
            {
                return modNotificationsRootLegacy.ConvertToModNotificationsRoot();
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Error while converting legacy mod notifications to new format");
            }
        }


        return null;
    }

    /// <summary>将常驻通知写入通知文件（先截断再写入）。</summary>
    private async Task SaveModNotificationsAsync()
    {
        await InitializeAsync();

        var modNotificationsRoot = new ModNotificationsRoot("1.0")
        {
            ModNotifications = _modNotifications.ToArray()
        };

        await using var fileStream =
            new FileStream(_modNotificationsFile.FullName, FileMode.Truncate, FileAccess.Write);
        await JsonSerializer.SerializeAsync(fileStream, modNotificationsRoot, _jsonSerializerOptions);
        _modNotifications.ForEach(x => x.IsPersistent = true);
    }

    /// <summary>添加一条模组通知。</summary>
    /// <param name="modNotification">通知数据。</param>
    /// <param name="persistent">是否常驻（写入通知文件）；否则仅保存在内存中。</param>
    public async Task AddModNotification(ModNotification modNotification, bool persistent = false)
    {
        await InitializeAsync();

        // 非常驻通知不落盘，只在当前会话内有效
        if (!persistent)
        {
            modNotification.IsPersistent = false;
            _inMemoryModNotifications.Add(modNotification);
            OnModNotification?.Invoke(this, new ModNotificationEvent(modNotification, Operation.Added));
            return;
        }

        // 常驻通知的 Id 必须唯一，否则写入文件后无法区分
        if (_modNotifications.Any(x => x.Id == modNotification.Id))
            throw new InvalidOperationException("ModNotification with the same Id already exists");

        modNotification.IsPersistent = true;
        _modNotifications.Add(modNotification);

        await SaveModNotificationsAsync();


        OnModNotification?.Invoke(this, new ModNotificationEvent(modNotification, Operation.Added));
    }

    /// <summary>
    /// 清除指定角色（或全部角色）指定类型的模组通知。
    /// </summary>
    /// <param name="character">限定角色内部名称；为空表示所有角色。</param>
    /// <param name="clearType">要清除的通知类型。</param>
    public async Task ClearModNotificationsAsync(InternalName? character = null,
        NotificationType clearType = NotificationType.All)
    {
        await InitializeAsync();

        var notifications = (await GetNotificationsAsync(clearType)).Where(x =>
                character is null || character.Equals(x.CharacterInternalName))
            .ToArray();

        if (notifications.Length == 0)
            return;

        foreach (var notification in notifications)
            _removeNotification(notification);

        // 只有涉及常驻通知时才需要重写文件
        if (notifications.Any(x => x.IsPersistent))
            await SaveModNotificationsAsync();


        foreach (var notification in notifications)
            OnModNotification?.Invoke(this, new ModNotificationEvent(notification, Operation.Removed));
    }

    /// <summary>通知存储类型。</summary>
    public enum NotificationType
    {
        /// <summary>仅常驻（已写入文件）的通知。</summary>
        Persistent,
        /// <summary>仅内存中的临时通知。</summary>
        InMemory,
        /// <summary>两者都包括。</summary>
        All
    }

    /// <summary>从两个列表中移除指定通知（先尝试常驻列表，再尝试内存列表）。</summary>
    private void _removeNotification(ModNotification modNotification)
    {
        if (!_modNotifications.Remove(modNotification))
            _inMemoryModNotifications.Remove(modNotification);
    }

    /// <summary>按 Id 移除通知。</summary>
    /// <param name="notificationId">通知 Id。</param>
    /// <returns>是否找到并移除。</returns>
    public async Task<bool> RemoveModNotificationAsync(Guid notificationId)
    {
        await InitializeAsync();

        var notification = await GetNotificationById(notificationId);

        if (notification is null)
            return false;

        _removeNotification(notification);

        if (notification.IsPersistent)
            await SaveModNotificationsAsync();


        OnModNotification?.Invoke(this, new ModNotificationEvent(notification, Operation.Removed));
        return true;
    }


    /// <summary>按 Id 查找通知，并设置其常驻标记。</summary>
    /// <param name="id">通知 Id。</param>
    /// <returns>找到的通知；不存在时返回 <see langword="null"/>。</returns>
    public async Task<ModNotification?> GetNotificationById(Guid id)
    {
        await InitializeAsync();

        var notification = _inMemoryModNotifications.FirstOrDefault(x => x.Id == id);
        if (notification is not null)
        {
            notification.IsPersistent = false;
            return notification;
        }

        notification = _modNotifications.FirstOrDefault(x => x.Id == id);

        if (notification is not null)
            notification.IsPersistent = true;

        return notification;
    }


    /// <summary>获取指定模组的通知。</summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="type">通知存储类型。</param>
    public async Task<IReadOnlyList<ModNotification>> GetNotificationsForModAsync(Guid modId,
        NotificationType type = NotificationType.All)
    {
        await InitializeAsync();

        return (await GetNotificationsAsync(type)).Where(x => modId.Equals(x.ModId)).ToArray();
    }

    /// <summary>获取指定角色（按内部名称）的通知。</summary>
    /// <param name="internalName">角色内部名称。</param>
    /// <param name="type">通知存储类型。</param>
    public async Task<ICollection<ModNotification>> GetNotificationsForInternalNameAsync(InternalName internalName,
        NotificationType type = NotificationType.All)
    {
        await InitializeAsync();

        return (await GetNotificationsAsync(type)).Where(x => internalName.Equals(x.CharacterInternalName)).ToArray();
    }

    /// <summary>获取指定类型的全部通知。</summary>
    /// <param name="type">通知存储类型。</param>
    public async Task<IReadOnlyList<ModNotification>> GetNotificationsAsync(
        NotificationType type = NotificationType.All)
    {
        await InitializeAsync();
        return type switch
        {
            NotificationType.Persistent => _modNotifications.AsReadOnly(),
            NotificationType.InMemory => _inMemoryModNotifications.AsReadOnly(),
            NotificationType.All => _modNotifications.Concat(_inMemoryModNotifications).ToArray().AsReadOnly(),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
    }

    /// <summary>
    /// 清理不再存在于模组管理器中的模组所对应的常驻通知。
    /// </summary>
    public async Task CleanupAsync()
    {
        Logger.LogDebug("Cleaning up mod notifications");
        var persistentNotifications =
            new List<ModNotification>(await GetNotificationsAsync(NotificationType.Persistent));
        var allMods = skinManagerService.CharacterModLists.SelectMany(x => x.Mods);

        // 仍存在的模组从待删除列表中移除，剩下的即为已失效的通知
        foreach (var characterSkinEntry in allMods)
        {
            var notifications = persistentNotifications.FirstOrDefault(not => not.ModId == characterSkinEntry.Id);
            if (notifications is null)
                continue;
            persistentNotifications.Remove(notifications);
        }

        if (persistentNotifications.Any())
            Logger.LogInformation("Removing {Count} mod notifications that are not in the mod manager anymore",
                persistentNotifications.Count);

        foreach (var notification in persistentNotifications)
            await RemoveModNotificationAsync(notification.Id);
    }

    /// <summary>模组通知变更事件参数。</summary>
    public class ModNotificationEvent : EventArgs
    {
        /// <summary>发生变更的通知。</summary>
        public ModNotification ModNotification { get; }
        /// <summary>该通知是否常驻。</summary>
        public bool IsPersistent => ModNotification.IsPersistent;
        /// <summary>变更类型。</summary>
        public Operation Operation { get; }


        /// <summary>创建事件参数。</summary>
        /// <param name="modNotification">发生变更的通知。</param>
        /// <param name="operation">变更类型。</param>
        public ModNotificationEvent(ModNotification modNotification, Operation operation)
        {
            ModNotification = modNotification;
            Operation = operation;
        }
    }

    /// <summary>通知变更类型。</summary>
    public enum Operation
    {
        /// <summary>已添加。</summary>
        Added,
        /// <summary>已移除。</summary>
        Removed
    }
}

/// <summary>通知文件的根对象（含版本号与通知数组）。</summary>
public class ModNotificationsRoot
{
    /// <summary>创建指定版本的通知根对象。</summary>
    /// <param name="version">数据版本号。</param>
    public ModNotificationsRoot(string version)
    {
        Version = version;
    }

    /// <summary>
    /// 仅供反序列化使用。
    /// </summary>
    [JsonConstructor]
    [Obsolete("This constructor is for serialization purposes only.")]
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
    public ModNotificationsRoot()
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
    {
    }

    /// <summary>数据版本号。</summary>
    public string Version { get; set; }
    /// <summary>通知数组。</summary>
    public ModNotification[] ModNotifications { get; set; } = [];
}