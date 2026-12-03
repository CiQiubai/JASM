using CommunityToolkit.WinUI;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;

namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 应用外壳页面，包含导航视图、自定义标题栏、全局快捷键与游戏切换入口。
/// </summary>
public sealed partial class ShellPage : Page
{
    private static ILanguageLocalizer Localizer => InjectServiceLocator.Get<ILanguageLocalizer>();

    /// <summary>
    /// 外壳页面的视图模型。
    /// </summary>
    public ShellViewModel ViewModel { get; }

    /// <summary>
    /// 由依赖注入容器提供的导航服务，其 Frame 绑定到页面内的导航框架。
    /// </summary>
    [Inject]
    public partial INavigationService NavigationService { get; }

    /// <summary>
    /// 由依赖注入容器提供的导航视图服务，负责维护导航菜单项。
    /// </summary>
    [Inject]
    public partial INavigationViewService NavigationViewService { get; }

    /// <summary>
    /// 由依赖注入容器提供的游戏服务，初始化完成后用于生成分类菜单。
    /// </summary>
    [Inject]
    public partial IGameService GameService { get; }

    /// <summary>
    /// 由依赖注入容器提供的应用路径提供器，用于定位图标资源。
    /// </summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; }

    /// <summary>
    /// 由依赖注入容器提供的已选游戏服务，用于在页脚列出其他可选游戏。
    /// </summary>
    [Inject]
    public partial SelectedGameService SelectedGameService { get; }

    /// <summary>
    /// 由依赖注入容器提供的生命周期服务，用于切换游戏时重启应用。
    /// </summary>
    [Inject]
    public partial LifeCycleService LifeCycleService { get; }

    /// <summary>
    /// 由依赖注入容器提供的 UI 线程调度接缝。
    /// </summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; }

    /// <summary>
    /// 由依赖注入容器提供的窗口管理服务，用于设置主窗口的自定义标题栏。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; }

    /// <summary>
    /// 初始化外壳页面，绑定导航框架、设置自定义标题栏并注册全局事件处理。
    /// </summary>
    /// <param name="viewModel">外壳页面视图模型。</param>
    public ShellPage(ShellViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        NavigationService.Frame = NavigationFrame;
        NavigationViewService.Initialize(NavigationViewControl);

        NavigationViewControl.IsPaneOpen = false;


        // TODO: 通过更新 /Assets/WindowIcon.ico 来设置标题栏图标。
        // 要实现完整的窗口主题与 Mica 支持，需要使用自定义标题栏。
        // https://docs.microsoft.com/windows/apps/develop/title-bar?tabs=winui3#full-customization
        // 启用自定义标题栏，才能让整个窗口支持主题色与 Mica 材质。
        WindowManagerService.MainWindow.ExtendsContentIntoTitleBar = true;
        WindowManagerService.MainWindow.SetTitleBar(AppTitleBar);
        WindowManagerService.MainWindow.Activated += MainWindow_Activated;
        AppTitleBarText.Text = ResourceExtensions.GetLocalized("AppDisplayName");
#if DEBUG
        // 调试构建下在标题中追加标记，便于区分运行版本
        AppTitleBarText.Text += " - DEBUG";
#endif
        KeyDown += GlobalKeyHandler_Invoked;
        PointerPressed += GlobalMouseHandler_Invoked;

        Loaded += (sender, args) =>
        {
            var bindings = new Binding()
            {
                Source = ViewModel,
                Path = new PropertyPath(nameof(ViewModel.SettingsInfoBadgeOpacity)),
                Mode = BindingMode.OneWay
            };

            var settingsItem = (NavigationViewItem)NavigationViewControl.SettingsItem;
            // 在设置项上叠加 InfoBadge，其不透明度由视图模型控制，用作新设置提醒
            var infoBadge = new InfoBadge() { Opacity = 0, Value = 1 };
            settingsItem.InfoBadge = infoBadge;


            BindingOperations.SetBinding(settingsItem.InfoBadge, OpacityProperty, bindings);

            Bindings.Update();
        };

        GameService.Initialized += GameServiceOnInitialized;

#if RELEASE
        // 发布版本中隐藏调试菜单
        // 发布版本中隐藏调试菜单入口
        DebugItem.Visibility = Visibility.Collapsed;

#endif
    }

