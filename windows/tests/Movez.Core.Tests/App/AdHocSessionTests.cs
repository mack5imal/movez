using Movez.Core.Scheduler;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.App;

/// <summary>
/// DECISIONS 16: a session started by hand off hours ends at "End session", at midnight, or at a
/// four-hour gap. A break already on screen at midnight is allowed to finish first.
/// </summary>
public sealed class AdHocSessionTests
{
    private const double Minute = 60;

    /// <summary>Saturday afternoon, off hours, with a session started by hand.</summary>
    private static SchedulerHarness SaturdaySession(int hour = 14, int minute = 0)
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: SchedulerHarness.Date(12, hour, minute));
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);
        harness.Send(new SchedulerEvent.UserStartSession());
        Assert.True(harness.Snapshot.AdHocSession);
        return harness;
    }

    [Fact]
    public void testABreakRunningAtMidnightIsAllowedToFinish()
    {
        var harness = SaturdaySession(hour: 23);
        Assert.True(harness.Run(state => state.IsPendingFull(), limit: 60 * Minute));
        harness.Send(new SchedulerEvent.Input(12));
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserStartNow());
        Assert.True(harness.State.IsFullBreak());

        harness.Run(6 * Minute);           // 23:55 plus six minutes is past midnight
        Assert.True(harness.State.IsFullBreak(), $"a break on screen at midnight runs on, got {harness.State}");

        harness.Send(new SchedulerEvent.BreakEnded(5, 5, 325));
        harness.Run(4);
        // And the session ends once it is over.
        Assert.Equal("off_hours", harness.State.Name);
        Assert.False(harness.Snapshot.AdHocSession);
    }

    [Fact]
    public void testAFourHourAbsenceEndsTheSession()
    {
        var harness = SaturdaySession();
        harness.Run(10 * Minute);
        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(5 * 3600);
        harness.Send(new SchedulerEvent.Wake(5 * 3600));
        harness.Run(70);

        Assert.Equal("off_hours", harness.State.Name);
        Assert.False(harness.Snapshot.AdHocSession);
    }

    [Fact]
    public void testAShorterAbsenceKeepsTheSession()
    {
        var harness = SaturdaySession();
        harness.Run(10 * Minute);
        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(2 * 3600);
        harness.Send(new SchedulerEvent.Wake(2 * 3600));
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"two hours is standby, not the end of the session, got {harness.State}");
        Assert.True(harness.Snapshot.AdHocSession);
    }

    [Fact]
    public void testAFourHourLaunchGapEndsTheSession()
    {
        var harness = SaturdaySession();
        harness.Run(10 * Minute);
        // Quit for five hours: the relaunch hands the gap over before any tick runs.
        harness.Clock.Advance(5 * 3600);
        _ = harness.Scheduler.ApplyLaunchGap(5 * 3600, harness.Now);

        Assert.Equal("off_hours", harness.State.Name);
        Assert.False(harness.Snapshot.AdHocSession);
    }
}
