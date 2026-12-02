namespace GIMI_ModManager.WinUI.Contracts.Services;

/// <summary>
/// 激活服务：按顺序挑选并执行合适的 <see cref="Activation.IActivationHandler"/>。
/// </summary>
public interface IActivationService
{
    /// <summary>使用给定的激活参数执行应用激活流程。</summary>
    /// <param name="activationArgs">启动时传入的激活参数。</param>
    Task ActivateAsync(object activationArgs);
}