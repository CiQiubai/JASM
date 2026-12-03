using CommunityToolkit.Mvvm.Input;

namespace JASM.ModManager.WinUI.ViewModels.CharactersViewModels;

/// <summary>
/// 模组预设列表中的单个条目，包含预设名称与用于应用预设的命令。
/// </summary>
public class ModPresetEntryVm
{
    /// <summary>
    /// 获取或设置预设名称。
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// 获取或设置应用该预设的异步命令。
    /// </summary>
    public IAsyncRelayCommand ApplyPresetCommand { get; set; }

    /// <summary>
    /// 初始化预设条目。
    /// </summary>
    /// <param name="name">预设名称。</param>
    /// <param name="applyPresetCommand">应用该预设的异步命令。</param>
    public ModPresetEntryVm(string name, IAsyncRelayCommand applyPresetCommand)
    {
        Name = name;
        ApplyPresetCommand = applyPresetCommand;
    }
}