using System.Text.Json.Nodes;
using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.Settings;

namespace Movez.Core.Tests.App;

/// <summary>
/// The debug time scale is a tool for watching a day go by in minutes. Whatever happens at 60× is
/// scratch: it is never saved, never written into the real history or state file, and it ends
/// back on wall time with a fresh countdown (UI-10, DECISIONS 85).
/// </summary>
public sealed class DebugTimeScaleTests
{
    private static CoordinatorHarness Harness() => new(WorkingHours.AlwaysOn);

    /// <summary>HistoryData has no value equality, so two are compared as the JSON they save.</summary>
    private static string Json(HistoryData data) => HistoryJson.Encode(data).ToJsonString();

    // Not saved

    [Fact]
    public void testEveryLaunchStartsAtOneTimes()
    {
        var suite = ScratchSettings.Make();
        _ = new SettingsStore(suite)
        {
            DebugTimeScale = 60,
        };

        Assert.Equal(1, new SettingsStore(suite).DebugTimeScale);
    }

    /// <summary>A scale an earlier build saved is dropped rather than read back.</summary>
    [Fact]
    public void testAScaleSavedByAnEarlierBuildIsIgnored()
    {
        var suite = ScratchSettings.Make();
        suite.Write("debugTimeScale", JsonValue.Create(60.0));

        Assert.Equal(1, new SettingsStore(suite).DebugTimeScale);
        Assert.True(suite.Read("debugTimeScale") is null, "and the stale key is removed");
    }

    // Scratch stores

    [Fact]
    public void testAScaledRunWritesNothingToTheRealHistoryOrStateFile()
    {
        var harness = Harness();
        harness.Run(60);
        harness.Coordinator.Deliver([new SchedulerEffect.Persist()]);
        var realHistory = harness.History.Data.Copy();
        var historySaves = harness.HistoryStore.SaveCount;
        var stateSaves = harness.SnapshotStore.SaveCount;

        harness.Coordinator.SetTimeScale(60);
        harness.Coordinator.TakeBreakNow();
        harness.CompleteBreak();
        harness.Run(120);

        Assert.False(ReferenceEquals(harness.Coordinator.History, harness.History), "a scratch history while scaled");
        Assert.True(harness.Coordinator.History.Data.BreakRecords.Count > realHistory.BreakRecords.Count);
        Assert.True(Json(harness.History.Data) == Json(realHistory), "the real history is untouched");
        Assert.True(harness.HistoryStore.SaveCount == historySaves, "and its file is never written");
        Assert.True(harness.SnapshotStore.SaveCount == stateSaves, "nor is the state file");
    }

    /// <summary>
    /// Back at 1×, the real stores come back and the countdown starts again from now: the
    /// scaled run's due times and counters were in a future that never happened.
    /// </summary>
    [Fact]
    public void testReturningToOneTimesRestoresTheRealStoresAndReplansFromNow()
    {
        var harness = Harness();
        harness.Run(20 * 60);
        var doneBefore = harness.Scheduler.Snapshot.DoneToday;

        harness.Coordinator.SetTimeScale(60);
        harness.Coordinator.TakeBreakNow();
        harness.CompleteBreak();
        Assert.Equal(doneBefore + 1, harness.Scheduler.Snapshot.DoneToday);
        harness.Run(600);

        harness.Coordinator.SetTimeScale(1);
        Assert.Same(harness.History, harness.Coordinator.History);
        Assert.Equal("sitting", harness.State.Name);
        Assert.True(harness.Scheduler.Snapshot.DoneToday == doneBefore, "the scaled break was scratch");
        Assert.True(
            harness.Scheduler.Snapshot.SecondsUntilFullBreak(harness.Now) == harness.Scheduler.Config.SitSeconds,
            "a fresh countdown from now");

        // The state file is written again, from real time.
        var saves = harness.SnapshotStore.SaveCount;
        harness.Coordinator.Deliver([new SchedulerEffect.Persist()]);
        harness.Run(60);
        Assert.True(harness.SnapshotStore.SaveCount > saves);
    }

    /// <summary>A break on screen when the scale drops is taken down, not left over a fresh countdown.</summary>
    [Fact]
    public void testABreakOnScreenWhenTheScaleDropsIsTakenDown()
    {
        var harness = Harness();
        harness.Coordinator.SetTimeScale(60);
        harness.Coordinator.TakeBreakNow();
        Assert.NotNull(harness.Coordinator.CurrentBreak);

        harness.Coordinator.SetTimeScale(1);
        Assert.Null(harness.Coordinator.CurrentBreak);
        Assert.Equal("sitting", harness.State.Name);
    }

    // The clock

    [Fact]
    public void testTheSystemClockSnapsBackToWallTimeAtOneTimes()
    {
        var clock = new SystemClock
        {
            TimeScale = 60,
        };
        Thread.Sleep(500);
        Assert.True(
            (clock.Now - DateTimeOffset.Now).TotalSeconds > 20,
            "half a second at 60× is half a minute ahead");

        clock.TimeScale = 1;
        Assert.Equal(0, (clock.Now - DateTimeOffset.Now).TotalSeconds, 0.1);
    }

    [Fact]
    public void testTheTickTimerFollowsTheScale()
    {
        var harness = Harness();
        harness.Coordinator.Start();
        try
        {
            Assert.Equal(AppCoordinator.TickSeconds, harness.Coordinator.TickInterval ?? 0, 0.001);

            harness.Coordinator.SetTimeScale(4);
            Assert.Equal(AppCoordinator.TickSeconds / 4, harness.Coordinator.TickInterval ?? 0, 0.001);
        }
        finally
        {
            harness.Coordinator.Stop();
        }
    }

    // A state file from the future

    /// <summary>
    /// A state file saved by a clock that ran ahead (an earlier build's 60×, or a clock set back by
    /// hand) has due times hours away. Its gap measured as zero, so nothing corrected them.
    /// </summary>
    [Fact]
    public void testAStateFileSavedInTheFutureIsTreatedAsClockSkew()
    {
        var harness = Harness();
        harness.Run(60);
        var snapshot = harness.Scheduler.Snapshot;
        var future = harness.Now.AddSeconds(3 * 3600);
        snapshot.SavedAt = future;
        snapshot.BoutStartedAt = future;
        snapshot.NextFullDueAt = future.AddSeconds(55 * 60);
        harness.SnapshotStore.Save(snapshot);

        harness.Relaunch();
        var remaining = harness.Coordinator.Scheduler.Snapshot.SecondsUntilFullBreak(harness.Now) ?? int.MaxValue;
        Assert.True(remaining <= harness.Coordinator.Scheduler.Config.SitSeconds);
        Assert.True(harness.Coordinator.Scheduler.Snapshot.BoutStartedAt <= harness.Now);
    }
}
