namespace GIMI_ModManager.Core.GamesService.Exceptions;

/// <summary>
/// 当可修改对象的数据或状态无效（例如内部名为空、图片不可用）时引发的异常。
/// </summary>
public class InvalidModdableObjectException : GameServiceException
{
    /// <summary>
    /// 使用指定的错误消息初始化 <see cref="InvalidModdableObjectException"/> 的新实例。
    /// </summary>
    /// <param name="message">描述错误的文本。</param>
    public InvalidModdableObjectException(string message) : base(message)
    {
    }

    /// <summary>
    /// 使用指定的错误消息和内部异常初始化 <see cref="InvalidModdableObjectException"/> 的新实例。
    /// </summary>
    /// <param name="message">描述错误的文本。</param>
    /// <param name="innerException">导致当前异常的异常。</param>
    public InvalidModdableObjectException(string message, Exception innerException) : base(message, innerException)
    {
    }
}