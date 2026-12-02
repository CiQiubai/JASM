using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Services.CommandService.Models;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Windows.System;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;

// 要详细了解 WinUI、WinUI 项目结构以及我们的项目模板，
// 请参见：http://aka.ms/winui-project-info.

namespace GIMI_ModManager.WinUI.Views;

/// <summary>
/// 命令进程查看器控件，实时展示外部进程的标准输出、错误输出，并支持输入与终止进程。
/// </summary>
public sealed partial class CommandProcessViewer : UserControl
{
    /// <summary>
    /// 由依赖注入容器提供的命令进程视图模型。
    /// </summary>
    [Inject]
    public partial CommandProcessViewerViewModel ViewModel { get; }

    /// <summary>
    /// 初始化控件，并将视图模型的输出行同步到文本块，在加载后启动命令进程。
    /// </summary>
    /// <param name="command">要运行并展示输出的命令。</param>
    public CommandProcessViewer(ProcessCommand command)
    {
        InitializeComponent();

        // 视图模型新增的每一行内联元素都追加到输出文本块，必要时自动滚动到底部
        ViewModel.OutputTextLines.CollectionChanged += (_, e) =>
        {
            foreach (var eNewItem in e.NewItems?.OfType<Inline>() ?? [])
            {
                OutputTextBlock.Inlines.Add(eNewItem);
            }

            if (ViewModel.IsAutoScroll)
            {
                OutputScrollViewer.ScrollToVerticalOffset(OutputScrollViewer.ScrollableHeight);
            }
        };

        // Loading 阶段准备命令，Loaded 阶段真正启动进程
        Loading += async (_, _) => await ViewModel.InitializeAsync(command, DispatcherQueue).ConfigureAwait(false);
        Loaded += async (_, _) => await ViewModel.StartAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 在输入框中按回车时将文本写入进程标准输入。
    /// </summary>
    private void InputTextBox_OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || !ViewModel.WriteInputCommand.CanExecute(InputTextBox.Text))
            return;

        ViewModel.WriteInputCommand.ExecuteAsync(InputTextBox.Text);
    }
}

/// <summary>
/// 命令进程查看器的视图模型，负责订阅进程输出事件并在 UI 线程上追加输出行。
/// </summary>
public partial class CommandProcessViewerViewModel : ObservableObject
{
    private static ILanguageLocalizer Localizer => InjectServiceLocator.Get<ILanguageLocalizer>();

    private ProcessCommand? _command;
    private DispatcherQueue? _dispatcherQueue;

    /// <summary>
    /// 进程当前是否正在运行；变化时同时刷新终止与写入输入命令的可执行状态。
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(KillProcessCommand), nameof(WriteInputCommand))]
    public partial bool IsRunning { get; set; }

    /// <summary>
    /// 显示在界面上的命令名称。
    /// </summary>
    [ObservableProperty]
    public partial string CommandDisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 是否在输出增加时自动滚动到底部。
    /// </summary>
    [ObservableProperty]
    public partial bool IsAutoScroll { get; set; } = true;

    /// <summary>
    /// 待写入进程标准输入的文本。
    /// </summary>
    [ObservableProperty]
    public partial string? InputText { get; set; }

    /// <summary>
    /// 按行保存的进程输出，供视图追加到文本块。
    /// </summary>
    public ObservableCollection<Inline> OutputTextLines { get; } = new();

    /// <summary>
    /// 保存命令与 UI 调度器，为后续启动进程做准备。
    /// </summary>
    /// <param name="command">要运行并展示输出的命令。</param>
    /// <param name="dispatcherQueue">用于将输出回调切回 UI 线程的调度器。</param>
    /// <returns>已同步完成的任务。</returns>
    public Task InitializeAsync(ProcessCommand command, DispatcherQueue dispatcherQueue)
    {
        _command = command;
        CommandDisplayName = command.DisplayName;
        _dispatcherQueue = dispatcherQueue;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 确保命令与调度器已初始化，否则抛出异常。
    /// </summary>
    [MemberNotNull(nameof(_command), nameof(_dispatcherQueue))]
    private void EnsureInitialized()
    {
        if (_command is null)
            throw new InvalidOperationException("ViewModel not initialized");

        if (_dispatcherQueue is null)
            throw new InvalidOperationException("ViewModel not initialized");
    }


    /// <summary>
    /// 进程退出后，在 UI 线程上更新运行状态并追加退出码。
    /// </summary>
    private void OnProcessExit()
    {
        _dispatcherQueue!.TryEnqueue(() =>
        {
            var exitCode = _command!.ExitCode;
            IsRunning = _command!.IsRunning;

            OutputTextLines.Add(new Run()
            {
                Text = Localizer.GetFormattedStringOrDefault("/Dialogs/ProcessExitedWithExitCode",
                           "Process exited with exit code: {0}", exitCode) +
                       Environment.NewLine
            });
        });
    }

    /// <summary>
    /// 订阅进程的输出与退出事件并启动进程。
    /// </summary>
    public async Task StartAsync()
    {
        EnsureInitialized();

        // 延迟启动，给控件完成布局留出时间
        await Task.Delay(500);

        _command.OutputDataReceived += (_, args) =>
        {
            // 进程输出在后台线程触发，必须切回 UI 线程再修改集合
            _dispatcherQueue!.TryEnqueue(() =>
            {
                OutputTextLines.Add(new Run()
                {
                    Text = (args.Data ?? string.Empty) + Environment.NewLine
                });
            });
        };

        _command.ErrorDataReceived += (_, args) =>
        {
            // 错误输出以红色显示
            _dispatcherQueue!.TryEnqueue(() =>
            {
                OutputTextLines.Add(new Run()
                {
                    Text = (args.Data ?? string.Empty) + Environment.NewLine,
                    Foreground = new SolidColorBrush(Colors.Red)
                });
            });
        };

        _command.Exited += (_, _) => { OnProcessExit(); };

        _command.Start();
        IsRunning = _command.IsRunning;
    }


    /// <summary>
    /// 终止正在运行的进程。
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsRunning))]
    private async Task KillProcessAsync()
    {
        EnsureInitialized();


        await _command.KillAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 将输入写入进程标准输入，清空输入框并以 <c>&gt;</c> 前缀回显该输入。
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsRunning))]
    private async Task WriteInputAsync(string? input)
    {
        EnsureInitialized();

        await _command.WriteInputAsync(input);
        InputText = string.Empty;
        OutputTextLines.Add(new Run()
        {
            Text = ">" + input + Environment.NewLine
        });
    }
}