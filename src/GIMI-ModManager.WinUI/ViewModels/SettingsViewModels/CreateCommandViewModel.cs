using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services.CommandService;
using GIMI_ModManager.Core.Services.CommandService.Models;
using GIMI_ModManager.WinUI.Services.AppManagement;
using GIMI_ModManager.WinUI.Services.Notifications;
using GIMI_ModManager.WinUI.Views.Settings;
using Microsoft.Extensions.Logging;
using Windows.Storage.Pickers;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace GIMI_ModManager.WinUI.ViewModels.SettingsViewModels;

/// <summary>
/// 「创建/编辑命令」页面的视图模型：填写命令显示名、可执行文件、参数、工作目录及执行选项，
/// 实时校验并生成命令预览，保存后通过 <see cref="CloseRequested"/> 通知调用方关闭页面。
/// </summary>
public partial class CreateCommandViewModel : ObservableObject
{
    /// <summary>日志记录器。</summary>
    [Inject]
    public partial ILogger<CreateCommandViewModel> Logger { get; set; }
    /// <summary>命令服务，负责保存或更新命令定义。</summary>
    [Inject]
    public partial CommandService CommandService { get; set; }
    /// <summary>应用路径提供者，提供默认工作目录（JASM 根目录）。</summary>
    [Inject]
    public partial IAppPathProvider PathProvider { get; set; }
    /// <summary>通知管理器，用于向用户展示操作结果或错误提示。</summary>
    [Inject]
    public partial NotificationManager NotificationManager { get; set; }
    /// <summary>当前选中的游戏服务，用于生成「启动游戏」命令的默认名称。</summary>
    [Inject]
    public partial SelectedGameService SelectedGameService { get; set; }

    /// <summary>
    /// 窗口管理服务，用于给文件选择器绑定主窗口句柄。
    /// </summary>
    [Inject]
    public partial IWindowManagerService WindowManagerService { get; set; }

    // 创建选项：为 null 表示新建命令，否则可能处于编辑模式或带有预设用途
    private CreateCommandOptions? _createOptions;

    /// <summary>请求关闭当前页面的事件，由视图订阅。</summary>
    public event EventHandler? CloseRequested;
    /// <summary>当前是否处于编辑已有命令的模式。</summary>
    public bool IsEditingCommand => _createOptions?.IsEditingCommand == true;

    /// <summary>
    /// 依赖注入完成后调用：订阅属性变更，在任意输入变化时重新计算有效工作目录与命令校验状态。
    /// </summary>
    partial void OnInjected()
    {
        PropertyChanged += (_, e) =>
        {
            // 有效工作目录本身是计算属性，它的变化不应再次触发计算
            if (e.PropertyName is not nameof(EffectiveWorkingDirectory))
            {
                SetEffectiveWorkingDirectory();
            }


            // 这两个属性由校验逻辑自身设置，避免递归触发校验
            if (e.PropertyName is nameof(CommandPreview) or nameof(IsValidCommand))
                return;
            ValidateCommand();
        };
        SetEffectiveWorkingDirectory();
        ValidateCommand();
    }

    /// <summary>命令的显示名称。</summary>
    [ObservableProperty]
    public partial string CommandDisplayName { get; set; } = string.Empty;

    /// <summary>要执行的可执行文件（路径或 PATH 中的命令名）。</summary>
    [ObservableProperty]
    public partial string Command { get; set; } = string.Empty;

    /// <summary>传给可执行文件的参数。</summary>
    [ObservableProperty]
    public partial string Arguments { get; set; } = string.Empty;

    /// <summary>是否允许用户手动编辑工作目录。</summary>
    [ObservableProperty]
    public partial bool CanEditWorkingDirectory { get; set; } = true;

    /// <summary>用户输入的工作目录；为空时使用默认目录。</summary>
    [ObservableProperty]
    public partial string WorkingDirectory { get; set; } = string.Empty;

    /// <summary>实际生效的工作目录描述文本（用于界面展示）。</summary>
    [ObservableProperty]
    public partial string EffectiveWorkingDirectory { get; set; } = string.Empty;

