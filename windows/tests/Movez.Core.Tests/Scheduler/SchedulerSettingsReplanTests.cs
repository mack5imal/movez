using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// A settings change re-plans the countdown that is running, by the change it made. It must never
/// bring back a break the user skipped, paused or has just finished, which is what re-planning from
/// the bout start used to do: a skip, a resumed pause and a closed micro-break all move the
/// countdown on without moving the bout.
/// </summary>
public class SchedulerSettingsReplanTests
{
    private const double Minute = 60;

    /// <summary>
    /// A copy of the running config with one unrelated setting changed, the way most clicks in
    /// Settings (focus, equipment, the away threshold) reach the scheduler.
    /// </summary>
    private static SchedulerConfig UnrelatedChange(SchedulerHarness harness)
    {
        var config = harness.Scheduler.Config;
        config.AwayThresholdSeconds += 60;
        return config;
    }

    private static void SkipAtTheHeadsUp(SchedulerHarness harness)
    {
        harness.Run(state => state.IsPendingFull(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.Input(12));
        Assert.True(harness.State.IsHeadsUp(), $"got {harness.State}");
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSkip());
        Assert.True(harness.State.IsSitting());
    }

    [Fact]
    public void testASettingChangedAfterASkipKeepsTheFreshInterval()
    {
        var harness = new SchedulerHarness();
        SkipAtTheHeadsUp(harness);
        var due = harness.Snapshot.NextFullDueAt;

        harness.Run(4 * Minute);
        harness.Send(new SchedulerEvent.SettingsChanged(UnrelatedChange(harness)));
        harness.Run(10);

        Assert.True(harness.State.IsSitting(), $"the skipped break must not come straight back, got {harness.State}");
        DateAssert.Equal(due, harness.Snapshot.NextFullDueAt, message: "an unrelated setting leaves the countdown alone");
    }

    [Fact]
    public void testAPresetChangedAfterASkipMovesTheBreakByTheChange()
    {
        var harness = new SchedulerHarness();
        SkipAtTheHeadsUp(harness);
        var due = harness.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue;

        harness.Run(4 * Minute);
        var longer = harness.Scheduler.Config;
        longer.SitSeconds = 85 * 60;
        harness.Send(new SchedulerEvent.SettingsChanged(longer));

        DateAssert.Equal(due.AddSeconds(30 * Minute), harness.Snapshot.NextFullDueAt,
            message: "thirty minutes more sitting moves the break thirty minutes on");
    }

    [Fact]
    public void testASettingChangedAfterAManualPauseKeepsTheRestoredCountdown()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Send(new SchedulerEvent.UserPause(60 * 60));
        harness.Clock.Advance(60 * Minute);
        harness.Send(new SchedulerEvent.Tick());
        Assert.True(harness.State.IsSitting(), $"the pause ran out, got {harness.State}");
        var due = harness.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue;
        DateAssert.Equal(harness.Now.AddSeconds(45 * Minute), due, accuracy: 4, "the pause hands back the 45 minutes it held");

        harness.Send(new SchedulerEvent.SettingsChanged(UnrelatedChange(harness)));
        harness.Run(10);

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        DateAssert.Equal(due, harness.Snapshot.NextFullDueAt);
    }

    [Fact]
    public void testASettingChangedAfterAMicroBreakDoesNotServeASecondOne()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        harness.Run(state => state.IsSitting(), limit: 5 * Minute);
        var micro = harness.Snapshot.NextMicroDueAt;
        harness.Run(3 * Minute);

        harness.Send(new SchedulerEvent.SettingsChanged(UnrelatedChange(harness)));
        harness.Run(10);

        Assert.True(harness.State.IsSitting(), $"a second micro-break must not start, got {harness.State}");
        DateAssert.Equal(micro, harness.Snapshot.NextMicroDueAt);
    }

    /// <summary>
    /// The case the old behaviour was right about, kept: changing the preset mid-bout keeps the time
    /// already sat, so the break lands where the new preset puts it from the bout start.
    /// </summary>
    [Fact]
    public void testAPresetChangedMidBoutStillCountsTheTimeAlreadySat()
    {
        var harness = new SchedulerHarness();
        harness.Run(20 * Minute);
        var shorter = harness.Scheduler.Config;
        shorter.SitSeconds = 25 * 60;
        shorter.MicroEnabled = false;
        harness.Send(new SchedulerEvent.SettingsChanged(shorter));

        DateAssert.Equal(harness.Start.AddSeconds(25 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.Null(harness.Snapshot.NextMicroDueAt); // micro-breaks switched off
    }

    [Fact]
    public void testTurningMicroBreaksBackOnPlansOneFromNow()
    {
        var harness = new SchedulerHarness();
        var off = harness.Scheduler.Config;
        off.MicroEnabled = false;
        harness.Send(new SchedulerEvent.SettingsChanged(off));
        harness.Run(10 * Minute);

        var on = off;
        on.MicroEnabled = true;
        harness.Send(new SchedulerEvent.SettingsChanged(on));

        DateAssert.Equal(harness.Now.AddSeconds(30 * Minute), harness.Snapshot.NextMicroDueAt,
            message: "a micro-break turned on mid-bout is planned from the change, never in the past");
    }
}
