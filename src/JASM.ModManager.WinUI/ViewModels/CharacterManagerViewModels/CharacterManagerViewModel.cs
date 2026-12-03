using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Services;
using System.Collections.ObjectModel;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// 角色管理页面的视图模型，提供角色搜索、选中以及新建角色的入口。
/// </summary>
public partial class CharacterManagerViewModel : ObservableRecipient, INavigationAware
{
    /// <summary>
    /// 获取或设置游戏服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IGameService GameService { get; set; }

    /// <summary>
    /// 获取或设置图片处理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial ImageHandlerService ImageHandlerService { get; set; }

    /// <summary>
    /// 获取或设置当前选中的角色。
    /// </summary>
    [ObservableProperty]
    public partial ICharacter? SelectedCharacter { get; set; }

    /// <summary>
    /// 获取或设置搜索框文本。
    /// </summary>
    [ObservableProperty]
    public partial string SearchBoxText { get; set; }

    private List<ICharacter> _characters = new();

    // 静态字段用于在页面间导航后恢复上次选中的角色
    private static InternalName? _lastSelectedCharacter;

    /// <summary>
    /// 获取搜索建议列表。
    /// </summary>
    public ObservableCollection<CharacterSearchResult> Suggestions { get; } = new();

    /// <summary>
    /// 请求宿主页面设置选中项时触发。
    /// </summary>
    public event EventHandler<SetSelectionArgs>? SetSelection;

    private void SetCharacter(ICharacter character)
    {
        SelectedCharacter = character;

        SetSelection?.Invoke(this, new SetSelectionArgs(character));
        _lastSelectedCharacter = character.InternalName;
    }

    private void ResetCharacter()
    {
        SetSelection?.Invoke(this, new SetSelectionArgs(null));
        _lastSelectedCharacter = null;
    }

    /// <summary>
    /// 选中指定的搜索结果对应角色；未找到时清空搜索状态。
    /// </summary>
    /// <param name="selectedCharacter">选中的搜索结果。</param>
    [RelayCommand]
    private void SelectCharacter(CharacterSearchResult? selectedCharacter)
    {
        if (selectedCharacter is null)
        {
            return;
        }

        var character = _characters.FirstOrDefault(c => c.InternalNameEquals(selectedCharacter.InternalName));

        if (character is null)
        {
            OnSearchTextChanged("");
            return;
        }

        ResetCharacter();
        SetCharacter(character);
        Suggestions.Clear();
    }


    /// <summary>
    /// 打开新建角色表单，并清空当前选择与搜索状态。
    /// </summary>
    [RelayCommand]
    private void OpenCreateCharacterForm()
    {
        ResetCharacter();
        Suggestions.Clear();
        _lastSelectedCharacter = null;
        SearchBoxText = string.Empty;
        SetSelection?.Invoke(this, new SetSelectionArgs(true));
    }

    /// <summary>
    /// 导航到本页面时加载角色列表，并按导航参数或上次选择恢复选中角色。
    /// </summary>
    /// <param name="parameter">导航参数，可为内部名称、字符串或角色对象。</param>
    public Task OnNavigatedToAsync(object parameter)
    {
        _characters = GameService.GetCharacters().Concat(GameService.GetDisabledCharacters()).ToList();

        ICharacter? character = null;
        var internalName = (parameter as InternalName)?.Id ?? parameter as string ?? (parameter as ICharacter)?.InternalName.Id;
        if (!internalName.IsNullOrEmpty())
        {
            character = _characters.FirstOrDefault(c => c.InternalNameEquals(internalName));
            if (character is not null)
            {
                SetCharacter(character);
                return Task.CompletedTask;
            }
        }


        if (_lastSelectedCharacter is null)
            return Task.CompletedTask;
        character = _characters.FirstOrDefault(c => c.InternalNameEquals(_lastSelectedCharacter));
        if (character is null)
            return Task.CompletedTask;
        SetCharacter(character);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 离开本页面时调用。当前无额外处理。
    /// </summary>
    public void OnNavigatedFrom()
    {
    }

    /// <summary>
    /// 根据搜索文本查询角色并生成建议列表；无匹配时显示占位提示项。
    /// </summary>
    /// <param name="query">搜索文本。</param>
    public void OnSearchTextChanged(string query)
    {
        Suggestions.Clear();
        if (string.IsNullOrWhiteSpace(query))
        {
            ResetCharacter();
            return;
        }


        var suitableCharacters = GameService.QueryCharacters(query, minScore: 100, includeDisabledCharacters: true)
            .OrderByDescending(kv => kv.Value)
            .ToArray();

        if (suitableCharacters.Length == 0)
        {
            Suggestions.Add(new CharacterSearchResult
            {
                Name = "No results found",
                ImagePath = ImageHandlerService.PlaceholderImagePath
            });
            return;
        }

        foreach (var character in suitableCharacters.Select(kv => kv.Key))
            Suggestions.Add(CharacterSearchResult.FromCharacter(character, ImageHandlerService.PlaceholderImagePath));
    }


    /// <summary>
    /// 设置选中项事件的数据参数，可表示选中某个角色或切换到新建角色模式。
    /// </summary>
    public class SetSelectionArgs : EventArgs
    {
        /// <summary>
        /// 获取要选中的角色；为空表示未选中角色。
        /// </summary>
        public INameable? Character { get; }

        /// <summary>
        /// 获取是否进入新建角色模式。
        /// </summary>
        public bool NewCharacter { get; }

        /// <summary>
        /// 初始化表示选中角色的参数。
        /// </summary>
        /// <param name="character">要选中的角色。</param>
        public SetSelectionArgs(INameable? character)
        {
            Character = character;
        }

        /// <summary>
        /// 初始化表示新建角色模式的参数。
        /// </summary>
        /// <param name="newCharacter">是否进入新建角色模式。</param>
        public SetSelectionArgs(bool newCharacter)
        {
            NewCharacter = newCharacter;
        }
    }
}

/// <summary>
/// 角色搜索结果条目，用于搜索建议列表显示。
/// </summary>
public class CharacterSearchResult
{
    /// <summary>
    /// 获取或设置角色内部名称。
    /// </summary>
    public string InternalName { get; init; } = string.Empty;

    /// <summary>
    /// 获取或设置角色显示名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置角色图片路径。
    /// </summary>
    public string ImagePath { get; set; } = string.Empty;

    /// <summary>
    /// 从角色对象创建搜索结果条目。
    /// </summary>
    /// <param name="character">源角色。</param>
    /// <param name="placeHolderImage">角色无图片时使用的占位图路径。</param>
    /// <returns>对应的搜索结果条目。</returns>
    public static CharacterSearchResult FromCharacter(ICharacter character, string placeHolderImage)
    {
        return new CharacterSearchResult
        {
            InternalName = character.InternalName,
            Name = character.DisplayName,
            ImagePath = character.ImageUri?.ToString() ?? placeHolderImage
        };
    }

    public override string ToString()
    {
        return Name;
    }
}