using CommunityToolkit.Mvvm.ComponentModel;
using JASM.ModManager.Core.Helpers;

namespace JASM.ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

public partial class CharacterDetailsViewModel
{
    /// <summary>
    /// 获取或设置模组搜索文本。
    /// </summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>
    /// 按查询文本过滤模组列表；查询为空时恢复完整列表并自动选中首个模组。
    /// </summary>
    /// <param name="queryText">搜索文本。</param>
    public void SearchMods(string queryText)
    {
        queryText = queryText.Trim();

        if (queryText.IsNullOrEmpty())
        {
            ModGridVM.ResetModView();
            AutoSelectFirstMod();
            return;
        }

        var foundMods = ModGridVM.SearchFilterMods(queryText);

        // 无匹配结果时清空选择，避免操作到已隐藏的模组
        if (foundMods.Length == 0)
            ModGridVM.ClearSelection();
    }
}