    /// <summary>是否以管理员身份运行。</summary>
    [ObservableProperty]
    public partial bool RunAsAdmin { get; set; }

    /// <summary>是否允许切换「使用 ShellExecute」选项（管理员运行时会被锁定）。</summary>
    [ObservableProperty]
    public partial bool CanToggleUseShellExecute { get; set; } = true;
    /// <summary>是否使用 ShellExecute 启动进程。</summary>
    [ObservableProperty]
    public partial bool UseShellExecute { get; set; }

    /// <summary>是否允许切换「创建窗口」选项（使用 ShellExecute 或管理员运行时会被锁定）。</summary>
    [ObservableProperty]
    public partial bool CanToggleCreateWindow { get; set; } = true;

    /// <summary>是否为新进程创建控制台窗口。</summary>
    [ObservableProperty]
    public partial bool CreateWindow { get; set; } = true;

    /// <summary>主程序退出时是否同时终止该命令启动的进程。</summary>
    [ObservableProperty]
    public partial bool KillProcessOnMainAppExit { get; set; }

    /// <summary>当前输入是否构成一条有效命令，同时控制「保存」按钮的可用性。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommandCommand))]
    public partial bool IsValidCommand { get; set; }

    /// <summary>命令预览文本（可执行文件 + 参数）。</summary>
    [ObservableProperty]
    public partial string CommandPreview { get; set; } = string.Empty;


    /// <summary>根据创建选项初始化表单；编辑模式或预设用途会预先填充相应字段。</summary>
    /// <param name="options">创建选项；为 null 时不执行任何初始化。</param>
    public async Task Initialize(CreateCommandOptions? options = null)
    {
        if (options is null)
            return;

        _createOptions = options;

        // 编辑模式：把已有命令的定义回填到表单
        if (options.IsEditingCommand)
        {
            var command = options.CommandDefinition;
            CommandDisplayName = command.CommandDisplayName;
            Command = command.ExecutionOptions.Command;
            Arguments = command.ExecutionOptions.Arguments ?? string.Empty;
            WorkingDirectory = command.ExecutionOptions.WorkingDirectory ?? string.Empty;
            RunAsAdmin = command.ExecutionOptions.RunAsAdmin;
            UseShellExecute = command.ExecutionOptions.UseShellExecute;
            CreateWindow = command.ExecutionOptions.CreateWindow;
            KillProcessOnMainAppExit = command.KillOnMainAppExit;
        }
        else if (options.GameStartCommand)
        {
            // 预设为「启动游戏」：仅预填显示名称，其余由用户补充
            CommandDisplayName = $"Start {await SelectedGameService.GetSelectedGameAsync()}";
        }
        else if (options.GameModelImporterCommand)
        {
            CommandDisplayName = "Start 3Dmigoto";
        }
    }


    /// <summary>检查可执行文件是否存在于系统 PATH 中（命令名自动补全 .exe 后查找）。</summary>
    private unsafe bool IsExeFoundInPath()
    {
        var index = 0;
        // 路径查找 API 要求以 null 结尾的字符串，这里使用固定 500 字符的缓冲区
        var charBuffer = new Span<char>(new char[500]);

        var command = Command.EndsWith(".exe") ? Command : Command + ".exe";

        foreach (var c in command.AsEnumerable().Append('\0'))
        {
            charBuffer[index] = c;
            index++;
        }

        // 未找到结束符说明字符串不合法，直接报错避免把无效内容传给原生 API
        if (!charBuffer.IsEmpty && charBuffer.LastIndexOf('\0') == -1)
            throw new ArgumentException("Required null terminator missing.");

        fixed (char* p = charBuffer)
        {
            var result = PInvoke.PathFindOnPath(new PWSTR(p));

            return result;
        }
    }

