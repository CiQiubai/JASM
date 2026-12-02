using GIMI_ModManager.Core.Contracts.Results;
using GIMI_ModManager.Core.Entities.Mods.Contract;

namespace JASM.Tests;

/// <summary>
/// 验证结果联合类型（<see cref="JasmError"/> 与 Success 等）的行为。
/// </summary>
public class ResultsTests
{
    [Fact]
    public void JasmError_ModNotFound_FormatsMessageWithModId()
    {
        var modId = Guid.NewGuid();

        var error = new JasmError.ModNotFound(modId);

        Assert.Equal($"Could not find mod with id {modId}", error.Message);
        Assert.IsAssignableFrom<JasmError>(error);
    }

    [Fact]
    public void JasmError_Unexpected_CarriesException()
    {
        var exception = new InvalidOperationException("boom");

        var error = new JasmError.Unexpected("Something failed", exception);

        Assert.Equal("Something failed", error.Message);
        Assert.Same(exception, error.Exception);
    }

    [Fact]
    public void TransferModsResult_MatchesArrayCase()
    {
        TransferModsResult failure = new JasmError[] { new JasmError.Unexpected("boom") };
        TransferModsResult success = new Success();

        Assert.True(failure is JasmError[] errors && errors.Length == 1);
        Assert.False(failure is Success);

        Assert.True(success is Success);
        Assert.False(success is JasmError[]);
    }

    [Fact]
    public void Union_Default_ContentsAreNull()
    {
        var result = default(GetModSettingsResult);

        Assert.Null(result.Value);
        Assert.False(result is ModSettings);
        Assert.False(result is JasmError);
    }

    [Fact]
    public void GetModSettingsResult_SwitchExpressionIsExhaustive()
    {
        // 该 switch 没有 default 分支，能编译即证明联合类型的模式匹配是穷尽的。
        static string Describe(GetModSettingsResult result) => result switch
        {
            ModSettings settings => settings.CustomName ?? "unnamed",
            JasmError error => error.Message,
        };

        Assert.Equal("My Mod", Describe(new ModSettings(Guid.NewGuid(), customName: "My Mod")));
        Assert.Equal("boom", Describe(new JasmError.Unexpected("boom")));
    }
}
