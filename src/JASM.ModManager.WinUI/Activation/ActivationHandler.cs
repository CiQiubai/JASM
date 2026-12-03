namespace JASM.ModManager.WinUI.Activation;

// 继承此类即可实现新的激活处理器，可参考 RegularStartupActivationHandler 的写法。
// https://github.com/microsoft/TemplateStudio/blob/main/docs/WinUI/activation.md
/// <summary>
/// 强类型激活处理器基类：将 <see cref="object"/> 类型的激活参数转换为 <typeparamref name="T"/> 后交给子类处理。
/// </summary>
/// <typeparam name="T">该处理器接受的激活参数类型。</typeparam>
public abstract class ActivationHandler<T> : IActivationHandler
    where T : class
{
    /// <summary>判断是否处理给定参数；默认始终处理，可重写以自定义判断逻辑。</summary>
    /// <param name="args">已转换为 <typeparamref name="T"/> 的激活参数。</param>
    /// <returns>需要处理时返回 <see langword="true"/>。</returns>
    protected virtual bool CanHandleInternal(T args) => true;

    /// <summary>执行该处理器对应的激活逻辑，由子类实现。</summary>
    /// <param name="args">已转换为 <typeparamref name="T"/> 的激活参数。</param>
    protected abstract Task HandleInternalAsync(T args);

    /// <inheritdoc />
    public abstract string ActivationName { get; }
    /// <inheritdoc />
    public bool CanHandle(object args) => args is T && CanHandleInternal((args as T)!);

    /// <inheritdoc />
    public async Task HandleAsync(object args) => await HandleInternalAsync((args as T)!);
}