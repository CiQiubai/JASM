using GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.Views.CharacterManager;

/// <summary>
/// 创建角色页面，用于新建自定义角色。
/// </summary>
public sealed partial class CreateCharacterPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的创建角色视图模型。
    /// </summary>
    [Inject]
    public partial CreateCharacterViewModel ViewModel { get; }

    /// <summary>
    /// 初始化页面组件。
    /// </summary>
    public CreateCharacterPage()
    {
        this.InitializeComponent();
    }
}