using Movez.Core.Scheduler;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.App;

/// <summary>The sitting-badge tests' helper, top level so the test class stays the last class in the file.</summary>
internal static class SittingBadgeSupport
{
    public const double Minute = 60;

    /// <summary>Finishes a full break taken now, so that <c>LastCompletedBreakAt</c> is set.</summary>
    public static void CompleteABreak(SchedulerHarness harness)
    {
        harness.Send(new SchedulerEvent.UserTakeBreakNow());
        Assert.True(harness.Run(state => state.IsFullBreak(), limit: 2 * Minute), $"got {harness.State}");
        harness.Run(325);
        harness.Send(new SchedulerEvent.BreakEnded(5, 5, 325));
        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
    }
}

/// <summary>
/// The heads-up's "Sitting for …" counts the current sitting bout. It once counted from the last
/// completed break, which an absence no longer moves, so a morning after a night away read
/// "Sitting for 17 h" although standby had restarted everything (DECISIONS 48).
/// </summary>
public sealed class SittingBadgeTests
{
    private const double Minute = SittingBadgeSupport.Minute;

    [Fact]
    public void testTheBadgeCountsFromTheReturnAfterStandby()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        SittingBadgeSupport.CompleteABreak(harness);
        var lastBreak = harness.Snapshot.LastCompletedBreakAt;
        Assert.NotNull(lastBreak);

        harness.Clock.Advance(60 * Minute);
        harness.Send(new SchedulerEvent.Idle(3600));
        harness.Send(new SchedulerEvent.Input(0));
        var back = harness.Now;
        harness.Run(20 * Minute);

        var info = harness.Scheduler.HeadsUpInfoAt(harness.Now, back);
        Assert.Equal(harness.Snapshot.BoutStartedAt, info.SittingSince);
        DateAssert.Equal(back, info.SittingSince, accuracy: 4);
        Assert.NotEqual(lastBreak.Value, info.SittingSince);
        Assert.Equal(20 * Minute, info.SittingSeconds, 4.0);
    }

    /// <summary>A paused absence shifts the bout forward by its length, so the badge counts desk time only.</summary>
    [Fact]
    public void testTheBadgeLeavesOutAPausedAbsence()
    {
        var config = new SchedulerConfig { AwayBehaviour = AwayBehaviour.Pause };
        var harness = new SchedulerHarness(config);
        harness.Run(10 * Minute);
        SittingBadgeSupport.CompleteABreak(harness);
        harness.Run(10 * Minute);

        harness.Clock.Advance(20 * Minute);
        harness.Send(new SchedulerEvent.Idle(1200));
        harness.Send(new SchedulerEvent.Input(0));
        harness.Run(10 * Minute);

        var info = harness.Scheduler.HeadsUpInfoAt(harness.Now, null);
        Assert.Equal(harness.Snapshot.BoutStartedAt, info.SittingSince);
        // Ten minutes either side of the absence.
        Assert.Equal(20 * Minute, info.SittingSeconds, 4.0);
    }
}
