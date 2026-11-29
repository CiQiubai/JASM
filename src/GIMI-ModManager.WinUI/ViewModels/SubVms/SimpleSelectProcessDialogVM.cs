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

public partial class SimpleSelectProcessDialogVM : ObservableObject
{
    [Inject]
    public partial GenshinProcessManager GenshinProcessManager { get; set; }
    [Inject]
    public partial ThreeDMigtoProcessManager ThreeDMigtoProcessManager { get; set; }

    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    [Inject]
    public partial CommandService CommandService { get; set; }

    [Inject]
    public partial IGameService GameService { get; set; }


    public PathPicker PathPicker { get; }
    public ContentDialog Dialog { get; set; } = null!;
    public StartType Type { get; set; }

    [ObservableProperty]
    public partial string PlaceHolderText { get; set; } = "";

    public SimpleSelectProcessDialogVM()
    {
        PathPicker = new PathPicker([new IsValidPathFormat(), new FileExists()]);
        PathPicker.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(PathPicker.Path))
                PathPicker.Validate(PathPicker.Path);
        };
    }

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


    [RelayCommand]
    private async Task BrowseSimpleAsync()
    {
        await PathPicker.BrowseFilePathAsync(App.MainWindow, ".exe").ConfigureAwait(false);
    }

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
            .ShowFullScreenDialogAsync(createCommandView, App.MainWindow.Content.XamlRoot, App.MainWindow)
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

    public enum StartType
    {
        Game,
        ModelImporter
    }
}