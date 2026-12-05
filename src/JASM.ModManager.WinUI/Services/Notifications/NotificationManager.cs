using CommunityToolkit.Mvvm.ComponentModel;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.Services.Notifications;

/// <summary>
/// 通知管理器：使用后台消费者队列依次展示通知，并支持“立即显示”优先通知。
/// </summary>
public partial class NotificationManager : ObservableObject
{
    private readonly ILogger<NotificationManager> _logger;
    private readonly IUiDispatcher _uiDispatcher;

    /// <summary>创建通知管理器。</summary>
    /// <param name="logger">日志记录器。</param>
    /// <param name="uiDispatcher">UI 线程调度接缝。</param>
    public NotificationManager(ILogger<NotificationManager> logger, IUiDispatcher uiDispatcher)
    {
        _logger = logger;
        _uiDispatcher = uiDispatcher;
    }

    private CancellationTokenSource _cts = new();

    /// <summary>已展示过的通知（按时间正序）。</summary>
    public ReadOnlyObservableCollection<Notification> Notifications => new(_notifications);

    /// <summary>已展示过的通知（按时间倒序）。</summary>
    public ReadOnlyObservableCollection<Notification> NotificationsReverse =>
        new(new ObservableCollection<Notification>(_notifications.Reverse()));

    /// <summary>当前正在展示的通知。</summary>
    [ObservableProperty]
    public partial Notification? ActiveNotification { get; set; } = null;

    /// <summary>当前是否有通知正在展示。</summary>
    [ObservableProperty]
    public partial bool IsNotificationActive { get; set; }
    private readonly ObservableCollection<Notification> _notifications = new();
    private readonly BlockingCollection<Notification>
        _newNotifications = new(new ConcurrentQueue<Notification>());

    private bool _showNowFlag;

    private bool _isInitialized;

    /// <summary>启动后台通知消费循环；重复初始化会抛出异常。</summary>
    public void Initialize()
    {
        if (_isInitialized)
            throw new InvalidOperationException("Already initialized");
        _isInitialized = true;

        _logger.LogDebug("Initialized");

        Task.Factory.StartNew(async () =>
            {
                try
                {
                    await NotificationConsumerAsync().ConfigureAwait(false);
                }
                catch (TaskCanceledException)
                {
                }
                catch (OperationCanceledException)
                {
                }
            }, _cts.Token, TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    private void GetAndSortNotifications(List<Notification> notifications)
    {
        notifications.Add(_newNotifications.Take(_cts.Token));


        // 从队列中取出所有通知
        while (_newNotifications.TryTake(out var notification))
        {
            notifications.Add(notification);
        }

        _showNowFlag = false;

        // 优先展示 ShowNow 的通知，其余按入队时间排序
        var priorityNotifications = notifications.Where((n) => n.ShowNow).OrderBy(n => n.QueueTime).ToArray();
        var normalNotifications = notifications.Where((n) => !n.ShowNow).OrderBy(n => n.QueueTime).ToArray();

        notifications.Clear();
        notifications.AddRange(priorityNotifications);
        notifications.AddRange(normalNotifications);

        foreach (var notification in notifications.Where(n => !n.IsLogged).ToArray())
        {
            _logger.LogInformation("Title: {Title} | Body: {Message}", notification.Title,
                notification.Subtitle ?? notification.LogMessage);
            notification.IsLogged = true;
        }
    }

    private void RemoveNotification(List<Notification> notifications, Notification notification)
    {
        var index = notifications.FindIndex((n) => n.Id == notification.Id);
        notifications.RemoveAt(index);
    }

    private async Task NotificationConsumerAsync()
    {
        var notifications = new List<Notification>();
        while (!_cts.IsCancellationRequested)
        {
            // 从队列中取出所有通知
            GetAndSortNotifications(notifications);

            while (notifications.Count != 0)
            {
                if (_showNowFlag)
                    break;

                var notification = notifications.FirstOrDefault();
                if (notification is null)
                    break;

                var duration = notification.Duration;

                var delayTask = Task.Delay(duration, _cts.Token);
                await SetCurrentShownNotification(notification).ConfigureAwait(false);
                RemoveNotification(notifications, notification);


                // 以 100ms 为间隔轮询，以便及时响应“立即显示”或通知被关闭
                while (!delayTask.IsCompleted)
                {
                    await Task.Delay(100, _cts.Token).ConfigureAwait(false);
                    if (_showNowFlag)
                        break;

                    if (!IsNotificationActive)
                        break;
                }

                await SetCurrentShownNotification(null).ConfigureAwait(false);
                await Task.Delay(700, _cts.Token).ConfigureAwait(false); // 通知切换间隙
            }
        }
    }


    private Task SetCurrentShownNotification(Notification? notification)
    {
        _uiDispatcher.TryEnqueue(DispatcherQueuePriority.High, () =>
        {
            //if (ActiveNotification is not null)
            //    ActiveNotification.OnClosing();

            // 移除当前通知
            IsNotificationActive = false;
            ActiveNotification = null;
            if (notification is null)
                return;

            _notifications.Add(notification);
            notification.ShowTime = DateTime.Now;
            ActiveNotification = notification;
            IsNotificationActive = true;
        });

        return Task.CompletedTask;
    }


    /// <summary>展示一条通知。</summary>
    /// <param name="title">通知标题。</param>
    /// <param name="message">通知内容。</param>
    /// <param name="duration">展示时长；为空时使用默认时长。</param>
    public void ShowNotification(string title, string message, TimeSpan? duration)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        QueueNotification(title, message, duration: duration);
    }

    /// <summary>展示一条简单通知。</summary>
    /// <param name="notification">通知数据。</param>
    public void ShowNotification(SimpleNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification.Title);
        ArgumentNullException.ThrowIfNull(notification.Message);
        QueueNotification(notification.Title, notification.Message, duration: notification.Duration);
    }