    /// <summary>
    /// 游戏服务初始化完成后，在 UI 线程上生成分类导航菜单和页脚的游戏切换入口。
    /// </summary>
    private void GameServiceOnInitialized(object? sender, EventArgs e)
    {
        // 游戏服务可能在后台线程完成初始化，因此通过调度接缝回到 UI 线程创建控件
        UiDispatcher.TryEnqueue(() =>
        {
            var categories = GameService.GetCategories();
            var index = 0;
            foreach (var category in categories)
            {
                var categoryViewItem = new NavigationViewItem()
                {
                    Content = category.DisplayNamePlural,
                    Tag = category.InternalName.Id
                };
                NavigationHelper.SetNavigateToParameter(categoryViewItem, category);
                NavigationHelper.SetNavigateTo(categoryViewItem, typeof(CharactersViewModel).FullName!);


                switch (category.ModCategory)
                {
                    case ModCategory.Character:
                        // 字形码 E716 为内置字体图标（人物）
                        categoryViewItem.Icon = new FontIcon() { Glyph = "\uE716" };

                        NavigationViewService.MenuItems!.Insert(index, categoryViewItem);
                        break;
                    case ModCategory.NPC:
                        categoryViewItem.Icon = new BitmapIcon()
                        {
                            UriSource = new Uri(Path.Combine(PathProvider.AssetsDirectory, "NPC_Icon.png")),
                            ShowAsMonochrome = true
                        };

                        NavigationViewService.MenuItems!.Insert(index, categoryViewItem);
                        break;
                    case ModCategory.Object:
                        // 字形码 E8FC 为内置字体图标（物品）
                        categoryViewItem.Icon = new FontIcon() { Glyph = "\uE8FC" };

                        NavigationViewService.MenuItems!.Insert(index, categoryViewItem);
                        break;
                    case ModCategory.Weapons:
                        categoryViewItem.Icon = new BitmapIcon()
                        {
                            UriSource = new Uri(Path.Combine(PathProvider.AssetsDirectory, "Weapon_Icon.png")),
                            ShowAsMonochrome = false
                        };

                        NavigationViewService.MenuItems!.Insert(index, categoryViewItem);
                        break;


                    case ModCategory.Ui:
                    case ModCategory.Gliders:
                    case ModCategory.Custom:
                    default:
                        // 其余分类（界面、滑条、自定义）统一使用字形码 F142 的通用图标
                        categoryViewItem.Icon = new FontIcon() { Glyph = "\uF142" };
                        NavigationViewService.MenuItems!.Insert(index, categoryViewItem);
                        break;
                }

                index++;

                //const string menuName = "Categories";
                //if (NavigationViewControl.MenuItems[1] is NavigationViewItem { Tag: not null } menuItem &&
                //    menuItem.Tag.Equals(menuName))
                //{
                //    menuItem.MenuItems.Add(categoryViewItem);
                //}
                //else
                //{
                //    var categoriesItem = new NavigationViewItem()
                //    {
                //        Content = menuName,
                //        Icon = new FontIcon() { Glyph = "\uE712" },
                //        Tag = menuName,
                //        SelectsOnInvoked = false
                //    };


                //    categoriesItem.MenuItems.Add(categoryViewItem);

                //    NavigationHelper.SetNavigateToParameter(categoryViewItem, category);
                //    NavigationViewControl.MenuItems.Insert(1, categoriesItem);
                //    categoriesItem.IsExpanded = true;
                //}
            }
        });

        UiDispatcher.EnqueueAsync(async () =>
        {
            var notSelectedGame = await SelectedGameService.GetNotSelectedGameAsync();

            // 逆序插入，使最终页脚中的游戏顺序与配置顺序一致
            foreach (var game in notSelectedGame.Reverse())
            {
                var content = new StackPanel()
                {
                    Orientation = Orientation.Horizontal
                };

                var gameInfo = await GameService.GetGameInfoAsync(game);

                if (gameInfo is null)
                    return;

                content.Children.Add(new Grid()
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(8),
                    Children =
                {
                    new Image()
                    {
                        Source = new BitmapImage(new Uri(gameInfo.GameIcon)) { DecodePixelWidth = 20 }
                    }
                }
                });

                content.Children.Add(new TextBlock()
                {
                    Text = gameInfo.GameName,
                    Margin = new Thickness(16, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });

                var navigationItem = new NavigationViewItem()
                {
                    Name = "SwitchGameButton",
                    Content = content,
                    Tag = $"{gameInfo.GameShortName}"
                };

                NavigationViewControl.FooterMenuItems.Insert(0, navigationItem);
                // 双击页脚中的游戏项才会真正重启应用并切换游戏
                navigationItem.DoubleTapped += SwitchGameButtonOnDoubleTapped;

                var toolTip = new ToolTip
                {
                    Content = Localizer.GetFormattedStringOrDefault("/Dialogs/DoubleClickToSwitchGame",
                        "Double click to switch to {0}", gameInfo.GameName)
                };

                ToolTipService.SetToolTip(navigationItem, toolTip);
            }
        });
    }

