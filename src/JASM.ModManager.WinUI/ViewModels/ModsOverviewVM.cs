using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.GamesService.Models;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services.CommandService;
using JASM.ModManager.Core.Services.CommandService.Models;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Contracts.ViewModels;
using JASM.ModManager.WinUI.Helpers;
using JASM.ModManager.WinUI.Models;
using JASM.ModManager.WinUI.Services;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using Windows.System;
using ScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;

namespace JASM.ModManager.WinUI.ViewModels;

/// <summary>
/// “Mods Overview”页面视图模型：以“分类 - 可修改对象 - Mod”三级树展示全部已安装 Mod，
/// 支持搜索过滤、展开/折叠、跳转到指定节点、保存页面状态以及执行命令。
/// </summary>
public partial class ModsOverviewVM : ObservableRecipient, INavigationAware
{
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<ModsOverviewVM> Logger { get; set; }
    /// <summary>Mod 管理服务，用于获取各对象的 Mod 列表与文件夹路径。</summary>
    [Inject]
    public partial ISkinManagerService SkinManagerService { get; set; }
    /// <summary>游戏数据服务，用于获取分类与可修改对象。</summary>
    [Inject]
    public partial IGameService GameService { get; set; }
    /// <summary>应用路径提供器。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }
    /// <summary>自定义命令服务。</summary>
    [Inject]
    public partial CommandService CommandService { get; set; }
    /// <summary>命令处理器服务，用于执行带特殊变量的命令。</summary>
    [Inject]
    public partial CommandHandlerService CommandHandlerService { get; set; }
    /// <summary>通知管理器。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>导航服务。</summary>
    [Inject]
    public partial INavigationService NavigationService { get; set; }

    /// <summary>页面静态状态，用于返回页面时恢复搜索文本、滚动位置与节点展开状态。</summary>
    public static ModOverviewPageState PageState { get; } = new();
    /// <summary>表示视图模型初始化完成的任务；结果 true 表示需要恢复滚动位置。</summary>
    public TaskCompletionSource<bool> ViewModelLoading { get; } = new();

    /// <summary>顶层分类节点集合。</summary>
    public ObservableCollection<CategoryNode> Categories { get; } = new();

    /// <summary>可用于当前页面的自定义命令列表。</summary>
    public ObservableCollection<ModOverviewCommandVM> CommandDefinitions { get; } = new();

    /// <summary>当前搜索文本。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;
    /// <summary>需要滚动定位到的节点；为空表示不需要定位。</summary>
    public BaseNode? GoToNode { get; private set; }

    /// <summary>命令执行时传入的目标路径（即当前选中 Mod 的文件夹）。</summary>
    [ObservableProperty]
    public partial string TargetPath { get; set; } = string.Empty;

    /// <summary>
    /// 导航到本页面时加载数据与命令，并根据传入的内部名称展开并定位到对应节点。
    /// </summary>
    /// <param name="parameter">可选的 <see cref="InternalName"/>，用于定位到特定分类/对象/Mod。</param>
    public async Task OnNavigatedToAsync(object parameter)
    {
        await Refresh();
        await LoadCommands();

        var goToId = default(InternalName);

        if (parameter is InternalName internalName)
        {
            goToId = internalName;
        }


        if (goToId is not null && GetAllNodes().FirstOrDefault(n => n.Id == goToId) is { } node)
        {
            // 定位到 Mod 时，需同时展开其所属对象与分类
            if (node is ModModelNode modModelNode)
            {
                var moddableObjectNode = modModelNode.ParentModdableObject;
                var categoryNode = moddableObjectNode.ParentCategory;

                categoryNode.IsExpanded = true;
                moddableObjectNode.IsExpanded = true;
                GoToNode = modModelNode;
            }
            // 定位到对象时，只需展开其所属分类
            else if (node is ModdableObjectNode moddableObjectNode)
            {
                var categoryNode = moddableObjectNode.ParentCategory;

                categoryNode.IsExpanded = true;
                moddableObjectNode.IsExpanded = true;
                GoToNode = moddableObjectNode;
            }
            else if (node is CategoryNode categoryNode)
            {
                categoryNode.IsExpanded = true;
            }


            ViewModelLoading.SetResult(false);
        }
        else
        {
            ViewModelLoading.SetResult(true);
        }
    }

