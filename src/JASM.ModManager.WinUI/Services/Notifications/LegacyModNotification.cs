using JASM.ModManager.Core.Services.GameBanana.Models;
using JASM.ModManager.WinUI.Services.ModHandling;
using System.Text.Json.Serialization;

namespace JASM.ModManager.WinUI.Services.Notifications;

/// <summary>
/// 旧版本通知根对象（仅用于兼容读取已保存到本地设置中的旧数据）。
/// </summary>
[Obsolete("Replaced by ModNotificationsRoot, this file was saved to local settings")]
public class ModNotificationsRootLegacy
{
    /// <summary>数据版本。</summary>
    public string? Version { get; set; } = null;
    /// <summary>旧格式的模组通知集合。</summary>
    public LegacyModNotification[] ModNotifications { get; set; } = [];


    /// <summary>转换为新格式的通知根对象。</summary>
    /// <returns>新格式的 <see cref="ModNotificationsRoot"/>，版本号固定为 1.0。</returns>
    public ModNotificationsRoot ConvertToModNotificationsRoot()
    {
        var convertedNotifications = ModNotifications.Select(x => new ModNotification
        {
            Time = x.Time,
            Id = x.Id,
            ModId = x.ModId,
            CharacterInternalName = x.CharacterInternalName,
            ModCustomName = x.ModCustomName,
            ModFolderName = x.ModFolderName,
            ShowOnOverview = x.ShowOnOverview,
            AttentionType = x.AttentionType,
            Message = x.Message,
            IsPersistent = x.IsPersistent,
            ModsRetrievedResult = x.ModsRetrievedResult?.ConvertToModsRetrievedResult()
        }).ToArray();


        return new ModNotificationsRoot("1.0") { ModNotifications = convertedNotifications };
    }
}

/// <summary>
/// 旧版本的模组通知（仅用于兼容读取已保存到本地设置中的旧数据）。
/// </summary>
[Obsolete("Replaced by ModNotification, this file was saved to local settings")]
public sealed class LegacyModNotification
{
    /// <summary>通知创建时间。</summary>
    public DateTime Time { get; init; } = DateTime.Now;
    /// <summary>通知 Id。</summary>
    public Guid Id { get; init; } = Guid.NewGuid();
    /// <summary>模组 Id。</summary>
    public Guid ModId { get; init; }
    /// <summary>角色内部名称。</summary>
    public string CharacterInternalName { get; init; } = string.Empty;
    /// <summary>模组自定义名称。</summary>
    public string ModCustomName { get; init; } = string.Empty;
    /// <summary>模组文件夹名称。</summary>
    public string ModFolderName { get; init; } = string.Empty;
    /// <summary>是否在总览页面显示。</summary>
    public bool ShowOnOverview { get; init; }
    /// <summary>关注类型。</summary>
    public AttentionType AttentionType { get; init; }
    /// <summary>通知文本。</summary>
    public string Message { get; init; } = string.Empty;
    /// <summary>是否常驻（不参与序列化）。</summary>
    [JsonIgnore]
    public bool IsPersistent { get; set; }


    /// <summary>旧版的模组检索结果。</summary>
    public ModsRetrievedResultLegacy? ModsRetrievedResult { get; init; }


    /// <summary>旧版本的模组检索结果。</summary>
    public record ModsRetrievedResultLegacy
    {
        private string _modId = "-1";

        /// <summary>模组 Id；未设置时从页面地址的最后一段推断。</summary>
        public string ModId
        {
            get
            {
                if (_modId == "-1" && SitePageUrl != null)
                    return SitePageUrl.Segments.Last();

                return _modId;
            }
            set => _modId = value;
        }

        /// <summary>本次检查时间。</summary>
        public DateTime CheckTime { get; init; }
        /// <summary>上次检查时间。</summary>
        public DateTime LastCheck { get; init; }
        /// <summary>模组页面地址。</summary>
        public Uri SitePageUrl { get; init; } = null!;
        /// <summary>是否有新模组。</summary>
        public bool AnyNewMods { get; init; }
        /// <summary>检查结果列表。</summary>
        public ICollection<UpdateCheckResultLegacy> Mods { get; init; } = Array.Empty<UpdateCheckResultLegacy>();


        /// <summary>转换为新格式的模组检索结果。</summary>
        /// <returns>新格式的 <see cref="ModsRetrievedResult"/>。</returns>
        public ModsRetrievedResult ConvertToModsRetrievedResult()
        {
            var mods = Mods.Select(x =>
                    new ModFileInfo(modId: ModId, fileId: string.Empty, fileName: x.FileName,
                        description: x.Description,
                        md5Checksum: x.Md5Checksum, dateAdded: x.DateAdded))
                .ToList();

            return new ModsRetrievedResult
            {
                ModId = ModId,
                CheckTime = CheckTime,
                LastCheck = LastCheck,
                SitePageUrl = SitePageUrl,
                ModFiles = mods
            };
        }
    }

    /// <summary>旧版本的更新检查结果。</summary>
    public record UpdateCheckResultLegacy
    {
        /// <summary>创建旧版更新检查结果。</summary>
        /// <param name="isNewer">是否比已安装版本更新。</param>
        /// <param name="fileName">文件名。</param>
        /// <param name="description">描述。</param>
        /// <param name="dateAdded">文件添加时间。</param>
        /// <param name="md5Checksum">MD5 校验值。</param>
        public UpdateCheckResultLegacy(bool isNewer, string fileName, string description, DateTime dateAdded,
            string md5Checksum)
        {
            IsNewer = isNewer;
            FileName = fileName;
            Description = description;
            DateAdded = dateAdded;
            Md5Checksum = md5Checksum;
        }

        /// <summary>是否比已安装版本更新。</summary>
        public bool IsNewer { get; set; }
        /// <summary>文件名。</summary>
        public string FileName { get; }
        /// <summary>描述。</summary>
        public string Description { get; }
        /// <summary>文件添加时间。</summary>
        public DateTime DateAdded { get; }
        /// <summary>距文件添加时间已过去的时长。</summary>
        public TimeSpan Age => DateTime.Now - DateAdded;
        /// <summary>MD5 校验值。</summary>
        public string Md5Checksum { get; }
    }
}