namespace GIMI_ModManager.Core.GamesService.Exceptions;

/// <summary>
/// 游戏服务相关异常的基类。
/// </summary>
public class GameServiceException : Exception
{
    /// <summary>
    /// 初始化 <see cref="GameServiceException"/> 的新实例。
    /// </summary>
    public GameServiceException()
    {
    }

    /// <summary>
    /// 使用指定的错误消息初始化 <see cref="GameServiceException"/> 的新实例。
    /// </summary>
    /// <param name="message">描述错误的文本。</param>
    public GameServiceException(string message) : base(message)
    {
    }

    /// <summary>
    /// 使用指定的错误消息和内部异常初始化 <see cref="GameServiceException"/> 的新实例。
    /// </summary>
    /// <param name="message">描述错误的文本。</param>
    /// <param name="innerException">导致当前异常的异常，可为 <c>null</c>。</param>
    public GameServiceException(string message, Exception? innerException) : base(message, innerException)
    {
    }
}