    /// <summary>
    /// 计算实际生效的工作目录并更新展示文本。
    /// 返回 null 表示使用默认（JASM 根）目录，因为该值会直接传给命令执行选项。
    /// </summary>
    private string? SetEffectiveWorkingDirectory()
    {
        const string prefix = "Effective working directory: ";
        var jasmWorkingDirectory = PathProvider.RootDirectory;
        string? workingDirectory = null;

        if (!IsValidWorkingDirectory())
        {
            EffectiveWorkingDirectory = prefix + "Invalid working directory";
            return null;
        }

        // 目录存在：直接使用用户指定的目录
        if (Directory.Exists(WorkingDirectory))
        {
            workingDirectory = WorkingDirectory;
            EffectiveWorkingDirectory = prefix + workingDirectory;
        }
        else if (WorkingDirectory == SpecialVariables.TargetPath)
        {
            // TargetPath 是运行期才能解析的特殊变量，原样保留
            workingDirectory = SpecialVariables.TargetPath;
            EffectiveWorkingDirectory = prefix + SpecialVariables.TargetPath;
        }
        else
        {
            // 未填写目录：回退到 JASM 根目录
            workingDirectory = null;
            EffectiveWorkingDirectory = prefix + jasmWorkingDirectory;
        }

        return workingDirectory;
    }

    /// <summary>
    /// 校验当前输入：显示名、可执行文件（能在 PATH 中找到或文件存在）与工作目录均有效时，
    /// 标记命令有效并生成预览文本。
    /// </summary>
    private void ValidateCommand()
    {
        IsValidCommand = false;
        CommandPreview = string.Empty;

        if (Extensions.IsNullOrEmpty(CommandDisplayName) ||
            Extensions.IsNullOrEmpty(Command) ||
            (!IsExeFoundInPath() && !File.Exists(Command)))
            return;

        if (!IsValidWorkingDirectory())
            return;


        IsValidCommand = true;
        CommandPreview = Command + " " + Arguments;
    }

    /// <summary>工作目录为空或为 TargetPath 特殊变量时视为有效，否则需目录实际存在。</summary>
    private bool IsValidWorkingDirectory()
    {
        if (Extensions.IsNullOrEmpty(WorkingDirectory))
            return true;

        if (WorkingDirectory == SpecialVariables.TargetPath)
            return true;

        return Directory.Exists(WorkingDirectory);
    }


    /// <summary>切换「以管理员身份运行」；开启时强制使用 ShellExecute 并创建窗口，并锁定这两个开关。</summary>
    [RelayCommand]
    private void ToggleRunAsAdmin()
    {
        if (RunAsAdmin)
        {
            UseShellExecute = true;
            CanToggleUseShellExecute = false;
            CreateWindow = true;
            CanToggleCreateWindow = false;
        }
        else
        {
            CanToggleUseShellExecute = true;
            CanToggleCreateWindow = true;
        }
    }

    /// <summary>切换「使用 ShellExecute」；开启时强制创建窗口并锁定该开关。</summary>
    [RelayCommand]
    private void ToggleUseShellExecute()
    {
        if (UseShellExecute)
        {
            CreateWindow = true;
            CanToggleCreateWindow = false;
        }
        else
        {
            CanToggleCreateWindow = true;
        }
    }

    /// <summary>
    /// 通过文件选择器选择可执行文件，并根据文件类型自动填充命令、参数、工作目录与显示名。
    /// </summary>
    [RelayCommand]
    private async Task SelectExecutableAsync()
    {
        var filePicker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.ComputerFolder,
            FileTypeFilter = { "*", ".exe", ".py" },
            CommitButtonText = "Select"
        };


        // WinUI 的文件选择器需要先绑定窗口句柄，才能以模态方式弹出
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(filePicker, hwnd);
        var file = await filePicker.PickSingleFileAsync();
        if (file is null)
        {
            Logger.LogDebug("User cancelled file picker.");
            return;
        }

        // Python 脚本：通过 python 解释器执行，并把脚本路径作为参数
        if (file.Name.EndsWith(".py") && Extensions.IsNullOrEmpty(Arguments))
        {
            Command = "python";
            var arg = $"\"{file.Path}\"";

            // -u 参数用于禁用输出缓冲；重定向输出时需要它才能实时获取 Python 脚本的输出
            if (!CreateWindow)
                arg = "-u " + arg;

            Arguments = arg;
        }
        else
        {
            Command = file.Path;
        }

