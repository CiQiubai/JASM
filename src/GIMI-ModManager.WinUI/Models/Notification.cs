using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Models;

/// <summary>
/// 待显示或正在显示的界面通知，包含标题、内容、持续时间与图标等信息。
/// </summary>
public class Notification : ObservableObject
{
    /// <summary>
    /// 创建通知。
    /// </summary>
    /// <param name="title">通知标题。</param>
    /// <param name="duration">通知显示的持续时间。</param>
    /// <param name="subtitle">可选的副标题。</param>
    /// <param name="content">可选的附加界面内容。</param>
    /// <param name="icon">可选的图标。</param>
    /// <param name="showNow">是否立即显示（跳过队列）。</param>
    /// <param name="logMessage">可选的日志消息。</param>
    /// <param name="type">通知类型，默认为信息。</param>
    public Notification(string title, TimeSpan duration, string? subtitle = null, UIElement? content = null,
        FontIcon? icon = null, bool showNow = false,
        string? logMessage = null, NotificationType type = NotificationType.Information)
    {
        Title = title;
        Subtitle = subtitle;
        Content = content;
        Duration = duration;
        Icon = icon;
        ShowNow = showNow;
        LogMessage = logMessage;
        Type = type;
    }

    /// <summary>
    /// 通知的唯一标识。
    /// </summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>
    /// 通知进入队列的时间。
    /// </summary>
    public DateTime QueueTime { get; } = DateTime.Now;

    /// <summary>
    /// 通知实际开始显示的时间；尚未显示时为 <see langword="null"/>。
    /// </summary>
    public DateTime? ShowTime { get; set; }

    /// <summary>
    /// 通知标题。
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// 通知副标题。
    /// </summary>
    public string? Subtitle { get; }

    /// <summary>
    /// 通知附带的界面内容。
    /// </summary>
    public UIElement? Content { get; }

    /// <summary>
    /// 通知显示的持续时间。
    /// </summary>
    public TimeSpan Duration { get; }

    /// <summary>
    /// 通知图标。
    /// </summary>
    public FontIcon? Icon { get; }

    /// <summary>
    /// 是否跳过队列立即显示。
    /// </summary>
    public bool ShowNow { get; }

    /// <summary>
    /// 写入日志时使用的消息。
    /// </summary>
    public string? LogMessage { get; set; }

    /// <summary>
    /// 通知类型。
    /// </summary>
    public NotificationType Type { get; }

    /// <summary>
    /// 是否已写入日志，用于避免重复记录。
    /// </summary>
    public bool IsLogged { get; set; }


    public override string ToString()
    {
        return LogMessage ?? $"Title: {Title} | Subtitle: {Subtitle} | Duration: {Duration} | " +
            $"Icon: {Icon} | ShowNow: {ShowNow} | ShowTime: {ShowTime}";
    }
}