    /// <summary>
    /// 从静态页面状态恢复搜索文本、节点展开/可见状态与滚动位置。
    /// </summary>
    /// <param name="scrollViewer">页面的滚动视图；为 null 时跳过滚动位置恢复。</param>
    public async Task RestoreState(ScrollViewer? scrollViewer)
    {
        SearchTextChangedHandler(PageState.SearchText);

        foreach (var node in GetAllNodes())
        {
            if (!PageState.NodesState.TryGetValue(node.Id, out var stateNode))
                continue;


            node.IsExpanded = stateNode.IsExpanded;
            node.IsVisible = stateNode.IsVisible;
        }

        if (scrollViewer is not null)
        {
            // 等 UI 完成布局后再设置滚动位置，否则会被重置
            await Task.Delay(200);
            scrollViewer.ChangeView(null, PageState.ScrollPosition, null);
        }
    }

    /// <summary>离开页面时保存搜索文本与所有节点状态，供下次进入时恢复。</summary>
    public void OnNavigatedFrom()
    {
        PageState.SearchText = SearchText;

        PageState.NodesState = GetAllNodes().ToDictionary(node => node.Id, node => node);
    }

    // 只加载包含 TargetPath 特殊变量的命令，供 Mod 右键菜单使用
    private async Task LoadCommands()
    {
        var commandDefinitions =
            await CommandHandlerService.GetCommandsThatContainSpecialVariablesAsync(SpecialVariables.TargetPath);
        CommandDefinitions.Clear();

        foreach (var commandDefinition in commandDefinitions)
        {
            CommandDefinitions.Add(new ModOverviewCommandVM(commandDefinition, PathProvider.RootDirectory)
            {
                RunCommand = RunCommandCommand,
                OpenFolder = OpenFolderCommand
            });
        }
    }

    /// <summary>以当前 <see cref="TargetPath"/> 作为目标路径执行选中的命令。</summary>
    [RelayCommand]
    private async Task RunCommandAsync(ModOverviewCommandVM? commandDefinitionVM)
    {
        if (commandDefinitionVM is null || TargetPath.IsNullOrEmpty())
            return;


        var result = await Task.Run(async () => await CommandHandlerService.RunCommandAsync(commandDefinitionVM.Id,
            SpecialVariablesInput.CreateWithTargetPath(TargetPath)).ConfigureAwait(false));

        if (result.HasNotification)
            NotificationManager.ShowNotification(result.Notification);
    }

