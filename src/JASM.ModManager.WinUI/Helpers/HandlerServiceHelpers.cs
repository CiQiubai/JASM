using JASM.ModManager.WinUI.Services.ModHandling;
using JASM.ModManager.WinUI.Services.Notifications;
using System.Runtime.CompilerServices;

namespace JASM.ModManager.WinUI.Helpers;

/// <summary>
/// 为命令执行提供统一异常包装的辅助方法。
/// </summary>
public static class HandlerServiceHelpers
{
    /// <summary>
    /// 执行一个返回 <see cref="Result{T}"/> 的异步命令，并在发布版本中把未处理异常转换为错误结果。
    /// </summary>
    /// <param name="command">要执行的命令委托。</param>
    /// <param name="catchException">是否捕获异常并转换为错误结果；为 <see langword="false"/> 时继续向上抛出。</param>
    /// <param name="commandName">用于错误提示的命令名称，默认取调用方成员名。</param>
    /// <param name="customErrorHandler">自定义的错误结果生成器，优先级高于默认错误结果。</param>
    /// <typeparam name="T">命令结果携带的数据类型。</typeparam>
    /// <returns>命令执行结果；发生异常时返回错误结果。</returns>
    public static async Task<Result<T>> CommandWrapperAsync<T>(Func<Task<Result<T>>> command, bool catchException = true,
        [CallerMemberName]
        string commandName = "Unknown command", Func<Result<T>>? customErrorHandler = null)
    {
        try
        {
            return await command();
        }
#if DEBUG
        // 调试版本不吞掉异常，便于在调试器中定位问题。
        catch (Exception)
        {
            throw;
        }
#else
        catch (Exception ex)
        {
            if (!catchException)
                throw;

            return customErrorHandler?.Invoke() ??
                   Result<T>.Error(ex, new SimpleNotification($"An error occured error while executing command '{commandName}'",
                       ex.ToString(),
                       TimeSpan.FromSeconds(6)));
        }
#endif
    }
}