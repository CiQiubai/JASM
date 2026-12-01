using GIMI_ModManager.Core.Services.AppLifecycle;

namespace JASM.Tests;

/// <summary>
/// Covers the shutdown state machine that replaced App.OverrideShutdown / IsShuttingDown / ShutdownComplete.
/// The phases are one-way (cleanup cannot be undone) and the critical-section gate is what lets the
/// auto-updater finish replacing its files before shutdown proceeds.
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

        section.Dispose();
        section.Dispose();

        Assert.Equal(0, state.CriticalSectionCount);
    }
}
