using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.GamesService.Models;

namespace GIMI_ModManager.Core.GamesService.Exceptions;

/// <summary>
/// 当按内部名查找可修改对象失败时引发的异常。
/// </summary>
public class ModObjectNotFoundException : GameServiceException
{
    /// <summary>
    /// 使用指定的错误消息初始化 <see cref="ModObjectNotFoundException"/> 的新实例。
    /// </summary>
    /// <param name="message">描述错误的文本。</param>
    public ModObjectNotFoundException(string message) : base(message)
    {
    }

    /// <summary>
    /// 使用指定的错误消息和内部异常初始化 <see cref="ModObjectNotFoundException"/> 的新实例。
    /// </summary>
    /// <param name="message">描述错误的文本。</param>
    /// <param name="innerException">导致当前异常的异常，可为 <c>null</c>。</param>
    public ModObjectNotFoundException(string message, Exception? innerException) : base(message, innerException)
    {
    }

    /// <summary>
    /// 创建带有标准消息的异常实例，消息中会包含目标类型名与内部名。
    /// </summary>
    /// <typeparam name="T">未找到的可修改对象类型。</typeparam>
    /// <param name="internalName">未找到的对象内部名。</param>
    /// <param name="innerException">导致当前异常的异常，可为 <c>null</c>。</param>
    /// <returns>新创建的异常实例。</returns>
    public static ModObjectNotFoundException Create<T>(InternalName internalName, Exception? innerException = null) where T : IModdableObject
    {
        return new ModObjectNotFoundException($"Moddable object of type {typeof(T).Name} with internal name {internalName} not found", innerException);
    }
}