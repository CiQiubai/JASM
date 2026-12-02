namespace GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

public partial class CharacterDetailsViewModel
{
    /// <summary>
    /// 当视图模型开始初始化时触发。
    /// </summary>
    public event EventHandler? OnInitializingStarted;

    /// <summary>
    /// 当角色或可改装对象数据加载完成时触发。
    /// </summary>
    public event EventHandler? OnModObjectLoaded;

    /// <summary>
    /// 当模组列表加载完成时触发。
    /// </summary>
    public event EventHandler? OnModsLoaded;

    /// <summary>
    /// 当视图模型初始化全部结束时触发。
    /// </summary>
    public event EventHandler? OnInitializingFinished;
}