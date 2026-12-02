using GIMI_ModManager.Core.Services.GameBanana.ApiModels;
using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.Services.GameBanana.Models;

/// <summary>
/// 模组文件的领域模型（由 API 模型转换而来，或用于序列化）。
/// </summary>
public class ModFileInfo
{
    /// <summary>
    /// 从 API 模型创建文件信息。
    /// </summary>
    /// <param name="apiModFileInfo">GameBanana API 返回的文件信息。</param>
    /// <param name="modId">所属模组 Id。</param>
    public ModFileInfo(ApiModFileInfo apiModFileInfo, string modId)
    {
        ModId = modId;
        FileId = apiModFileInfo.FileId.ToString();
        FileName = apiModFileInfo.FileName;
        Description = apiModFileInfo.Description;
        DateAdded = DateTimeOffset.FromUnixTimeSeconds(apiModFileInfo.DateAdded).DateTime;
        Md5Checksum = apiModFileInfo.Md5Checksum;
        ModId = modId;
    }

    /// <summary>
    /// 直接使用各字段创建文件信息。
    /// </summary>
    /// <param name="modId">所属模组 Id。</param>
    /// <param name="fileId">文件 Id。</param>
    /// <param name="fileName">文件名。</param>
    /// <param name="description">文件描述。</param>
    /// <param name="md5Checksum">MD5 校验值。</param>
    /// <param name="dateAdded">添加时间。</param>
    public ModFileInfo(string modId, string fileId, string fileName, string description, string md5Checksum,
        DateTime dateAdded)
    {
        ModId = modId;
        FileId = fileId;
        FileName = fileName;
        Description = description;
        Md5Checksum = md5Checksum;
        DateAdded = dateAdded;
    }

    /// <summary>
    /// 仅供 JSON 反序列化使用的无参构造函数。
    /// </summary>
    [JsonConstructor]
    [Obsolete("This constructor is for serialization purposes only.")]
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
    public ModFileInfo()
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
    {
    }

    /// <summary>所属模组 Id。</summary>
    public string ModId { get; init; }

    /// <summary>文件 Id。</summary>
    public string FileId { get; init; }

    /// <summary>文件名。</summary>
    public string FileName { get; init; }

    /// <summary>文件描述。</summary>
    public string Description { get; init; }

    /// <summary>添加时间。</summary>
    public DateTime DateAdded { get; init; }

    /// <summary>距添加时间至今的时长（不参与序列化）。</summary>
    [JsonIgnore]
    public TimeSpan Age => DateTime.Now - DateAdded;

    /// <summary>MD5 校验值。</summary>
    public string Md5Checksum { get; init; }
}