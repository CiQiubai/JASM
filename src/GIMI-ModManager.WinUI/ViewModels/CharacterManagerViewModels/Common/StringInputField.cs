using CommunityToolkit.Mvvm.ComponentModel;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterManagerViewModels;

/// <summary>
/// 字符串类型的输入字段，在通用输入字段基础上增加占位提示文本。
/// </summary>
/// <param name="value">字段的初始值。</param>
public sealed partial class StringInputField(string value) : InputField<string>(value)
{
    /// <summary>
    /// 获取或设置输入框为空时显示的占位提示文本。
    /// </summary>
    [ObservableProperty]
    public partial string PlaceHolderText { get; set; } = string.Empty;
}