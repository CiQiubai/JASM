using System.Text.Json.Serialization;

namespace GIMI_ModManager.Core.Services.GameBanana.ApiModels;

/// <summary>
/// GameBanana API 返回的单个模组文件信息。
/// </summary>
public class ApiModFileInfo
{
    /// <summary>文件 Id。</summary>
    [JsonPropertyName("_idRow")]
    public int FileId { get; init; } = -1;

    /// <summary>文件名。</summary>
    [JsonPropertyName("_sFile")]
    public string FileName { get; init; } = null!;

    /// <summary>下载地址。</summary>
    [JsonPropertyName("_sDownloadUrl")]
    public string DownloadUrl { get; init; } = null!;

    /// <summary>添加时间戳。</summary>
    [JsonPropertyName("_tsDateAdded")]
    public int DateAdded { get; init; } = -1;

    /// <summary>文件描述。</summary>
    [JsonPropertyName("_sDescription")]
    public string Description { get; init; } = null!;

    /// <summary>文件大小（字节）。</summary>
    [JsonPropertyName("_nFilesize")]
    public int FileSize { get; init; } = -1;

    /// <summary>病毒分析结果代码。</summary>
    [JsonPropertyName("_sAnalysisResultCode")]
    public string AnalysisResultCode { get; init; } = null!;

    /// <summary>MD5 校验值。</summary>
    [JsonPropertyName("_sMd5Checksum")]
    public string Md5Checksum { get; init; } = null!;

    /// <summary>下载次数。</summary>
    [JsonPropertyName("_nDownloadCount")]
    public int DownloadCount { get; init; } = -1;
}