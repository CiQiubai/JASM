namespace JASM.ModManager.WinUI.Activation;

/// <summary>
/// 激活处理器：应用启动时按顺序尝试处理激活参数，第一个声明可处理的处理器负责执行。
/// </summary>
public interface IActivationHandler
{
    /// <summary>处理器名称，用于日志与诊断。</summary>
    string ActivationName { get; }
    /// <summary>判断当前处理器能否处理给定的激活参数。</summary>
    /// <param name="args">激活参数。</param>
    /// <returns>能够处理时返回 <see langword="true"/>。</returns>
    bool CanHandle(object args);

    /// <summary>处理激活参数。</summary>
    /// <param name="args">激活参数。</param>
    Task HandleAsync(object args);
}