    /// <summary>
    /// 处理鼠标侧键：XButton1 后退、XButton2 前进。
    /// </summary>
    private void GlobalMouseHandler_Invoked(object sender, PointerRoutedEventArgs e)
    {
        if (!IsEnabled)
            return;

        // 判断按下的是否为鼠标第 4 或第 5 键（侧键）
        var mouseButton = e.GetCurrentPoint(this).Properties.PointerUpdateKind;

        if (mouseButton is not (PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton2Pressed))
            return;

        switch (mouseButton)
        {
            case PointerUpdateKind.XButton1Pressed when NavigationService.CanGoBack:
                NavigationService.GoBack();
                break;
            case PointerUpdateKind.XButton2Pressed when NavigationService.CanGoForward:
                NavigationService.GoForward();
                break;
        }
    }


    /// <summary>
    /// 页面加载完成后更新标题栏主题色，并注册返回导航的键盘快捷键（Alt+左方向键、GoBack 键）。
    /// </summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        TitleBarHelper.UpdateTitleBar(WindowManagerService.MainWindow, RequestedTheme);

        KeyboardAccelerators.Add(BuildKeyboardAccelerator(VirtualKey.Left, VirtualKeyModifiers.Menu));
        KeyboardAccelerators.Add(BuildKeyboardAccelerator(VirtualKey.GoBack));
    }

    /// <summary>
    /// 窗口激活状态变化时切换标题文字颜色，并缓存标题栏元素。
    /// </summary>
    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        // 窗口失焦时使用禁用态颜色，否则使用正常颜色
        var resource = args.WindowActivationState == WindowActivationState.Deactivated
            ? "WindowCaptionForegroundDisabled"
            : "WindowCaptionForeground";

        AppTitleBarText.Foreground = (SolidColorBrush)Application.Current.Resources[resource];
    }

    /// <summary>
    /// 导航视图显示模式变化时调整自定义标题栏的左边距，避开导航按钮区域。
    /// </summary>
    private void NavigationViewControl_DisplayModeChanged(NavigationView sender,
        NavigationViewDisplayModeChangedEventArgs args)
    {
        AppTitleBar.Margin = new Thickness()
        {
            // 最小模式下导航区域宽度为紧凑面板的两倍，需相应加大左边距
            Left = ViewModel.IsNotFirstTimeStartupPage
                ? sender.CompactPaneLength * (sender.DisplayMode == NavigationViewDisplayMode.Minimal ? 2 : 1)
                : 32,
            Top = AppTitleBar.Margin.Top,
            Right = AppTitleBar.Margin.Right,
            Bottom = AppTitleBar.Margin.Bottom
        };
    }

    /// <summary>
    /// 构建并订阅返回导航的键盘快捷键。
    /// </summary>
    /// <param name="key">快捷键的主按键。</param>
    /// <param name="modifiers">可选的修饰键组合。</param>
    /// <returns>已订阅事件处理的快捷键对象。</returns>
    private KeyboardAccelerator BuildKeyboardAccelerator(VirtualKey key, VirtualKeyModifiers? modifiers = null)
    {
        var keyboardAccelerator = new KeyboardAccelerator() { Key = key };

        if (modifiers.HasValue)
            keyboardAccelerator.Modifiers = modifiers.Value;

        keyboardAccelerator.Invoked += OnKeyboardAcceleratorInvoked;

        return keyboardAccelerator;
    }

    /// <summary>
    /// 快捷键触发时执行后退导航，若无法后退则不将事件标记为已处理。
    /// </summary>
    private void OnKeyboardAcceleratorInvoked(KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs args)
    {
        var result = NavigationService.GoBack();

        args.Handled = result;
    }

    /// <summary>
    /// 彩蛋（Konami 码风格）按键序列，最后一步可用空格或回车触发。
    /// </summary>
    private readonly VirtualKey[] _code = new[]
    {
        VirtualKey.Up, VirtualKey.Up, VirtualKey.Down, VirtualKey.Down, VirtualKey.Left, VirtualKey.Right,
        VirtualKey.Left, VirtualKey.Right, VirtualKey.B, VirtualKey.A, VirtualKey.Enter, VirtualKey.Space
    };

    /// <summary>
    /// 已输入的彩蛋按键序列缓存。
    /// </summary>
    private readonly List<VirtualKey> _codeKeys = new();

    /// <summary>
    /// 全局按键处理：F10 刷新模组列表，并识别彩蛋按键序列。
    /// </summary>
    private async void GlobalKeyHandler_Invoked(object sender, KeyRoutedEventArgs e)
    {
        if (!IsEnabled)
            return;

        // F10 为刷新原神模组的快捷键
        if (e.Key == VirtualKey.F10)
        {
            await ViewModel.RefreshGenshinMods();
            return;
        }


        if (_code.Contains(e.Key))
        {
            //_codeKeys.AddRange(_code[..^2].Append(VirtualKey.Space));
            _codeKeys.Add(e.Key);
        }
        else
            _codeKeys.Clear();


        // 输入序列与除最后一位外的彩蛋序列一致，且以空格或回车结尾时触发彩蛋
        if (_codeKeys.Count == _code.Length - 1 &&
            _codeKeys.SequenceEqual(_code.Take(_code.Length - 2).Append(VirtualKey.Space)) ||
            _codeKeys.SequenceEqual(_code.Take(_code.Length - 2).Append(VirtualKey.Enter)))
        {
            Perform_XD();
            _codeKeys.Clear();
        }
        else if (_code.Length < _codeKeys.Count - 1)
            _codeKeys.Clear();
    }

    /// <summary>
    /// 导航到彩蛋页面。
    /// </summary>
    private void Perform_XD()
    {
        NavigationService.NavigateTo(typeof(EasterEggVM).FullName!);
    }

    /// <summary>
    /// 双击页脚中的其他游戏时重启应用，并在关闭后把该游戏设为当前游戏。
    /// </summary>
    private async void SwitchGameButtonOnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not NavigationViewItem)
            return;
        e.Handled = true;
        // 短暂延迟，让双击手势与视觉反馈先完成再重启应用
        await Task.Delay(200);

        if (sender is FrameworkElement { Tag: string gameName })
        {
            await LifeCycleService
                .RestartAsync(notifyOnError: true,
                    postShutdownLogic: () => SelectedGameService.SetSelectedGame(gameName))
                    .ConfigureAwait(false);
        }
    }
}