    /// <summary>将通知加入展示队列。</summary>
    /// <param name="title">通知标题。</param>
    /// <param name="subtitle">副标题或正文。</param>
    /// <param name="content">自定义 UI 内容。</param>
    /// <param name="duration">展示时长；为空时默认为 4 秒。</param>
    /// <param name="icon">图标。</param>
    /// <param name="showNow">是否优先立即展示。</param>
    /// <param name="onClosing">关闭时的回调。</param>
    /// <param name="logMessage">写入日志的文本。</param>
    public void QueueNotification(string title, string? subtitle = null, UIElement? content = null,
        TimeSpan? duration = null, FontIcon? icon = null, bool showNow = false,
        Action? onClosing = null, string? logMessage = null)
    {
        ArgumentNullException.ThrowIfNull(title);

        duration ??= TimeSpan.FromSeconds(4);

        var newNotification = new Notification(title, duration.Value, subtitle, content, icon, showNow,
            logMessage);


        _newNotifications.Add(newNotification);

        if (showNow)
            _showNowFlag = true;
    }


    /// <summary>取消并停止通知消费循环。</summary>
    public void CancelAndStop()
    {
        if (_cts is null || _cts.IsCancellationRequested)
            return;
        var cts = _cts;
        _cts = null!;
        cts.Cancel();
        cts.Dispose();
        _logger.LogDebug($"{nameof(NotificationManager)} stopped");
    }
}

/// <summary>通知类型。</summary>
public enum NotificationType
{
    /// <summary>普通信息。</summary>
    Information,
    /// <summary>错误信息。</summary>
    Error
}

/*public interface INotificationManager
{
    public bool IsNotificationActive { get; }
    public ReadOnlyObservableCollection<Notification> Notifications { get; }
    public Notification ActiveNotification { get; }

    public void ShowNotification(string title, string message, TimeSpan? duration);
}*/

/// <summary>简化的通知数据。</summary>
public record SimpleNotification
{
    /// <summary>创建简单通知。</summary>
    /// <param name="title">通知标题。</param>
    /// <param name="message">通知内容。</param>
    /// <param name="duration">展示时长；为空时默认为 3 秒。</param>
    public SimpleNotification(string title, string message = "", TimeSpan? duration = null)
    {
        Title = title;
        Message = message;
        Duration = duration ?? TimeSpan.FromSeconds(3);
    }

    /// <summary>通知标题。</summary>
    public string Title { get; set; }
    /// <summary>通知内容。</summary>
    public string Message { get; set; }
    /// <summary>展示时长。</summary>
    public TimeSpan Duration { get; set; }
}