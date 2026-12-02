namespace GIMI_ModManager.Core.Services.GameBanana;

/// <summary>
/// 当 GameBanana 链接无效时抛出的异常。
/// </summary>
public class InvalidGameBananaUrlException : Exception
{
    /// <summary>
    /// 使用无效的 URL 构造异常。
    /// </summary>
    /// <param name="url">无效的 URL。</param>
    public InvalidGameBananaUrlException(Uri? url) : base($"Invalid GameBanana url: {url}")
    {
    }

    /// <summary>
    /// 使用默认消息构造异常。
    /// </summary>
    public InvalidGameBananaUrlException() : base("Invalid GameBanana url.")
    {
    }

    /// <summary>
    /// 使用自定义消息构造异常。
    /// </summary>
    /// <param name="message">异常消息。</param>
    public InvalidGameBananaUrlException(string message) : base(message)
    {
    }
}