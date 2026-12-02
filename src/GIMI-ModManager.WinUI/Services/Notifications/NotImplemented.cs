namespace GIMI_ModManager.WinUI.Services.Notifications;

// 这是一个静态类，便于在应用各处快速弹出“功能未实现”通知。
/// <summary>
/// 便捷的静态入口，用于在应用各处快速弹出“功能未实现”通知。
/// </summary>
internal static class NotImplemented
{
    /// <summary>用于显示通知的通知管理器，需在启动时注入。</summary>
    public static NotificationManager NotificationManager { get; set; } = null!;

    /// <summary>显示“功能未实现”通知。</summary>
    /// <param name="message">自定义消息；为空时使用默认提示。</param>
    /// <param name="time">通知显示时长；为空时默认为 2 秒。</param>
    public static void Show(string? message = null, TimeSpan? time = null)
    {
        NotificationManager.ShowNotification("Not Implemented", message ?? "This feature is not implemented yet.",
            time ?? TimeSpan.FromSeconds(2));
    }
}