    /// <summary>在资源管理器中打开当前目标路径对应的文件夹。</summary>
    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (TargetPath.IsNullOrEmpty() || !Directory.Exists(TargetPath))
            return;
        await Launcher.LaunchFolderPathAsync(TargetPath);
    }

    /// <summary>
    /// 一键折叠或展开所有可见节点。
    /// </summary>
    /// <param name="option">为 "Close" 时折叠，其他值展开。</param>
    [RelayCommand]
    private async Task CloseOpenAll(string? option)
    {
        // 先清空再重新添加分类，强制 TreeView 重新渲染以应用展开状态
        var categories = Categories.ToArray();
        Categories.Clear();
        await Task.Delay(100);

        if (option == "Close")
        {
            // 逆序处理，先折叠子节点再折叠父节点
            foreach (var baseNode in GetAllNodes(categories).Where(n => n is { IsVisible: true, IsExpanded: true })
                         .Reverse())
            {
                baseNode.IsExpanded = false;
            }
        }
        else
        {
            foreach (var baseNode in GetAllNodes(categories).Where(n => n is { IsVisible: true, IsExpanded: false }))
            {
                baseNode.IsExpanded = true;
            }
        }

        Categories.AddRange(categories);
    }

    // 每个 Mod 都需要读取一次设置文件，限制并发度以避免同时打开过多文件句柄
    private const int MaxSettingsReadConcurrency = 8;

    // 重建整棵树；只保留至少有一个 Mod 的可修改对象
    private async Task Refresh()
    {
        Categories.Clear();

        var categories = GameService.GetCategories();

        // 逐 Mod 读取设置属于磁盘 I/O，整棵树的构建都放到后台线程完成，
        // 只有最后的集合挂载回到 UI 线程，避免长时间占用 UI 线程。
        var categoryNodes = await Task.Run(async () =>
        {
            var builtCategoryNodes = new List<CategoryNode>(categories.Count);

            foreach (var category in categories)
            {
                var modObjects = GameService.GetModdableObjects(category);
                var categoryNode = new CategoryNode(category,
                    SkinManagerService.GetCategoryFolderPath(category.InternalName).FullName);

                foreach (var moddableObject in modObjects)
                {
                    var modList = SkinManagerService.GetCharacterModList(moddableObject);
                    var moddableObjectNode =
                        new ModdableObjectNode(moddableObject, modList.AbsModsFolderPath, categoryNode);

                    var skinEntries = modList.Mods.ToArray();
                    var mods = new ModModel[skinEntries.Length];

                    await Parallel.ForEachAsync(
                        Enumerable.Range(0, skinEntries.Length),
                        new ParallelOptions { MaxDegreeOfParallelism = MaxSettingsReadConcurrency },
                        async (index, _) =>
                        {
                            var skinEntry = skinEntries[index];
                            var modModel = ModModel.FromMod(skinEntry);

                            var mod = skinEntry.Mod;

                            // 优先使用已缓存的设置，否则尝试从磁盘读取
                            var skinSettings = mod.Settings.TryGetSettings(out var settings)
                                ? settings
                                : await mod.Settings.TryReadSettingsAsync().ConfigureAwait(false);

                            if (skinSettings is not null)
                                modModel.WithModSettings(skinSettings);

                            mods[index] = modModel;
                        }).ConfigureAwait(false);

                    // 按添加时间倒序，新安装的 Mod 排在前面
                    foreach (var modModel in mods.OrderByDescending(mod => mod.DateAdded))
                        moddableObjectNode.Mods.Add(new ModModelNode(modModel, moddableObjectNode));


                    if (moddableObjectNode.Mods.Count > 0)
                        categoryNode.ModdableObjects.Add(moddableObjectNode);
                }

                builtCategoryNodes.Add(categoryNode);
            }

            return builtCategoryNodes;
        });

        Categories.AddRange(categoryNodes);
    }


    /// <summary>
    /// 根据搜索文本过滤树节点：先匹配 Mod 名称，再将结果向上冒泡到所属对象与分类。
    /// 搜索文本为空时重置所有节点的可见与展开状态。
    /// </summary>
    /// <param name="text">新的搜索文本，可为 null。</param>
    public void SearchTextChangedHandler(string? text)
    {
        SearchText = (text ?? string.Empty).Trim();

        if (SearchText.IsNullOrEmpty())
        {
            // 清空搜索时全部显示，并折叠所有层级
            foreach (var category in Categories)
            {
                category.IsVisible = true;
                category.IsExpanded = false;

                foreach (var moddableObject in category.ModdableObjects)
                {
                    moddableObject.IsVisible = true;
                    moddableObject.IsExpanded = false;

                    foreach (var mod in moddableObject.Mods)
                    {
                        mod.IsVisible = true;
                    }
                }
            }

            return;
        }

        foreach (var category in Categories)
        {
            foreach (var moddableObject in category.ModdableObjects)
            {
                foreach (var mod in moddableObject.Mods)
                {
                    var isMatch = mod.Mod.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);

                    mod.IsVisible = isMatch;
                }

                // 任一子 Mod 命中则显示并展开其父对象
                var modChildMatch = moddableObject.Mods.Any(mod => mod.IsVisible);
                moddableObject.IsVisible = modChildMatch;
                moddableObject.IsExpanded = modChildMatch;
            }

            // 任一子对象命中则显示并展开其父分类
            var modObjectMatch = category.ModdableObjects.Any(mod => mod.IsVisible);
            category.IsVisible = modObjectMatch;
            category.IsExpanded = modObjectMatch;
        }
    }


    // 深度优先枚举整棵树的节点，按“分类 -> 对象 -> Mod”顺序
    private IEnumerable<BaseNode> GetAllNodes(IEnumerable<CategoryNode>? categoryNodes = null)
    {
        foreach (var categoryNode in categoryNodes ?? Categories)
        {
            yield return categoryNode;

            foreach (var moddableObjectNode in categoryNode.ModdableObjects)
            {
                yield return moddableObjectNode;

                foreach (var modModelNode in moddableObjectNode.Mods)
                {
                    yield return modModelNode;
                }
            }
        }
    }

    /// <summary>导航到指定可修改对象（角色/武器等）的详情页。</summary>
    [RelayCommand]
    private void GoToCharacter(object? characterObj)
    {
        if (characterObj is not IModdableObject character)
        {
            return;
        }

        NavigationService.NavigateToCharacterDetails(character.InternalName);
    }
}

