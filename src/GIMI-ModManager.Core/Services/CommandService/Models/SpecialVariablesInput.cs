namespace GIMI_ModManager.Core.Services.CommandService.Models;

/// <summary>
/// 特殊变量输入的容器：保存变量名到值的映射，供命令执行时进行替换。
/// </summary>
public sealed class SpecialVariablesInput
{
    private readonly Dictionary<string, string?> _variables = [];

    /// <summary>是否为只读；为 <c>true</c> 时禁止设置变量。</summary>
    public bool IsReadOnly { get; internal set; }

    /// <summary>是否已设置任意一个合法特殊变量。</summary>
    public bool HasAnySpecialVariables() =>
        _variables.Any(kv => SpecialVariables.AllVariables.Contains(kv.Key));

    /// <summary>
    /// 判断指定变量是否为合法特殊变量且已设置。
    /// </summary>
    public bool HasSpecialVariable(string variable) =>
        SpecialVariables.AllVariables.Contains(variable) && _variables.ContainsKey(variable);


    // 只读检查的辅助方法。
    private void EnsureNotReadOnly()
    {
        if (IsReadOnly)
            throw new InvalidOperationException("The object is read-only");
    }

    /// <summary>
    /// 设置特殊变量的值。
    /// </summary>
    /// <param name="variable">变量名，必须是受支持的占位符。</param>
    /// <param name="value">变量值。</param>
    /// <exception cref="ArgumentException">变量名不受支持。</exception>
    /// <exception cref="InvalidOperationException">对象处于只读状态。</exception>
    public void SetVariable(string variable, string value)
    {
        if (!SpecialVariables.AllVariables.Contains(variable))
            throw new ArgumentException($"The variable '{variable}' is not a special variable");

        EnsureNotReadOnly();

        _variables[variable] = value;
    }

    /// <summary>
    /// 创建仅包含目标路径变量的输入实例。
    /// </summary>
    /// <param name="targetPath">目标路径值。</param>
    public static SpecialVariablesInput CreateWithTargetPath(string targetPath)
    {
        var input = new SpecialVariablesInput();
        input.SetVariable(SpecialVariables.TargetPath, targetPath);
        return input;
    }

    /// <summary>获取已设置的全部变量名。</summary>
    public IEnumerable<string> GetSpecialVariables()
    {
        return _variables.Keys;
    }

    /// <summary>
    /// 获取指定变量的值。
    /// </summary>
    /// <exception cref="ArgumentException">变量名不受支持或未设置。</exception>
    public string GetVariable(string variable)
    {
        if (!SpecialVariables.AllVariables.Contains(variable))
            throw new ArgumentException($"The variable '{variable}' is not a special variable");

        return _variables[variable] ?? throw new ArgumentException($"The variable '{variable}' is not set");
    }
}