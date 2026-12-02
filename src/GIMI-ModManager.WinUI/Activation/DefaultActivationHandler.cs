using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml;

namespace GIMI_ModManager.WinUI.Activation;

/// <summary>
/// 类名 <c>DefaultActivationHandler</c> 与实际职责不符：它实际上是首次启动处理器，负责导航到启动页。
/// </summary>
public class DefaultActivationHandler : ActivationHandler<LaunchActivatedEventArgs>
{
    private readonly INavigationService _navigationService;
    /// <inheritdoc />
    public override string ActivationName { get; } = "FirstTimeStartup";

    /// <summary>
    /// 创建首次启动处理器。
    /// </summary>
    /// <param name="navigationService">用于导航到启动页的导航服务。</param>
    public DefaultActivationHandler(INavigationService navigationService)
    {
        _navigationService = navigationService;
    }

    /// <summary>
    /// 仅当导航框架中还没有任何内容时才处理，作为其他处理器都未接手时的兜底。
    /// </summary>
    /// <param name="args">启动激活参数。</param>
    /// <returns>框架内容为空时返回 <see langword="true"/>。</returns>
    protected override bool CanHandleInternal(LaunchActivatedEventArgs args)
    {
        // 说明此前没有任何激活处理器处理过本次激活
        return _navigationService.Frame?.Content == null;
    }

    /// <summary>
    /// 导航到启动页并清空导航栈。
    /// </summary>
    /// <param name="args">启动激活参数，其 <c>Arguments</c> 会作为导航参数传递。</param>
    protected override async Task HandleInternalAsync(LaunchActivatedEventArgs args)
    {
        _navigationService.NavigateTo(typeof(StartupViewModel).FullName!, args.Arguments, true);

        await Task.CompletedTask;
    }
}