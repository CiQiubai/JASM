using GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace GIMI_ModManager.WinUI.Views.CharacterManager;

/// <summary>
/// 输入控件包装器，为输入控件附加帮助按钮与校验结果列表。
/// </summary>
public sealed partial class InputWrapper : UserControl
{
    /// <summary>
    /// 初始化控件组件。
    /// </summary>
    public InputWrapper()
    {
        InitializeComponent();
    }


    /// <summary>
    /// 标识 <see cref="HelpInfo"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty HelpInfoProperty = DependencyProperty.Register(nameof(HelpInfo), typeof(FrameworkElement),
        typeof(InputWrapper), new PropertyMetadata(null));

    /// <summary>
    /// 标识 <see cref="Input"/> 依赖属性。
    /// </summary>
    public static readonly DependencyProperty InputProperty = DependencyProperty.Register(nameof(Input), typeof(FrameworkElement),
        typeof(InputWrapper), new PropertyMetadata(null));

    /// <summary>
    /// 被包装的输入控件。
    /// </summary>
    public FrameworkElement Input
    {
        get => (FrameworkElement)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    /// <summary>
    /// 帮助信息内容；设置后显示帮助按钮。
    /// </summary>
    public FrameworkElement? HelpInfo
    {
        get => (FrameworkElement?)GetValue(HelpInfoProperty);
        set
        {
            if (value != null)
            {
                HelpButton.Visibility = Visibility.Visible;
            }

            SetValue(HelpInfoProperty, value);
        }
    }


    /// <summary>
    /// 标识 <see cref="InputField"/> 依赖属性，默认使用空操作字段。
    /// </summary>
    public static readonly DependencyProperty InputFieldProperty = DependencyProperty.Register(
        nameof(InputField), typeof(BaseInputField), typeof(InputWrapper), new PropertyMetadata(new NoOpField()));

    /// <summary>
    /// 输入字段模型；设置后将其校验结果集合绑定到列表视图。
    /// </summary>
    public BaseInputField InputField
    {
        get { return (BaseInputField)GetValue(InputFieldProperty); }
        set
        {
            if (value != null!)
            {
                // 单向绑定校验结果集合，由字段模型负责更新
                var binding = new Binding
                {
                    Source = value,
                    Path = new PropertyPath(nameof(BaseInputField.ValidationResults)),
                    Mode = BindingMode.OneWay
                };

                ValidationResultsListView.SetBinding(ItemsControl.ItemsSourceProperty, binding);
            }

            SetValue(InputFieldProperty, value);
        }
    }
}