using JASM.ModManager.Core.Contracts.Entities;

namespace JASM.ModManager.Core.Entities.Mods.Exceptions;

/// <summary>
/// 当模组的设置文件不存在或无法读取时抛出的异常。
/// </summary>
public class ModSettingsNotFoundException : Exception
{
    /// <summary>
    /// 使用指定错误消息创建异常。
    /// </summary>
    public ModSettingsNotFoundException(string message) : base(message)
    {
    }

    /// <summary>
    /// 使用指定错误消息和内部异常创建异常。
    /// </summary>
    public ModSettingsNotFoundException(string message, Exception innerException) : base(message, innerException)
    {
    }

    /// <summary>
    /// 为指定模组创建异常，消息中包含模组名与路径。
    /// </summary>
    public ModSettingsNotFoundException(ISkinMod mod) : base(
        $"Could not find mod settings for mod '{mod.GetDisplayName()}' (ModPath: {mod.FullPath})")
    {
    }
}