using GIMI_ModManager.Core.Services.AppLifecycle;

namespace JASM.Tests;

/// <summary>
/// 覆盖替代 App.OverrideShutdown / IsShuttingDown / ShutdownComplete 的关闭状态机。
/// 各阶段是单向的（清理不可撤销），而临界区门闩用于让自动更新器在关闭流程继续前完成文件替换。
/// </summary>
public class AppLifecycleStateTests
{
    private static AppLifecycleState Create() => new(TimeProvider.System);

    [Fact]
    public void NewState_IsRunning()
    {
        var state = Create();

        Assert.Equal(LifecyclePhase.Running, state.Phase);
        Assert.False(state.IsShuttingDown);
        Assert.False(state.IsShutdownComplete);
        Assert.Equal(0, state.CriticalSectionCount);
    }

    [Fact]
    public async Task TryEnterShutdown_OnlyTheFirstCallerWins()
    {
        var state = Create();

        // 64 个并发调用中只允许一个成功进入关闭流程。
        var results = await Task.WhenAll(
            Enumerable.Range(0, 64).Select(_ => Task.Run(state.TryEnterShutdown)));

        Assert.Equal(1, results.Count(entered => entered));
        Assert.True(state.IsShuttingDown);
        Assert.False(state.IsShutdownComplete);
    }

    [Fact]
    public void MarkCompleted_KeepsShuttingDownSet_AndBlocksFurtherEntries()
    {
        var state = Create();

        state.TryEnterShutdown();
        state.MarkCompleted();

        Assert.Equal(LifecyclePhase.Completed, state.Phase);
        Assert.True(state.IsShuttingDown);
        Assert.True(state.IsShutdownComplete);
        Assert.False(state.TryEnterShutdown());
    }

    [Fact]
    public async Task WaitForCriticalSections_ReturnsImmediately_WhenNoSectionIsOpen()
    {
        var state = Create();

        Assert.True(await state.WaitForCriticalSectionsAsync(TimeSpan.FromMilliseconds(10),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WaitForCriticalSections_BlocksUntilTheSectionIsReleased()
    {
        var state = Create();
        var section = state.EnterCriticalSection();

        var wait = state.WaitForCriticalSectionsAsync(TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);
        Assert.False(wait.IsCompleted);

        section.Dispose();

        Assert.True(await wait);
        Assert.Equal(0, state.CriticalSectionCount);
    }

    [Fact]
    public async Task WaitForCriticalSections_ReturnsFalse_WhenTheTimeoutElapses()
    {
        var state = Create();
        using var section = state.EnterCriticalSection();

        Assert.False(await state.WaitForCriticalSectionsAsync(TimeSpan.FromMilliseconds(50),
            TestContext.Current.CancellationToken));
        Assert.Equal(1, state.CriticalSectionCount);
    }

    [Fact]
    public async Task WaitForCriticalSections_ReturnsTrue_AfterATimeoutOnceTheSectionIsReleased()
    {
        var state = Create();
        var section = state.EnterCriticalSection();

        Assert.False(await state.WaitForCriticalSectionsAsync(TimeSpan.FromMilliseconds(50),
            TestContext.Current.CancellationToken));

        section.Dispose();

        Assert.True(await state.WaitForCriticalSectionsAsync(TimeSpan.FromMilliseconds(50),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ReleasingACriticalSectionTwice_DoesNotCorruptTheCount()
    {
        var state = Create();
        var section = state.EnterCriticalSection();

        // 重复 Dispose 应幂等，计数不能被减成负数。
        section.Dispose();
        section.Dispose();

        Assert.Equal(0, state.CriticalSectionCount);
    }
}
