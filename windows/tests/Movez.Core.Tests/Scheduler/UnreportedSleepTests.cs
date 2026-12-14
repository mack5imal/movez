using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// A wake can arrive with no sleep before it: a missed notification, or a gap only the poll
/// noticed. The sleep path's work still has to be done, or a break stays on screen through the
/// quiet minute and the pause-away countdown has nothing put away to hand back.
/// </summary>
public sealed class UnreportedSleepTests
{
    private const double Minute = 60;

    [Fact]
    public void testAWakeWithNoSleepTakesABreakDownAndKeepsItForTheReturn()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.Input(12));
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Clock.Advance(Minute);

        harness.Clock.Advance(2 * Minute);
        var effects = harness.Send(new SchedulerEvent.Wake(120));

        Assert.True(effects.Contains(new SchedulerEffect.EndFullBreak(new BreakOutcome.Interrupted())),
                    $"the overlay comes down, got {string.Join(", ", effects.Select(effect => effect.Name))}");
        Assert.NotNull(harness.Snapshot.InterruptedBreak);
        Assert.True(Math.Abs((harness.Snapshot.InterruptedBreak?.ElapsedSeconds ?? -1) - 60) <= 2,
                    "and the break counts only the minute before the gap");
    }

    [Fact]
    public void testAWakeWithNoSleepPausesTheCountdownInPauseMode()
    {
        var config = new SchedulerConfig { AwayBehaviour = AwayBehaviour.Pause, MicroEnabled = false };
        var harness = new SchedulerHarness(config);
        harness.Run(10 * Minute);
        var due = harness.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue;

        harness.Clock.Advance(5 * Minute);
        harness.Send(new SchedulerEvent.Wake(5 * 60));
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        DateAssert.Equal(due.AddSeconds(5 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 4,
                         "five minutes away hold the countdown for five minutes");
    }

    [Fact]
    public void testALatePollWithABreakOnScreenLeavesTheBreak()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.Input(12));
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Clock.Advance(15);

        Assert.Empty(harness.Send(new SchedulerEvent.GapDetected(15)));
        Assert.True(harness.State.IsFullBreak());
    }

    [Fact]
    public void testALatePollInsideTheQuietMinuteDoesNotExtendIt()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(10 * Minute);
        harness.Send(new SchedulerEvent.Wake(600));
        var grace = Assert.IsType<SchedulerState.PostBreakGrace>(harness.State);

        harness.Clock.Advance(15);
        Assert.Empty(harness.Send(new SchedulerEvent.GapDetected(15)));
        var after = Assert.IsType<SchedulerState.PostBreakGrace>(harness.State);
        Assert.Equal(grace.Until, after.Until);
    }

    /// <summary>
    /// A four-minute walk with the display set to sleep after two: the absence began at the last
    /// keystroke, so it is four minutes, past the three-minute threshold, and not the two since the
    /// screen went dark.
    /// </summary>
    [Fact]
    public void testADisplayThatSleptFromInactivityDatesTheAbsenceFromTheLastInput()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var age = 0;
        for (var poll = 0; poll < 60; poll++)
        {
            // Two minutes untouched, polled every two seconds.
            harness.Clock.Advance(2);
            age += 2;
            harness.Send(new SchedulerEvent.Input(age));
            harness.Send(new SchedulerEvent.Idle(age));
            harness.Send(new SchedulerEvent.Tick());
        }
        harness.Send(new SchedulerEvent.Sleep());   // the display sleeps
        var away = Assert.IsType<SchedulerState.Away>(harness.State);
        DateAssert.Equal(harness.Now.AddSeconds(-120), away.Since, accuracy: 2);

        harness.Clock.Advance(2 * Minute);
        harness.Send(new SchedulerEvent.Wake(120));
        harness.ClearEffects();
        harness.Run(70);

        Assert.True(harness.Effects.Any(effect => effect is SchedulerEffect.ShowToast),
                    "four minutes away is an absence, and the toast says so");
    }

    /// <summary>A closed lid comes seconds after the last keystroke, so it is dated as it always was.</summary>
    [Fact]
    public void testAClosedLidIsDatedFromWhenItClosed()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute, inputAge: 1);
        harness.Send(new SchedulerEvent.Sleep());
        var away = Assert.IsType<SchedulerState.Away>(harness.State);
        DateAssert.Equal(harness.Now, away.Since, accuracy: 2);
    }
}
