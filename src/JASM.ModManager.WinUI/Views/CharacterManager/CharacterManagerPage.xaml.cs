using JASM.ModManager.WinUI.ViewModels;
using JASM.ModManager.WinUI.Views.CharacterManager;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 角色管理页面，左侧选择角色，右侧嵌入编辑或新建角色页面。
/// </summary>
public sealed partial class CharacterManagerPage : Page
{
    /// <summary>
    /// 由依赖注入容器提供的角色管理视图模型。
    /// </summary>
    [Inject]
    public partial CharacterManagerViewModel ViewModel { get; set; }

    /// <summary>
    /// 初始化页面组件，订阅选择事件并在加载后聚焦搜索框。
    /// </summary>
    public CharacterManagerPage()
    {
        InitializeComponent();
        ViewModel.SetSelection += CharacterSelected;
        Loaded += (sender, args) => CharacterSearchBox.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// 根据选择结果在右侧框架中导航到编辑页、新建页，或清空内容。
    /// </summary>
    private void CharacterSelected(object? sender, CharacterManagerViewModel.SetSelectionArgs e)
    {
        if (e.Character is not null)
            EditFrame.Navigate(typeof(EditCharacterPage), e.Character.InternalName.Id);
        else if (e.NewCharacter)
            EditFrame.Navigate(typeof(CreateCharacterPage));
        else
            EditFrame.Content = null;
    }

    /// <summary>
    /// 仅在用户手动输入时更新角色搜索建议。
    /// </summary>
    private void CharacterSearchBox_OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            ViewModel.OnSearchTextChanged(sender.Text);
    }

    /// <summary>
    /// 提交搜索时选中对应角色。
    /// </summary>
    private void CharacterSearchBox_OnQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        ViewModel.SelectCharacterCommand.Execute(args.ChosenSuggestion);
    }

    /// <summary>
    /// 建议项选中时的处理入口，目前无需额外处理。
    /// </summary>
    private void CharacterSearchBox_OnSuggestionChosen(AutoSuggestBox sender,
        AutoSuggestBoxSuggestionChosenEventArgs args)
    {
    }

    /// <summary>
    /// Ctrl+F 快捷键被触发时聚焦角色搜索框。
    /// </summary>
    private void CharacterSearchBox_Ctrl_F(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        CharacterSearchBox.Focus(FocusState.Keyboard);
    }
}