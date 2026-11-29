using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.AppManagement.Updating;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.Views;
using Microsoft.UI.Xaml.Navigation;

namespace GIMI_ModManager.WinUI.ViewModels;

public partial class ShellViewModel : ObservableRecipient
{
    private readonly UpdateChecker _updateChecker;
    private readonly BusyService _busyService;
    private readonly INavigationService _navigationService;
    private readonly INavigationViewService _navigationViewService;
    [ObservableProperty] public partial bool IsBackEnabled { get; set; }
    [ObservableProperty] public partial bool IsNotFirstTimeStartupPage { get; set; } = true;
    [ObservableProperty] public partial object? Selected { get; set; }
    [ObservableProperty] public partial int SettingsInfoBadgeOpacity { get; set; } = 0;
    [ObservableProperty] public partial bool IsEnabled { get; set; } = true;

    public NotificationManager NotificationManager { get; }
    public ElevatorService ElevatorService { get; }

    public ShellViewModel(INavigationService navigationService, INavigationViewService navigationViewService,
        NotificationManager notificationManager, ElevatorService elevatorService, UpdateChecker updateChecker,
        BusyService busyService)
    {
        _navigationService = navigationService;
        _navigationService.Navigated += OnNavigated;
        _navigationViewService = navigationViewService;
        NotificationManager = notificationManager;
        ElevatorService = elevatorService;
        _updateChecker = updateChecker;
        _busyService = busyService;
        _updateChecker.NewVersionAvailable += OnNewVersionAvailable;
        _busyService.BusyChanged += (sender, e) =>
        {
            if (e.Key == BusyService.MainWindowKey)
                App.MainWindow.DispatcherQueue.TryEnqueue(() => IsEnabled = !e.IsBusy);
        };
    }

    public event EventHandler<bool>? ShowSettingsInfoBadge;

    private void OnNewVersionAvailable(object? sender, UpdateChecker.NewVersionEventArgs e)
    {
        if (_updateChecker.IgnoredVersion == e.Version)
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
        IsBackEnabled = _navigationService.CanGoBack;
        if (e.SourcePageType == typeof(StartupPage) || e.SourcePageType == typeof(StartupViewModel))
            IsNotFirstTimeStartupPage = false; // On the StartupPage => Hide the MenuBar
        else
            IsNotFirstTimeStartupPage = true; // Not on the StartupPage => Show the MenuBar

        if (e.SourcePageType == typeof(SettingsPage))
        {
            Selected = _navigationViewService.SettingsItem;
            return;
        }

        var selectedItem = _navigationViewService.GetSelectedItem(e.SourcePageType, e.Parameter);
        if (selectedItem != null)
        {
            Selected = selectedItem;
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotFirstTimeStartupPage))]
    private void OnMenuSettings()
    {
        if (_navigationService.Frame!.Content is SettingsPage)
        {
            _navigationService.NavigateTo(typeof(CharactersViewModel).FullName!);
            return;
        }

        _navigationService.NavigateTo(typeof(SettingsViewModel).FullName!);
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