/// <summary>页面中一个自定义命令的视图模型，供右键菜单/命令列表使用。</summary>
public partial class ModOverviewCommandVM : ObservableObject
{
    /// <summary>
    /// 根据命令定义创建视图模型，并计算完整命令行与工作目录。
    /// </summary>
    /// <param name="commandDefinition">命令定义。</param>
    /// <param name="jasmRootDirectory">未指定工作目录时使用的默认目录。</param>
    public ModOverviewCommandVM(CommandDefinition commandDefinition, string jasmRootDirectory)
    {
        Id = commandDefinition.Id;
        DisplayName = commandDefinition.CommandDisplayName;

        var (fullCommand, workingDirectory) = commandDefinition.GetFullCommand(null);
        FullCommand = fullCommand;
        WorkingDirectory = workingDirectory ?? jasmRootDirectory;
    }

    /// <summary>命令 Id。</summary>
    public Guid Id { get; set; }
    /// <summary>命令显示名称。</summary>
    public string DisplayName { get; set; }

    /// <summary>展开后的完整命令行。</summary>
    public string FullCommand { get; set; }

    /// <summary>命令的工作目录。</summary>
    public string WorkingDirectory { get; set; }

    /// <summary>执行命令的异步命令。</summary>
    public required IAsyncRelayCommand RunCommand { get; init; }

    /// <summary>打开工作目录的异步命令。</summary>
    public required IAsyncRelayCommand OpenFolder { get; init; }

    /// <summary>传给命令的目标路径。</summary>
    [ObservableProperty]
    public partial string TargetPath { get; set; } = string.Empty;
}

/// <summary>树节点的基类，保存节点标识与可见/展开状态。</summary>
public partial class BaseNode : ObservableObject
{
    /// <summary>节点唯一标识（分类/对象使用内部名称，Mod 节点使用 Mod Id）。</summary>
    public string Id { get; }

    /// <summary>节点是否可见（搜索结果过滤）。</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;
    /// <summary>节点是否展开。</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>使用节点标识创建节点。</summary>
    public BaseNode(string id)
    {
        Id = id;
    }
}

/// <summary>表示可包含子节点的树节点。</summary>
/// <typeparam name="T">子节点类型。</typeparam>
public interface IHasChildItems<out T> where T : BaseNode
{
    /// <summary>子节点集合。</summary>
    public IEnumerable<T> ChildItems { get; }
}

