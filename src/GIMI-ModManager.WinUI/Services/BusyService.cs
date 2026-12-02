using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Concurrent;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 全局忙碌状态服务：按页面类型（或主窗口）维护忙碌标记，
/// 供界面在耗时操作期间显示加载/禁用状态。
/// </summary>
public sealed class BusyService
{
    private readonly ConcurrentDictionary<string, bool> _busyIndicators = new();
    /// <summary>主窗口忙碌标记所使用的键。</summary>
    public const string MainWindowKey = "MainWindow";


    /// <summary>当某个页面或主窗口的忙碌状态发生变化时触发。</summary>
    public event EventHandler<BusyChangedEventArgs>? BusyChanged;


    /// <summary>判断指定页面（以接收者类型标识）当前是否处于忙碌状态。</summary>
    public bool IsPageBusy<T>(T recipient) where T : ObservableRecipient
    {
        var type = recipient.GetType();

        return _busyIndicators.TryGetValue(type.FullName!, out var isBusy) && isBusy;
    }

    /// <summary>
    /// 将指定页面标记为忙碌，并返回释放器；释放器 Dispose 时自动解除忙碌状态。
    /// </summary>
    /// <returns>用于在完成后解除忙碌状态的释放器，建议配合 <c>using</c> 使用。</returns>
    public BusyReleaser SetPageBusy<T>(T recipient) where T : ObservableRecipient
    {
        var type = recipient.GetType();

        _busyIndicators.AddOrUpdate(type.FullName!, true, (key, oldValue) => true);
        BusyChanged?.Invoke(this, new BusyChangedEventArgs(type.FullName!, true));

        return new BusyReleaser(() =>
        {
            _busyIndicators.AddOrUpdate(type.FullName!, false, (key, oldValue) => false);
            BusyChanged?.Invoke(this, new BusyChangedEventArgs(type.FullName!, false));
        });
    }


    /// <summary>判断主窗口当前是否处于忙碌状态。</summary>
    public bool IsMainWindowBusy()
    {
        return _busyIndicators.TryGetValue(MainWindowKey, out var isBusy) && isBusy;
    }

    /// <summary>
    /// 将主窗口标记为忙碌，并返回释放器；释放器 Dispose 时自动解除忙碌状态。
    /// </summary>
    /// <returns>用于在完成后解除忙碌状态的释放器，建议配合 <c>using</c> 使用。</returns>
    public BusyReleaser SetMainWindowBusy()
    {
        _busyIndicators.AddOrUpdate(MainWindowKey, true, (key, oldValue) => true);
        BusyChanged?.Invoke(this, new BusyChangedEventArgs(MainWindowKey, true));

        return new BusyReleaser(() =>
        {
            _busyIndicators.AddOrUpdate(MainWindowKey, false, (key, oldValue) => false);
            BusyChanged?.Invoke(this, new BusyChangedEventArgs(MainWindowKey, false));
        });
    }
}

/// <summary>忙碌状态变化事件的参数，包含发生变化的键与新的忙碌值。</summary>
public class BusyChangedEventArgs : EventArgs
{
    /// <summary>发生状态变化的键（页面类型的全名或 <see cref="BusyService.MainWindowKey"/>）。</summary>
    public string Key { get; }
    /// <summary>变化后的忙碌状态。</summary>
    public bool IsBusy { get; }

    /// <summary>创建忙碌状态变化事件参数。</summary>
    /// <param name="key">发生状态变化的键。</param>
    /// <param name="isBusy">变化后的忙碌状态。</param>
    public BusyChangedEventArgs(string key, bool isBusy)
    {
        Key = key;
        IsBusy = isBusy;
    }

    /// <summary>判断该事件的键是否对应指定页面的类型。</summary>
    public bool IsKey<T>(T pageType) where T : ObservableRecipient
    {
        return Key == pageType.GetType().FullName!;
    }
}

/// <summary>忙碌状态释放器：Dispose 时执行预先注册的解除忙碌回调。</summary>
/// <param name="releaseAction">解除忙碌状态的回调。</param>
public readonly struct BusyReleaser(Action releaseAction) : IDisposable
{
    /// <summary>执行解除忙碌状态的回调。</summary>
    public void Dispose()
    {
        releaseAction();
    }
}