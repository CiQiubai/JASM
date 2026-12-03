namespace JASM.ModManager.WinUI.Models;

/// <summary>
/// 用户可关闭的模态窗口/页面所产生的结果，由页面发出、由服务层的
/// <c>InstallMonitor</c> 消费。它被放在 <c>Models</c> 而不是某个 ViewModel 旁边，
/// 这样 <c>Services</c> 使用它时不必依赖 <c>ViewModels</c>。
/// </summary>
public class CloseRequestedArgs : EventArgs
{
    /// <summary>
    /// 关闭原因。
    /// </summary>
    public CloseReasons CloseReason { get; }

    /// <summary>
    /// 关闭过程中发生的异常；仅在关闭原因为错误时可能非空。
    /// </summary>
    public Exception? Exception { get; }

    /// <summary>
    /// 创建关闭请求参数。
    /// </summary>
    /// <param name="closeReason">关闭原因。</param>
    /// <param name="exception">可选的异常信息。</param>
    public CloseRequestedArgs(CloseReasons closeReason, Exception? exception = null)
    {
        CloseReason = closeReason;
        Exception = exception;
    }


    /// <summary>
    /// 窗口/页面的关闭原因。
    /// </summary>
    public enum CloseReasons
    {
        /// <summary>用户取消。</summary>
        Canceled,
        /// <summary>操作成功完成。</summary>
        Success,
        /// <summary>操作因错误结束。</summary>
        Error
    }
}
