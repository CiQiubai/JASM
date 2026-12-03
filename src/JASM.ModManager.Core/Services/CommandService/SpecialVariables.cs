using JASM.ModManager.Core.Services.CommandService.Models;
using System.Diagnostics.CodeAnalysis;

namespace JASM.ModManager.Core.Services.CommandService;

/// <summary>
/// 命令行模板中的特殊变量定义与替换工具。
/// </summary>
public static class SpecialVariables
{
    /// <summary>所有支持的特殊变量占位符。</summary>
    public static IReadOnlyList<string> AllVariables => [TargetPath];


    /// <summary>表示目标路径的占位符。</summary>
    public const string TargetPath = "{{TargetPath}}";


    /// <summary>
    /// 将输入字符串中的特殊变量占位符替换为实际值。
    /// </summary>
    /// <param name="input">原始字符串，可为 <c>null</c>。</param>
    /// <param name="specialVariables">变量取值来源；为 <c>null</c> 或无变量时不作替换。</param>
    /// <returns>替换后的字符串；输入为 <c>null</c> 时返回 <c>null</c>。</returns>
    [return: NotNullIfNotNull(nameof(input))]
    public static string? ReplaceVariables(string? input, SpecialVariablesInput? specialVariables)
    {
        if (input is null)
            return null;

        if (specialVariables is null || !specialVariables.HasAnySpecialVariables())
            return input;

        foreach (var variable in specialVariables.GetSpecialVariables())
        {
            input = input.Replace(variable, specialVariables.GetVariable(variable));
        }

        return input;
    }
}