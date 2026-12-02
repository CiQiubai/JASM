using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.CommandService.Models;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Contracts.ViewModels;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.Views.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.ViewModels.SettingsViewModels;

/// <summary>
/// 「命令」设置页的视图模型：列出已定义的自定义命令及其运行状态，
/// 支持新建、编辑、删除、执行与终止命令。
/// </summary>
public sealed partial class CommandsSettingsViewModel
    : ObservableRecipient, INavigationAware
{
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

    /// <summary>命令服务，负责命令定义的增删改查及运行状态查询。</summary>
    [Inject]
    public partial CommandService CommandService { get; set; }
    /// <summary>应用路径提供者，为命令提供默认工作目录（JASM 根目录）。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }
    /// <summary>窗口管理服务，用于弹出警告对话框与全屏命令编辑页。</summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }
    /// <summary>通知管理器，用于向用户展示操作结果或错误提示。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>本地设置服务，用于记住用户是否已确认过命令安全警告。</summary>
    [Inject]
    public partial ILocalSettingsService LocalSettingsService { get; set; }
    /// <summary>命令处理服务，负责实际启动命令。</summary>
    [Inject]
    public partial CommandHandlerService CommandHandlerService { get; set; }

    /// <summary>UI 线程调度接缝，用于把后台命令状态变化回到 UI 线程。</summary>
    [Inject]
    public partial IUiDispatcher UiDispatcher { get; set; }

    /// <summary>已定义命令的列表（逆序展示，通常最新添加的在前）。</summary>
    public ObservableCollection<CommandDefinitionVM> CommandDefinitions { get; } = new();

    /// <summary>当前正在运行的命令列表，最新的排在最前。</summary>
    public ObservableCollection<CommandVM> RunningCommands { get; } = new();


    /// <summary>打开命令创建页；首次使用时先弹出安全警告对话框。</summary>
    [RelayCommand]
    private async Task OpenCreateCommandAsync()
    {
        var key = "ShowCommandWarningDialogKey";

        var showCommandWarningDialog = await LocalSettingsService.ReadSettingAsync<bool?>(key);

        // null 表示从未设置过（首次使用），与 true 一样需要显示警告
        if (showCommandWarningDialog is null or true)
        {
            var commandWarningDialog = new ContentDialog
            {
                Title = Localizer.GetLocalizedStringOrDefault("/Dialogs/FriendlyWarning", "Friendly Warning"),

                Content = new TextBlock()
                {
                    Text = Localizer.GetLocalizedStringOrDefault("/Dialogs/CommandsWarningText",
                        "Please be careful when creating commands. " +
                        "Commands can be used to run any executable on your system. " +
                        "Only create commands from trusted sources.\n" +
                        "JASM isn't perfect and can't protect you from malicious scripts or JASM bugs/glitches.\n\n" +
                        "By clicking 'I understand' you acknowledge that you understand the risks."),
                    IsTextSelectionEnabled = true,
                    TextWrapping = TextWrapping.WrapWholeWords
                },
                PrimaryButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/IUnderstand", "I understand"),
                CloseButtonText = Localizer.GetLocalizedStringOrDefault("/Dialogs/Cancel", "Cancel")
            };

            var result = await WindowManagerService.ShowDialogAsync(commandWarningDialog);

            // 用户确认后不再重复提示；取消则中止创建流程
            if (result == ContentDialogResult.Primary)
            {
                await LocalSettingsService.SaveSettingAsync(key, false);
            }
            else
            {
                return;
            }
        }

        var window = WindowManagerService.MainWindow;
        var page = new CreateCommandView();

        // 创建页以全屏对话框形式展示，关闭后刷新命令列表
        await WindowManagerService.ShowFullScreenDialogAsync(page, window.Content.XamlRoot, window);
        await RefreshCommandDefinitionsAsync().ConfigureAwait(false);
    }


    /// <summary>终止指定的正在运行的命令；进程已不存在时仅提示并刷新列表。</summary>
    [RelayCommand]
    private async Task KillRunningCommandAsync(CommandVM? command)
    {
        if (command is null || command.IsKilling)
            return;
        command.IsKilling = true;

        var runningCommands = await CommandService.GetRunningCommandsAsync();
        var runningCommand = runningCommands.FirstOrDefault(x => x.RunId == command.RunId);
        if (runningCommand is { IsRunning: true })
        {
            try
            {
                await runningCommand.KillAsync();
            }
            catch (Exception e)
            {
                NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToKillProcess", "Failed to kill process"), e.Message, TimeSpan.FromSeconds(5));
                return;
            }
        }
        else
        {
            // 进程已自行退出，界面状态已过期，重新拉取一次
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ProcessIsNotRunning", "Process is not running"), string.Empty, TimeSpan.FromSeconds(2));
            await RefreshRunningCommandsAsync();
            return;
        }

        NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ProcessKilledSuccessfully", "Process killed successfully"), string.Empty, TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// 仅当命令未在删除中、未引用 TargetPath 变量且当前未运行时，才允许编辑。
    /// </summary>
    private bool CanEditCommand(CommandDefinitionVM? commandVM)
    {
        return commandVM is { IsDeleting: false, HasTargetPathVariable: false } &&
               RunningCommands.ToArray().All(r => r.Id != commandVM.Id);
    }

    /// <summary>以编辑模式打开命令创建页，保存后刷新命令列表。</summary>
    [RelayCommand(CanExecute = nameof(CanEditCommand))]
    private async Task EditAsync(CommandDefinitionVM? commandDefinition)
    {
        if (commandDefinition is null)
            return;

        var window = WindowManagerService.MainWindow;

        var existingCommand = await CommandService.GetCommandDefinitionAsync(commandDefinition.Id);

        if (existingCommand is null)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToGetCommand", "Failed to get command"), Localizer.GetLocalizedStringOrDefault("/Notifications/CommandNotFound", "Command not found"),
                TimeSpan.FromSeconds(5));
            return;
        }

        var options = CreateCommandOptions.EditCommand(existingCommand);
        var page = new CreateCommandView(options: options);

        await WindowManagerService.ShowFullScreenDialogAsync(page, window.Content.XamlRoot, window);
        await RefreshCommandDefinitionsAsync().ConfigureAwait(false);
    }

    /// <summary>删除指定命令定义，并在完成后刷新命令列表。</summary>
    [RelayCommand]
    private async Task DeleteCommandAsync(CommandDefinitionVM? commandDefinition)
    {
        if (commandDefinition is null || commandDefinition.IsDeleting)
            return;
        // 标记为删除中，防止重复点击
        commandDefinition.IsDeleting = true;

        try
        {
            await CommandService.DeleteCommandDefinitionAsync(commandDefinition.Id);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToDeleteCommand", "Failed to delete command"), e.Message, TimeSpan.FromSeconds(5));
            return;
        }
        finally
        {
            // 无论成功与否都重新加载列表，使界面状态与实际一致
            await RefreshCommandDefinitionsAsync();
        }

        NotificationManager.ShowNotification($"Command '{commandDefinition.CommandDisplayName}' deleted successfully",
            string.Empty, TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// 仅当命令未在删除中、未引用 TargetPath 变量且当前未运行时，才允许执行。
    /// </summary>
    private bool CanRunCommand(CommandDefinitionVM? commandVM)
    {
        return commandVM is { IsDeleting: false, HasTargetPathVariable: false } &&
               RunningCommands.ToArray().All(r => r.Id != commandVM.Id);
    }

    /// <summary>执行指定命令；若命令执行后产生通知，则展示给用户。</summary>
    [RelayCommand(CanExecute = nameof(CanRunCommand))]
    private async Task RunAsync(CommandDefinitionVM? commandVM)
    {
        if (commandVM is null || !CanRunCommand(commandVM))
            return;

        var result = await Task.Run(() => CommandHandlerService.RunCommandAsync(commandVM.Id, null));

        if (result.HasNotification)
        {
            NotificationManager.ShowNotification(result.Notification);
        }
    }

    /// <summary>导航进入本页：加载运行中的命令与命令列表，并订阅运行状态变化事件。</summary>
    public async void OnNavigatedTo(object parameter)
    {
        await RefreshRunningCommandsAsync();
        CommandService.RunningCommandsChanged += RunningCommandsChangedHandler;
        await RefreshCommandDefinitionsAsync().ConfigureAwait(false);
    }

    /// <summary>导航离开本页：取消订阅，避免事件泄漏。</summary>
    public void OnNavigatedFrom()
    {
        CommandService.RunningCommandsChanged -= RunningCommandsChangedHandler;
    }

    /// <summary>重新加载命令定义列表，并按创建时间倒序（新的在前）展示。</summary>
    private async Task RefreshCommandDefinitionsAsync()
    {
        CommandDefinitions.Clear();
        var commandDefinitions = await CommandService.GetCommandDefinitionsAsync();

        foreach (var commandDefinition in commandDefinitions.Reverse())
        {
            var commandDefinitionVM = new CommandDefinitionVM(commandDefinition, PathProvider.RootDirectory)
            {
                DeleteCommand = DeleteCommandCommand,
                RunCommand = RunCommand,
                EditCommand = EditCommand
            };
            CommandDefinitions.Add(commandDefinitionVM);
        }
    }

    /// <summary>重新加载当前正在运行的命令列表。</summary>
    private async Task RefreshRunningCommandsAsync()
    {
        RunningCommands.Clear();
        var runningCommands = await CommandService.GetRunningCommandsAsync();
        foreach (var runningCommand in runningCommands)
        {
            RunningCommands.Add(new CommandVM(runningCommand)
            {
                KillCommand = KillRunningCommandCommand
            });
        }
    }


    /// <summary>
    /// 命令运行状态变化事件处理器：事件可能来自后台线程，
    /// 因此对集合的修改通过主窗口调度队列切回 UI 线程执行。
    /// </summary>
    private void RunningCommandsChangedHandler(object? sender,
        RunningCommandChangedEventArgs runningCommandChangedEventArgs)
    {
        switch (runningCommandChangedEventArgs.ChangeType)
        {
            case RunningCommandChangedEventArgs.CommandChangeType.Added:
                UiDispatcher.TryEnqueue(() =>
                {
                    RunningCommands.Insert(0, new CommandVM(runningCommandChangedEventArgs.Command)
                    {
                        KillCommand = KillRunningCommandCommand
                    });
                });

                break;
            case RunningCommandChangedEventArgs.CommandChangeType.Removed:
                UiDispatcher.TryEnqueue(() =>
                {
                    var command =
                        RunningCommands.FirstOrDefault(x => x.RunId == runningCommandChangedEventArgs.Command.RunId);
                    if (command != null)
                    {
                        RunningCommands.Remove(command);
                    }
                });
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        // 运行状态变化会影响「运行/编辑」命令是否可执行
        RunCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>正在运行中的命令项的视图模型，用于展示进程信息并提供终止操作。</summary>
public partial class CommandVM : ObservableObject
{
    /// <summary>根据命令进程信息创建视图模型。</summary>
    /// <param name="processCommand">已启动的命令进程信息。</param>
    public CommandVM(ProcessCommand processCommand)
    {
        Id = processCommand.CommandDefinitionId;
        RunId = processCommand.RunId;
        CommandDisplayName = processCommand.DisplayName;
        FullCommand = processCommand.FullCommand;
    }

    /// <summary>对应的命令定义 ID。</summary>
    public Guid Id { get; set; }

    /// <summary>本次运行的唯一标识，用于在列表中定位具体进程。</summary>
    public Guid RunId { get; set; }

    /// <summary>命令的显示名称。</summary>
    public string CommandDisplayName { get; set; }

    /// <summary>完整的命令行文本（可执行文件与参数）。</summary>
    public string FullCommand { get; set; }

    /// <summary>是否正在执行终止操作，防止重复点击。</summary>
    public bool IsKilling { get; set; }
    /// <summary>终止该命令进程的命令。</summary>
    public required IAsyncRelayCommand KillCommand { get; init; }
}

/// <summary>已定义命令的视图模型，用于在设置页列表中展示并提供运行/编辑/删除操作。</summary>
public partial class CommandDefinitionVM : ObservableObject
{
    /// <summary>根据命令定义创建视图模型。</summary>
    /// <param name="commandDefinition">命令定义数据。</param>
    /// <param name="jasmRootDirectory">未指定工作目录时使用的默认目录（JASM 根目录）。</param>
    public CommandDefinitionVM(CommandDefinition commandDefinition, string jasmRootDirectory)
    {
        Id = commandDefinition.Id;
        CommandDisplayName = commandDefinition.CommandDisplayName;
        Executable = commandDefinition.ExecutionOptions.Command;
        Arguments = commandDefinition.ExecutionOptions.Arguments ?? string.Empty;
        WorkingDirectory = commandDefinition.ExecutionOptions.WorkingDirectory ?? jasmRootDirectory;
        HasTargetPathVariable =
            commandDefinition.ExecutionOptions.HasAnySpecialVariables([SpecialVariables.TargetPath]);


        var attributes = new List<string>();

        const string separator = " | ";

        if (commandDefinition.KillOnMainAppExit)
            attributes.Add(nameof(CommandDefinition.KillOnMainAppExit) + separator);

        if (commandDefinition.ExecutionOptions.RunAsAdmin)
            attributes.Add(nameof(CommandExecutionOptions.RunAsAdmin) + separator);

        if (commandDefinition.ExecutionOptions.UseShellExecute)
            attributes.Add(nameof(CommandExecutionOptions.UseShellExecute) + separator);

        // 拼接启用的执行选项；最后一项需去掉末尾的分隔符
        if (attributes.Count != 0)
        {
            attributes.Insert(0, "Options: ");
            var lastItem = attributes.Last().TrimEnd('|', ' ');
            attributes[^1] = lastItem;
        }

        Attributes = attributes;
    }

    /// <summary>命令定义的唯一标识。</summary>
    public Guid Id { get; set; }
    /// <summary>命令的显示名称。</summary>
    public string CommandDisplayName { get; set; }

    /// <summary>要执行的可执行文件（或命令）。</summary>
    public string Executable { get; set; }
    /// <summary>传给可执行文件的参数。</summary>
    public string Arguments { get; set; }
    /// <summary>命令的工作目录。</summary>
    public string WorkingDirectory { get; set; }

    /// <summary>是否正在执行删除操作，防止重复点击。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    public partial bool IsDeleting { get; set; }

    /// <summary>当前是否可以删除（不在删除过程中）。</summary>
    public bool CanDelete => !IsDeleting;
    /// <summary>删除该命令的命令。</summary>
    public required IAsyncRelayCommand DeleteCommand { get; init; }

    /// <summary>供界面展示的执行选项文本列表（首项为 "Options: " 前缀）。</summary>
    public List<string> Attributes { get; }

    /// <summary>参数或工作目录中是否引用了 TargetPath 特殊变量。</summary>
    public bool HasTargetPathVariable { get; }

    /// <summary>未引用 TargetPath 变量，供界面绑定取反使用。</summary>
    public bool HasNoTargetPathVariable => !HasTargetPathVariable;


    /// <summary>运行该命令的命令。</summary>
    public required IAsyncRelayCommand RunCommand { get; init; }


    /// <summary>编辑该命令的命令。</summary>
    public required IAsyncRelayCommand EditCommand { get; init; }
}