/// <summary>分类节点（如“角色”“武器”）。</summary>
public partial class CategoryNode : BaseNode, IHasChildItems<ModdableObjectNode>
{
    /// <summary>分类的显示名称（复数形式）。</summary>
    public string DisplayName { get; init; }

    /// <summary>该分类下的可修改对象节点。</summary>
    public ObservableCollection<ModdableObjectNode> ModdableObjects { get; } = new();
    /// <summary>子节点集合。</summary>
    public IEnumerable<ModdableObjectNode> ChildItems => ModdableObjects;

    /// <summary>该分类对应的磁盘文件夹路径。</summary>
    public string FolderPath { get; }

    /// <summary>根据游戏分类与文件夹路径创建分类节点。</summary>
    public CategoryNode(ICategory category, string folderPath) : base(category.InternalName)
    {
        DisplayName = category.DisplayNamePlural;
        FolderPath = folderPath;
    }
}

/// <summary>可修改对象（角色、武器等）节点。</summary>
public partial class ModdableObjectNode : BaseNode, IHasChildItems<ModModelNode>
{
    /// <summary>对应的可修改对象。</summary>
    [ObservableProperty]
    public partial IModdableObject ModdableObject { get; set; }
    /// <summary>图片处理服务，用于提供占位图。</summary>
    [Inject]
    public partial ImageHandlerService ImageHandlerService { get; set; }

    private Uri? _imagePath;

    /// <summary>对象头像；未设置时回退到占位图。</summary>
    public Uri ImagePath
    {
        get => _imagePath ??= ImageHandlerService.PlaceholderImageUri;
        private set => _imagePath = value;
    }

    /// <summary>所属分类节点。</summary>
    public CategoryNode ParentCategory { get; }
    /// <summary>该对象下的 Mod 节点。</summary>
    public ObservableCollection<ModModelNode> Mods { get; } = new();

    /// <summary>子节点集合。</summary>
    public IEnumerable<ModModelNode> ChildItems => Mods;

    /// <summary>该对象的 Mod 文件夹路径。</summary>
    public string FolderPath { get; }

    /// <summary>根据可修改对象、文件夹路径与父分类创建节点。</summary>
    public ModdableObjectNode(IModdableObject moddableObject, string folderPath, CategoryNode parentCategory) : base(
        moddableObject.InternalName)
    {
        FolderPath = folderPath;
        ParentCategory = parentCategory;
        ModdableObject = moddableObject;

        // 仅当对象支持图片且已配置图片时才覆盖占位图
        if (moddableObject is IImageSupport { ImageUri: not null } imageSupport)
            ImagePath = imageSupport.ImageUri;
    }
}

/// <summary>单个 Mod 的叶节点。</summary>
public partial class ModModelNode : BaseNode
{
    /// <summary>Mod 数据模型。</summary>
    public ModModel Mod { get; }

    /// <summary>所属的可修改对象节点。</summary>
    public ModdableObjectNode ParentModdableObject { get; }

    /// <summary>使用 Mod 模型与父节点创建叶节点，节点 Id 为 Mod Id。</summary>
    public ModModelNode(ModModel mod, ModdableObjectNode parentModdableObject) : base(mod.Id.ToString())
    {
        Mod = mod;
        ParentModdableObject = parentModdableObject;
    }
}

/// <summary>页面状态快照，用于返回页面时恢复搜索文本、滚动位置与节点展开状态。</summary>
public class ModOverviewPageState : EventArgs
{
    /// <summary>搜索文本。</summary>
    public string SearchText { get; set; } = string.Empty;
    /// <summary>滚动视图的垂直偏移量。</summary>
    public double ScrollPosition { get; set; }
    /// <summary>以节点 Id 为键的节点状态字典。</summary>
    public Dictionary<string, BaseNode> NodesState { get; set; } = new();
}