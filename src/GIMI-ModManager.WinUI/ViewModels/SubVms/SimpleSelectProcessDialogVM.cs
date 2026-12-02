using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.GamesService;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.CommandService.Models;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Validators;
using GIMI_ModManager.WinUI.Views.Settings;
using Microsoft.UI.Xaml.Controls;

namespace GIMI_ModManager.WinUI.ViewModels.SubVms;

/// <summary>
/// 简单进程选择对话框的视图模型，用于选择并启动游戏或模型导入器进程。
/// </summary>
public partial class SimpleSelectProcessDialogVM : ObservableObject
{
    /// <summary>
    /// 获取或设置原神进程管理器（依赖注入）。
    /// </summary>
    [Inject]
    public partial GenshinProcessManager GenshinProcessManager { get; set; }

    /// <summary>
    /// 获取或设置 3DMigoto 进程管理器（依赖注入）。
    /// </summary>
    [Inject]
    public partial ThreeDMigtoProcessManager ThreeDMigtoProcessManager { get; set; }

    /// <summary>
    /// 获取或设置窗口管理服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    /// <summary>
    /// 获取或设置命令服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial CommandService CommandService { get; set; }

    /// <summary>
    /// 获取或设置游戏服务（依赖注入）。
    /// </summary>
    [Inject]
    public partial IGameService GameService { get; set; }

    /// <summary>
    /// 获取用于选择可执行文件路径的路径选择器。
    /// </summary>
    public PathPicker PathPicker { get; }

    /// <summary>
    /// 获取或设置关联的对话框实例。
    /// </summary>
    public ContentDialog Dialog { get; set; } = null!;

    /// <summary>
    /// 获取或设置当前要启动的进程类型。
    /// </summary>
    public StartType Type { get; set; }

    /// <summary>
    /// 获取或设置路径输入框的占位提示文本。
    /// </summary>
    [ObservableProperty]
    public partial string PlaceHolderText { get; set; } = "";

    /// <summary>
    /// 初始化视图模型，并配置路径选择器的校验规则与变更监听。
    /// </summary>
    public SimpleSelectProcessDialogVM()
    {
        PathPicker = new PathPicker([new IsValidPathFormat(), new FileExists()]);
        // 路径变化时立即触发校验
        PathPicker.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(PathPicker.Path))
                PathPicker.Validate(PathPicker.Path);
        };
    }

    /// <summary>
    /// 检查进程状态：未初始化时引导用户选择可执行文件并保存命令，否则直接启动进程。
    /// </summary>
    /// <param name="processManager">目标进程管理器。</param>
    /// <param name="type">要启动的进程类型。</param>
    public async Task InternalStart(IProcessManager processManager, StartType type)
    {
        Type = type;
        await processManager.CheckStatus();
        PlaceHolderText = type switch
        {
            StartType.Game => "Select the game executable",
            StartType.ModelImporter => "Select the model importer executable",
            _ => throw new ArgumentOutOfRangeException()
        };

        if (processManager.ProcessStatus == ProcessStatus.NotInitialized)
        {
            PathPicker.Path = null;

            var result = await Dialog.ShowAsync();
            if (result != ContentDialogResult.Primary)
                return;

            PathPicker.Validate(PathPicker.Path);
            if (!PathPicker.IsValid)
                return;

            var commandDefinition = type switch
            {
                StartType.Game => CreateGameCommand(),
                StartType.ModelImporter => CreateModelImporterCommand(),
                _ => throw new ArgumentOutOfRangeException()
            };

            await processManager.SetCommandAsync(commandDefinition);
            return;
        }

        await processManager.StartProcess().ConfigureAwait(false);
    }


    /// <summary>
    /// 打开文件选择器，让用户选择 .exe 可执行文件。
    /// </summary>
    [RelayCommand]
    private async Task BrowseSimpleAsync()
    {
        await PathPicker.BrowseFilePathAsync(WindowManagerService.MainWindow, ".exe").ConfigureAwait(false);
    }

    /// <summary>
    /// 关闭简单对话框并打开高级命令创建界面，完成后重新初始化对应的进程管理器。
    /// </summary>
    [RelayCommand]
    private async Task ShowAdvancedDialogAsync()
    {
        Dialog.Hide();

        var options = Type switch
        {
            StartType.Game => CreateCommandOptions.CreateGameCommand(),
            StartType.ModelImporter => CreateCommandOptions.CreateModelImporterCommand(),
            _ => throw new ArgumentOutOfRangeException()
        };

        var createCommandView = new CreateCommandView(options: options);
        await WindowManagerService
            .ShowFullScreenDialogAsync(createCommandView, WindowManagerService.MainWindow.Content.XamlRoot,
                WindowManagerService.MainWindow)
            .ConfigureAwait(false);

        switch (Type)
        {
            case StartType.Game:
                await GenshinProcessManager.TryInitialize();
                break;
            case StartType.ModelImporter:
                await ThreeDMigtoProcessManager.TryInitialize();
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }


    private CommandDefinition CreateGameCommand()
    {
        var processPath = PathPicker.Path!;
        var gameOptions = GameService.GameInfo;

        var execOptions = new CommandExecutionOptions()
        {
            UseShellExecute = true,
            RunAsAdmin = true,
            Command = processPath,
            Arguments = null,
            WorkingDirectory = Path.GetDirectoryName(processPath),
            CreateWindow = true
        };

        var commandDefinition = new CommandDefinition()
        {
            CommandDisplayName = $"Start {gameOptions.GameName}",
            KillOnMainAppExit = false,
            ExecutionOptions = execOptions
        };

        return commandDefinition;
    }


    private CommandDefinition CreateModelImporterCommand()
    {
        var processPath = PathPicker.Path!;
        var gameOptions = GameService.GameInfo;

        var execOptions = new CommandExecutionOptions()
        {
            UseShellExecute = true,
            RunAsAdmin = true,
            Command = processPath,
            Arguments = null,
            WorkingDirectory = Path.GetDirectoryName(processPath),
            CreateWindow = true
        };

        var commandDefinition = new CommandDefinition()
        {
            CommandDisplayName = $"Start {gameOptions.GameModelImporterName}",
            KillOnMainAppExit = false,
            ExecutionOptions = execOptions
        };

        return commandDefinition;
    }

    /// <summary>
    /// 可启动的进程类型。
    /// </summary>
    public enum StartType
    {
        /// <summary>游戏本体。</summary>
        Game,

        /// <summary>模型导入器。</summary>
        ModelImporter
    }
}