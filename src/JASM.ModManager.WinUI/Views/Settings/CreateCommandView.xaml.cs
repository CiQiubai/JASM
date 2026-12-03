using JASM.ModManager.Core.Services.CommandService.Models;
using JASM.ModManager.WinUI.Services.AppManagement;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.WinUI.Views.Settings;

/// <summary>
/// 创建/编辑命令视图，以可关闭元素的形式嵌入设置页面。
/// </summary>
public sealed partial class CreateCommandView : UserControl, IClosableElement
{
    /// <summary>
    /// 由依赖注入容器提供的创建命令视图模型。
    /// </summary>
    [Inject]
    public partial ViewModels.SettingsViewModels.CreateCommandViewModel ViewModel { get; }

    /// <summary>
    /// 视图模型请求关闭该元素时触发。
    /// </summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// 初始化视图组件，加载后按选项初始化视图模型，并转发关闭请求。
    /// </summary>
    /// <param name="options">创建/编辑选项，为 <see langword="null"/> 时表示新建默认命令。</param>
    public CreateCommandView(CreateCommandOptions? options = null)
    {
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.Initialize(options).ConfigureAwait(false);
        ViewModel.CloseRequested += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// 描述创建命令视图的启动模式（编辑已有命令、新建游戏启动命令或新建模型导入命令）。
/// </summary>
public class CreateCommandOptions
{
    /// <summary>
    /// 是否处于编辑已有命令的模式；为 <see langword="true"/> 时 <see cref="CommandDefinition"/> 必定不为空。
    /// </summary>
    [MemberNotNullWhen(true, nameof(CommandDefinition))]
    public bool IsEditingCommand => CommandDefinition is not null;

    /// <summary>
    /// 被编辑的现有命令定义。
    /// </summary>
    public CommandDefinition? CommandDefinition { get; private set; }


    /// <summary>
    /// 是否为游戏启动命令。
    /// </summary>
    public bool GameStartCommand { get; private set; }

    /// <summary>
    /// 是否为游戏模型导入命令。
    /// </summary>
    public bool GameModelImporterCommand { get; private set; }


    /// <summary>
    /// 私有构造，强制使用下方的静态工厂方法创建实例。
    /// </summary>
    private CreateCommandOptions()
    {
    }


    /// <summary>
    /// 创建用于编辑已有命令的选项。
    /// </summary>
    /// <param name="existingCommandDefinition">要编辑的命令定义。</param>
    /// <returns>编辑模式的选项实例。</returns>
    public static CreateCommandOptions EditCommand(CommandDefinition existingCommandDefinition)
    {
        return new CreateCommandOptions()
        {
            CommandDefinition = existingCommandDefinition
        };
    }


    /// <summary>
    /// 创建用于新建游戏启动命令的选项。
    /// </summary>
    /// <returns>游戏启动命令模式的选项实例。</returns>
    public static CreateCommandOptions CreateGameCommand()
    {
        return new CreateCommandOptions()
        {
            GameStartCommand = true
        };
    }

    /// <summary>
    /// 创建用于新建模型导入命令的选项。
    /// </summary>
    /// <returns>模型导入命令模式的选项实例。</returns>
    public static CreateCommandOptions CreateModelImporterCommand()
    {
        return new CreateCommandOptions()
        {
            GameModelImporterCommand = true
        };
    }
}