        // 模组更新脚本默认在目标模组目录下运行
        if (Extensions.IsNullOrEmpty(WorkingDirectory) && file.Name.StartsWith("genshin_update_mods"))
        {
            WorkingDirectory = "{{TargetPath}}";
        }

        // 未指定工作目录时，默认使用可执行文件所在目录
        if (Extensions.IsNullOrEmpty(WorkingDirectory))
            WorkingDirectory = Path.GetDirectoryName(file.Path) ?? string.Empty;

        if (Extensions.IsNullOrEmpty(CommandDisplayName))
            CommandDisplayName = file.Name;
    }

    /// <summary>通过文件夹选择器设置命令的工作目录。</summary>
    [RelayCommand]
    private async Task SelectWorkingDirectoryAsync()
    {
        var folderPicker = new FolderPicker()
        {
            SuggestedStartLocation = PickerLocationId.ComputerFolder,
            CommitButtonText = "Select Folder"
        };


        // 文件夹选择器同样需要绑定窗口句柄
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(WindowManagerService.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hwnd);
        var folder = await folderPicker.PickSingleFolderAsync();

        if (folder is null)
        {
            Logger.LogDebug("User cancelled folder picker.");
            return;
        }

        WorkingDirectory = folder.Path;
    }


    /// <summary>保存命令定义（新建或更新）；失败时提示错误并关闭页面。</summary>
    [RelayCommand(CanExecute = nameof(IsValidCommand))]
    private async Task CreateCommandAsync()
    {
        try
        {
            await InternalCreateCommand().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            NotificationManager.ShowNotification(
                IsEditingCommand ? "Failed to update command." : "Failed to create command.", e.Message,
                TimeSpan.FromSeconds(5));

            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }


    /// <summary>构建命令定义并保存：编辑模式更新已有定义，否则新建。</summary>
    private async Task InternalCreateCommand()
    {
        var execOptions = new CommandExecutionOptions()
        {
            UseShellExecute = UseShellExecute,
            RunAsAdmin = RunAsAdmin,
            Command = Command,
            Arguments = Arguments,
            // 返回 null 表示未指定工作目录，由执行器使用默认目录
            WorkingDirectory = SetEffectiveWorkingDirectory(),
            CreateWindow = CreateWindow
        };

        var createOptions = new CommandDefinition()
        {
            CommandDisplayName = CommandDisplayName,
            KillOnMainAppExit = KillProcessOnMainAppExit,
            ExecutionOptions = execOptions
        };


        // 编辑模式：更新已有定义，并同步其特殊命令标记
        if (_createOptions?.IsEditingCommand == true)
        {
            await CommandService.UpdateCommandDefinitionAsync(_createOptions.CommandDefinition.Id, createOptions)
                .ConfigureAwait(false);
            CloseRequested?.Invoke(this, EventArgs.Empty);

            NotificationManager.ShowNotification($"Command '{createOptions.CommandDisplayName}' updated successfully.",
                "", TimeSpan.FromSeconds(3));

            await CommandService.SetSpecialCommands(_createOptions.CommandDefinition.Id,
                _createOptions.GameStartCommand, _createOptions.GameModelImporterCommand);
        }
        else
        {
            await CommandService.SaveCommandDefinitionAsync(createOptions).ConfigureAwait(false);
            CloseRequested?.Invoke(this, EventArgs.Empty);

            NotificationManager.ShowNotification($"Command '{createOptions.CommandDisplayName}' created successfully.",
                "",
                TimeSpan.FromSeconds(3));

            // 仅在存在创建选项时，才需要标记该命令是否为特殊命令
            if (_createOptions is not null)
                await CommandService.SetSpecialCommands(createOptions.Id, _createOptions.GameStartCommand,
                    _createOptions.GameModelImporterCommand);
        }
    }
}