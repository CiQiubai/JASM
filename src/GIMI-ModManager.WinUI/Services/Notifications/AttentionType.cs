namespace GIMI_ModManager.WinUI.Services.Notifications;

/// <summary>模组需要用户关注的状态类型。</summary>
public enum AttentionType
{
    /// <summary>无特殊状态。</summary>
    None,
    /// <summary>模组为新增。</summary>
    Added,
    /// <summary>模组已被修改。</summary>
    Modified,
    /// <summary>模组有可用更新；同时会显示在角色概览中。</summary>
    UpdateAvailable, // Also show in character overview
    /// <summary>模组发生错误；同时会显示在角色概览中。</summary>
    Error // Also show in character overview
}