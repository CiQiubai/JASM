using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement.Updating;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.Views;
using Microsoft.UI.Xaml.Navigation;

namespace GIMI_ModManager.WinUI.ViewModels;

/// <summary>
/// 应用外壳窗口的视图模型，负责导航、版本提示以及全局忙碌状态控制。
/// </summary>
public partial class ShellViewModel : ObservableRecipient
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>
    /// 获取或设置更新检查器（依赖注入）。
    /// </summary>
    [Inject]
    public partial UpdateChecker UpdateChecker { get; set; }

    /// <summary>
    /// 获取或设置忙碌状态服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial BusyService BusyService { get; set; }

    /// <summary>
    /// 获取或设置导航服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial INavigationService NavigationService { get; set; }

    /// <summary>
    /// 获取或设置导航视图服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial INavigationViewService NavigationViewService { get; set; }

    /// <summary>
    /// 获取或设置是否允许返回上一页。
    /// </summary>
    [ObservableProperty]
    public partial bool IsBackEnabled { get; set; }

    /// <summary>
    /// 获取或设置当前是否不在首次启动页（不在启动页时显示菜单栏）。
    /// </summary>
    [ObservableProperty]
    public partial bool IsNotFirstTimeStartupPage { get; set; } = true;

    /// <summary>
    /// 获取或设置导航视图中当前选中的项。
    /// </summary>
    [ObservableProperty]
    public partial object? Selected { get; set; }

    /// <summary>
    /// 获取或设置设置菜单信息徽标的透明度（0 表示隐藏）。
    /// </summary>
    [ObservableProperty]
    public partial int SettingsInfoBadgeOpacity { get; set; } = 0;

    /// <summary>
    /// 获取或设置主窗口内容是否可用（忙碌时禁用）。
    /// </summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = true;

    /// <summary>
    /// 获取或设置通知管理器（依赖注入）。
    /// </summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }

    /// <summary>
    /// 获取或设置 Elevator 服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }

    /// <summary>
    /// 获取或设置 UI 线程调度接缝（依赖注入）。
    /// </summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    partial void OnInjected()
    {
        NavigationService.Navigated += OnNavigated;
        UpdateChecker.NewVersionAvailable += OnNewVersionAvailable;
        // 仅响应主窗口的忙碌状态变化，并在 UI 线程上更新 IsEnabled
        BusyService.BusyChanged += (sender, e) =>
        {
            if (e.Key == global::GIMI_ModManager.WinUI.Services.BusyService.MainWindowKey)
                UiDispatcher.TryEnqueue(() => IsEnabled = !e.IsBusy);
        };
    }

    /// <summary>
    /// 当设置菜单信息徽标显隐状态变化时触发。
    /// </summary>
    public event EventHandler<bool>? ShowSettingsInfoBadge;

    /// <summary>
    /// 检测到新版本时更新设置徽标显示状态；被忽略的版本不做提示。
    /// </summary>
    private void OnNewVersionAvailable(object? sender, UpdateChecker.NewVersionEventArgs e)
    {
        if (UpdateChecker.IgnoredVersion == e.Version)
            return;


        // 空版本号表示无可用更新，不显示徽标
        var show = e.Version != new Version();
        UiDispatcher.TryEnqueue(() =>
        {
            SettingsInfoBadgeOpacity = show ? 1 : 0;
            ShowSettingsInfoBadge?.Invoke(this, show);
        });
    }

    /// <summary>
    /// 页面导航完成后同步返回按钮状态与菜单选中项。
    /// </summary>
    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        IsBackEnabled = NavigationService.CanGoBack;
        if (e.SourcePageType == typeof(StartupPage) || e.SourcePageType == typeof(StartupViewModel))
            IsNotFirstTimeStartupPage = false; // 处于启动页时隐藏菜单栏
        else
            IsNotFirstTimeStartupPage = true; // 不在启动页时显示菜单栏

        if (e.SourcePageType == typeof(SettingsPage))
        {
            Selected = NavigationViewService.SettingsItem;
            return;
        }

        var selectedItem = NavigationViewService.GetSelectedItem(e.SourcePageType, e.Parameter);
        if (selectedItem != null)
        {
            Selected = selectedItem;
        }
    }

    /// <summary>
    /// 菜单“设置”命令：若当前已在设置页则返回角色列表，否则导航到设置页。
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsNotFirstTimeStartupPage))]
    private void OnMenuSettings()
    {
        if (NavigationService.Frame!.Content is SettingsPage)
        {
            NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!);
            return;
        }

        NavigationService.NavigateTo(typeof(SettingsViewModel).FullName!);
    }

    /// <summary>
    /// 请求 Elevator 刷新游戏模组；若 Elevator 未运行则提示用户先启动。
    /// </summary>
    public async Task RefreshGenshinMods()
    {
        if (!IsNotFirstTimeStartupPage)
        {
            return;
        }

        if (ElevatorService.ElevatorStatus == ElevatorStatus.NotRunning)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ElevatorIsNotRunning", "Elevator is not running"),
                Localizer.GetLocalizedStringOrDefault("/Notifications/PleaseStartTheElevatorFirstInTheSettingsPage", "Please start the Elevator first in the Settings page"),
                TimeSpan.FromSeconds(5));
        }
        else
            await Task.Run(async () => await ElevatorService.RefreshGenshinMods());
    }
}