using JASM.ModManager.WinUI.Contracts.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Xaml.Interactivity;
namespace JASM.ModManager.WinUI.Behaviors;

/// <summary>
/// 让 <see cref="NavigationView"/> 的标题与标题模板跟随当前导航到的页面变化。
/// 页面可通过附加属性 <c>HeaderMode</c>、<c>HeaderContext</c>、<c>HeaderTemplate</c> 自定义标题。
/// </summary>
public partial class NavigationViewHeaderBehavior : Behavior<NavigationView>
{
    /// <summary>注入的导航服务，用于订阅页面导航事件。</summary>
    [Inject]
    public partial INavigationService NavigationService { get; }

    // 行为实例由 XAML 创建，静态字段供附加属性的变更回调访问当前实例
    private static NavigationViewHeaderBehavior? _current;

    private Page? _currentPage;

    /// <summary>当页面未指定标题模板时使用的默认模板。</summary>
    public DataTemplate? DefaultHeaderTemplate
    {
        get; set;
    }

    /// <summary>当页面未指定标题内容时使用的默认标题。</summary>
    public object DefaultHeader
    {
        get => GetValue(DefaultHeaderProperty);
        set => SetValue(DefaultHeaderProperty, value);
    }

    public static readonly DependencyProperty DefaultHeaderProperty =
        DependencyProperty.Register("DefaultHeader", typeof(object), typeof(NavigationViewHeaderBehavior), new PropertyMetadata(null, (d, e) => _current!.UpdateHeader()));

    /// <summary>读取页面的标题显示模式。</summary>
    /// <param name="item">目标页面。</param>
    /// <returns>页面配置的标题显示模式。</returns>
    public static NavigationViewHeaderMode GetHeaderMode(Page item) => (NavigationViewHeaderMode)item.GetValue(HeaderModeProperty);

    /// <summary>设置页面的标题显示模式。</summary>
    /// <param name="item">目标页面。</param>
    /// <param name="value">标题显示模式。</param>
    public static void SetHeaderMode(Page item, NavigationViewHeaderMode value) => item.SetValue(HeaderModeProperty, value);

    // 注意：这里注册的字段类型是 bool，但实际存储的是 NavigationViewHeaderMode 枚举值
    public static readonly DependencyProperty HeaderModeProperty =
        DependencyProperty.RegisterAttached("HeaderMode", typeof(bool), typeof(NavigationViewHeaderBehavior), new PropertyMetadata(NavigationViewHeaderMode.Always, (d, e) => _current!.UpdateHeader()));

    /// <summary>读取页面自定义的标题内容。</summary>
    /// <param name="item">目标页面。</param>
    /// <returns>作为标题使用的对象，未设置时为 <see langword="null"/>。</returns>
    public static object GetHeaderContext(Page item) => item.GetValue(HeaderContextProperty);

    /// <summary>设置页面自定义的标题内容。</summary>
    /// <param name="item">目标页面。</param>
    /// <param name="value">作为标题使用的对象。</param>
    public static void SetHeaderContext(Page item, object value) => item.SetValue(HeaderContextProperty, value);

    public static readonly DependencyProperty HeaderContextProperty =
        DependencyProperty.RegisterAttached("HeaderContext", typeof(object), typeof(NavigationViewHeaderBehavior), new PropertyMetadata(null, (d, e) => _current!.UpdateHeader()));

    /// <summary>读取页面自定义的标题模板。</summary>
    /// <param name="item">目标页面。</param>
    /// <returns>页面的标题模板，未设置时为 <see langword="null"/>。</returns>
    public static DataTemplate GetHeaderTemplate(Page item) => (DataTemplate)item.GetValue(HeaderTemplateProperty);

    /// <summary>设置页面自定义的标题模板。</summary>
    /// <param name="item">目标页面。</param>
    /// <param name="value">标题模板。</param>
    public static void SetHeaderTemplate(Page item, DataTemplate value) => item.SetValue(HeaderTemplateProperty, value);

    public static readonly DependencyProperty HeaderTemplateProperty =
        DependencyProperty.RegisterAttached("HeaderTemplate", typeof(DataTemplate), typeof(NavigationViewHeaderBehavior), new PropertyMetadata(null, (d, e) => _current!.UpdateHeaderTemplate()));

    /// <summary>订阅导航事件，并记录当前行为实例。</summary>
    protected override void OnAttached()
    {
        base.OnAttached();

        NavigationService.Navigated += OnNavigated;

        _current = this;
    }

    /// <summary>取消订阅导航事件，避免行为被移除后仍收到通知。</summary>
    protected override void OnDetaching()
    {
        base.OnDetaching();

        NavigationService.Navigated -= OnNavigated;
    }

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        if (sender is Frame frame && frame.Content is Page page)
        {
            _currentPage = page;

            UpdateHeader();
            UpdateHeaderTemplate();
        }
    }

    /// <summary>
    /// 根据当前页面的 <c>HeaderMode</c> 与 <c>HeaderContext</c> 更新导航视图的标题。
    /// </summary>
    private void UpdateHeader()
    {
        if (_currentPage != null)
        {
            var headerMode = GetHeaderMode(_currentPage);
            if (headerMode == NavigationViewHeaderMode.Never)
            {
                // 页面要求隐藏标题：清空标题内容并关闭常驻显示
                AssociatedObject.Header = null;
                AssociatedObject.AlwaysShowHeader = false;
            }
            else
            {
                var headerFromPage = GetHeaderContext(_currentPage);
                if (headerFromPage != null)
                {
                    AssociatedObject.Header = headerFromPage;
                }
                else
                {
                    // 页面未提供标题时回退到默认标题
                    AssociatedObject.Header = DefaultHeader;
                }

                // 只有 Always 模式才让标题常驻，其余模式随内容滚动收起
                if (headerMode == NavigationViewHeaderMode.Always)
                {
                    AssociatedObject.AlwaysShowHeader = true;
                }
                else
                {
                    AssociatedObject.AlwaysShowHeader = false;
                }
            }
        }
    }

    /// <summary>
    /// 使用当前页面的 <c>HeaderTemplate</c>，未设置时回退到 <see cref="DefaultHeaderTemplate"/>。
    /// </summary>
    private void UpdateHeaderTemplate()
    {
        if (_currentPage != null)
        {
            var headerTemplate = GetHeaderTemplate(_currentPage);
            AssociatedObject.HeaderTemplate = headerTemplate ?? DefaultHeaderTemplate;
        }
    }
}