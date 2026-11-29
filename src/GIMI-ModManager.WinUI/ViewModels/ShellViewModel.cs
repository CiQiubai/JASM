using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement.Updating;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.Views;
using Microsoft.UI.Xaml.Navigation;

namespace GIMI_ModManager.WinUI.ViewModels;

public partial class ShellViewModel : ObservableRecipient
{
    [Inject]
    public partial UpdateChecker UpdateChecker { get; set; }
    [Inject]
    public partial BusyService BusyService { get; set; }
    [Inject]
    public partial INavigationService NavigationService { get; set; }
    [Inject]
    public partial INavigationViewService NavigationViewService { get; set; }
    [ObservableProperty]
    public partial bool IsBackEnabled { get; set; }
    [ObservableProperty]
    public partial bool IsNotFirstTimeStartupPage { get; set; } = true;
    [ObservableProperty]
    public partial object? Selected { get; set; }
    [ObservableProperty]
    public partial int SettingsInfoBadgeOpacity { get; set; } = 0;
    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = true;

    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    [Inject]
    public partial ElevatorService ElevatorService { get; set; }

    partial void OnInjected()
    {
        NavigationService.Navigated += OnNavigated;
        UpdateChecker.NewVersionAvailable += OnNewVersionAvailable;
        BusyService.BusyChanged += (sender, e) =>
        {
            if (e.Key == global::GIMI_ModManager.WinUI.Services.BusyService.MainWindowKey)
                App.MainWindow.DispatcherQueue.TryEnqueue(() => IsEnabled = !e.IsBusy);
        };
    }

    public event EventHandler<bool>? ShowSettingsInfoBadge;

    private void OnNewVersionAvailable(object? sender, UpdateChecker.NewVersionEventArgs e)
    {
        if (UpdateChecker.IgnoredVersion == e.Version)
            return;


        var show = e.Version != new Version();
        App.MainWindow.DispatcherQueue.TryEnqueue(() =>
        {
            SettingsInfoBadgeOpacity = show ? 1 : 0;
            ShowSettingsInfoBadge?.Invoke(this, show);
        });
    }

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        IsBackEnabled = NavigationService.CanGoBack;
        if (e.SourcePageType == typeof(StartupPage) || e.SourcePageType == typeof(StartupViewModel))
            IsNotFirstTimeStartupPage = false; // On the StartupPage => Hide the MenuBar
        else
            IsNotFirstTimeStartupPage = true; // Not on the StartupPage => Show the MenuBar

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

    public async Task RefreshGenshinMods()
    {
        if (!IsNotFirstTimeStartupPage)
        {
            return;
        }

        if (ElevatorService.ElevatorStatus == ElevatorStatus.NotRunning)
        {
            NotificationManager.ShowNotification("Elevator is not running",
                "Please start the Elevator first in the Settings page",
                TimeSpan.FromSeconds(5));
        }
        else
            await Task.Run(async () => await ElevatorService.RefreshGenshinMods());
    }
}