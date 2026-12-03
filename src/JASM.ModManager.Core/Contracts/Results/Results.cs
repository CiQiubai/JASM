using JASM.ModManager.Core.Entities.Mods.Contract;

namespace JASM.ModManager.Core.Contracts.Results;

/// <summary>
/// 表示操作成功的空标记类型。
/// </summary>
public readonly struct Success
{
}

/// <summary>
/// 封闭的错误类型层级。它是所有结果联合类型中唯一的失败分支，具体原因由派生类型携带。
/// 封闭继承结构使 switch 的穷尽性分析成为可能。
/// </summary>
public closed record JasmError(string Message)
{
    /// <summary>
    /// 目标不存在。
    /// </summary>
    public sealed record NotFound(string Message = "Not found") : JasmError(Message);

    /// <summary>
    /// 未找到指定 ID 的模组。
    /// </summary>
    public sealed record ModNotFound(Guid ModId) : JasmError($"Could not find mod with id {ModId}");

    /// <summary>
    /// 操作与当前状态冲突。
    /// </summary>
    public sealed record Conflict(string Message) : JasmError(Message);

    /// <summary>
    /// 未预期的错误，可携带内部异常。
    /// </summary>
    public sealed record Unexpected(string Message, Exception? Exception = null) : JasmError(Message);
}

/// <summary>
/// 模组转移结果：成功或一组错误。
/// </summary>
public union TransferModsResult(Success, JasmError[]);

/// <summary>
/// 旧版模组设置读取结果：设置对象或错误。
/// </summary>
public union LegacyModSettingsResult(ModSettings, JasmError);

/// <summary>
/// 按键切换配置读取结果：配置数组或错误。
/// </summary>
public union KeySwapsResult(KeySwapSection[], JasmError);

// WinUI 服务使用的结果联合类型。其载荷类型全部位于 Core，
// 因此联合类型也定义在这里，以便被 JASM.Tests 覆盖。

/// <summary>
/// 设置皮肤覆盖的结果：成功或错误。
/// </summary>
public union SetSkinOverrideResult(Success, JasmError);

/// <summary>
/// 读取模组设置的结果：设置对象或错误。
/// </summary>
public union GetModSettingsResult(ModSettings, JasmError);

/// <summary>
/// 保存按键切换配置的结果：成功或错误。
/// </summary>
public union SaveKeySwapsResult(Success, JasmError);

/// <summary>
/// 读取按键切换配置的结果：配置数组或错误。
/// </summary>
public union GetKeySwapsResult(KeySwapSection[], JasmError);

/// <summary>
/// 启动自更新的结果：成功或一组错误。
/// </summary>
public union StartSelfUpdateResult(Success, JasmError[]);
