using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// Idle, sleep, lock, calls, pauses and working hours: everything that interrupts the sitting
/// countdown, driven through the harness as the Swift suite drives it.
/// </summary>
public sealed class SchedulerInterruptionTests
{
    private const double Minute = 60;

    private static SchedulerCalendar Current => SchedulerCalendar.AutoupdatingCurrent;

    // Idle

    [Fact]
    public void testShortIdleChangesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var due = harness.Snapshot.NextFullDueAt;
        harness.Send(new SchedulerEvent.Idle(120));
        Assert.True(harness.State.IsSitting());
        Assert.Equal(due, harness.Snapshot.NextFullDueAt);
    }

    private static ToastInfo? Toast(SchedulerHarness harness) =>
        harness.Effects.OfType<SchedulerEffect.ShowToast>().Select(effect => effect.Info).FirstOrDefault();

    private static List<AbsenceRecord> Absences(SchedulerHarness harness) =>
        harness.Effects.OfType<SchedulerEffect.RecordAbsence>().Select(effect => effect.Record).ToList();

    private static SchedulerConfig Pausing() => new() { AwayBehaviour = AwayBehaviour.Pause };

    /// <summary>
    /// Reset, the default: any absence past the threshold starts both countdowns again, and is
    /// logged, but it is not a break.
    /// </summary>
    [Fact]
    public void testAKitchenTripResetsBothCountdownsAndIsNotABreak()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var lastBreak = harness.Snapshot.LastCompletedBreakAt;

        harness.Clock.Advance(4 * Minute);
        harness.Send(new SchedulerEvent.Idle(240));
        var away = Assert.IsType<SchedulerState.Away>(harness.State);
        Assert.Equal(harness.Now.AddSeconds(-240), away.Since);

        harness.ClearEffects();
        harness.Send(new SchedulerEvent.Input(0));
        Assert.True(harness.State.IsSitting());
        Assert.Equal(harness.Now, harness.Snapshot.BoutStartedAt);
        Assert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.Equal(harness.Now.AddSeconds(30 * Minute), harness.Snapshot.NextMicroDueAt);
        Assert.True(harness.Snapshot.DoneToday == 0, "an absence is not a break");
        Assert.Equal(lastBreak, harness.Snapshot.LastCompletedBreakAt);

        Assert.Equal(AwayBehaviour.Reset, Toast(harness)?.Behaviour);
        Assert.Equal(240, Toast(harness)?.AwaySeconds);
        Assert.Equal(ToastReversal.WasSitting, Toast(harness)?.Reversal);
        Assert.Equal([new AbsenceRecord(AwayBehaviour.Reset, 240)], Absences(harness));
        Assert.Equal<string>(["recordAbsence(reset)", "showToast", "chime(toast)"], harness.EffectNames.Take(3));
    }

    [Fact]
    public void testALongerAbsenceIsTheSameResetAndStillNotABreak()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Clock.Advance(7 * Minute);
        harness.Send(new SchedulerEvent.Idle(7 * 60));
        harness.ClearEffects();
        harness.Send(new SchedulerEvent.Input(0));

        Assert.True(harness.State.IsSitting());
        Assert.Equal(0, harness.Snapshot.DoneToday);
        Assert.Equal(harness.Now, harness.Snapshot.BoutStartedAt);
        Assert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.Equal(AwayBehaviour.Reset, Toast(harness)?.Behaviour);
        Assert.Single(Absences(harness));
    }

    /// <summary>
    /// Pause: both countdowns stand still while the user is gone and carry on with exactly what
    /// they had.
    /// </summary>
    [Fact]
    public void testPauseHandsBothCountdownsBackWithTheTimeTheyHad()
    {
        var harness = new SchedulerHarness(Pausing());
        harness.Run(10 * Minute);
        var fullLeft = (harness.Snapshot.NextFullDueAt!.Value - harness.Now).TotalSeconds;
        var microLeft = (harness.Snapshot.NextMicroDueAt!.Value - harness.Now).TotalSeconds;

        harness.Clock.Advance(7 * Minute);
        harness.Send(new SchedulerEvent.Idle(7 * 60));
        harness.ClearEffects();
        harness.Send(new SchedulerEvent.Input(0));

        Assert.True(harness.State.IsSitting());
        DateAssert.Equal(harness.Now.AddSeconds(fullLeft), harness.Snapshot.NextFullDueAt);
        DateAssert.Equal(harness.Now.AddSeconds(microLeft), harness.Snapshot.NextMicroDueAt);
        Assert.Equal(0, harness.Snapshot.DoneToday);
        Assert.Equal(AwayBehaviour.Pause, Toast(harness)?.Behaviour);
        Assert.Equal([new AbsenceRecord(AwayBehaviour.Pause, 420)], Absences(harness));
    }

    /// <summary>
    /// The bout moves forward with the due times, so re-planning on a settings change keeps the
    /// countdown the pause handed back.
    /// </summary>
    [Fact]
    public void testASettingsChangeAfterAPauseDoesNotMoveTheCountdown()
    {
        var harness = new SchedulerHarness(Pausing());
        harness.Run(10 * Minute);
        harness.Clock.Advance(7 * Minute);
        harness.Send(new SchedulerEvent.Idle(7 * 60));
        harness.Send(new SchedulerEvent.Input(0));
        var full = harness.Snapshot.NextFullDueAt;
        var micro = harness.Snapshot.NextMicroDueAt;

        var config = Pausing();
        config.WorkingHours = WorkingHours.AlwaysOn;
        config.AwayThresholdSeconds = 240;
        harness.Send(new SchedulerEvent.SettingsChanged(config));
        Assert.Equal(full, harness.Snapshot.NextFullDueAt);
        Assert.Equal(micro, harness.Snapshot.NextMicroDueAt);
    }

    [Fact]
    public void testIWasSittingUndoesAResetExactly()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var before = harness.Snapshot;

        harness.Clock.Advance(7 * Minute);
        harness.Send(new SchedulerEvent.Idle(7 * 60));
        harness.Send(new SchedulerEvent.Input(0));

        harness.Clock.Advance(3);
        harness.Send(new SchedulerEvent.ToastReverse(ToastReversal.WasSitting));
        Assert.Equal(before.DoneToday, harness.Snapshot.DoneToday);
        Assert.Equal(before.BoutStartedAt, harness.Snapshot.BoutStartedAt);
        Assert.Equal(before.NextFullDueAt, harness.Snapshot.NextFullDueAt);
        Assert.Equal(before.NextMicroDueAt, harness.Snapshot.NextMicroDueAt);
        Assert.Equal(before.LastCompletedBreakAt, harness.Snapshot.LastCompletedBreakAt);
        Assert.True(harness.State.IsSitting());
    }

    [Fact]
    public void testIWasSittingUndoesAPauseExactly()
    {
        var harness = new SchedulerHarness(Pausing());
        harness.Run(10 * Minute);
        var before = harness.Snapshot;

        harness.Clock.Advance(7 * Minute);
        harness.Send(new SchedulerEvent.Idle(7 * 60));
        harness.Send(new SchedulerEvent.Input(0));
        Assert.NotEqual(before.NextFullDueAt, harness.Snapshot.NextFullDueAt);

        harness.Clock.Advance(3);
        var effects = harness.Send(new SchedulerEvent.ToastReverse(ToastReversal.WasSitting));
        Assert.Contains(new SchedulerEffect.HideToast(), effects);
        Assert.Equal(before.BoutStartedAt, harness.Snapshot.BoutStartedAt);
        Assert.True(harness.Snapshot.NextFullDueAt == before.NextFullDueAt, "the minutes away count as sitting");
        Assert.Equal(before.NextMicroDueAt, harness.Snapshot.NextMicroDueAt);
        Assert.Equal(before.MicroAnchorAt, harness.Snapshot.MicroAnchorAt);
    }

    [Fact]
    public void testReversalExpiresWithTheToast()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Clock.Advance(7 * Minute);
        harness.Send(new SchedulerEvent.Idle(7 * 60));
        harness.Send(new SchedulerEvent.Input(0));
        var due = harness.Snapshot.NextFullDueAt;

        harness.Clock.Advance(30);
        Assert.Empty(harness.Send(new SchedulerEvent.ToastReverse(ToastReversal.WasSitting)));   // the toast is long gone
        Assert.Equal(due, harness.Snapshot.NextFullDueAt);
    }

    /// <summary>
    /// A closed lid pauses the countdowns too, from when the lid closed to when the machine woke;
    /// the quiet minute after the wake is the user back at the desk.
    /// </summary>
    [Fact]
    public void testALidClosedForTenMinutesPausesTheCountdowns()
    {
        var harness = new SchedulerHarness(Pausing());
        harness.Run(10 * Minute);
        var fullLeft = (harness.Snapshot.NextFullDueAt!.Value - harness.Now).TotalSeconds;
        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(10 * Minute);
        var wokeAt = harness.Now;
        harness.Send(new SchedulerEvent.Wake(600));
        harness.ClearEffects();
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        DateAssert.Equal(wokeAt.AddSeconds(fullLeft), harness.Snapshot.NextFullDueAt);
        Assert.Equal([new AbsenceRecord(AwayBehaviour.Pause, 600)], Absences(harness));
        Assert.Equal(AwayBehaviour.Pause, Toast(harness)?.Behaviour);
    }

    /// <summary>Standby is the same whichever behaviour is chosen: silent, and logged as a reset.</summary>
    [Fact]
    public void testStandbyIsSilentInBothBehavioursAndLoggedAsAReset()
    {
        foreach (var config in new[] { new SchedulerConfig(), Pausing() })
        {
            var harness = new SchedulerHarness(config);
            harness.Run(10 * Minute);
            harness.Clock.Advance(70 * Minute);
            harness.Send(new SchedulerEvent.Idle(70 * 60));
            harness.ClearEffects();
            harness.Send(new SchedulerEvent.Input(0));

            Assert.True(Toast(harness) is null, $"{config.AwayBehaviour}");
            Assert.Equal([new AbsenceRecord(AwayBehaviour.Reset, 70 * 60)], Absences(harness));
            Assert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
            Assert.Equal(0, harness.Snapshot.DoneToday);
        }
    }

    // Sleep, lock and wake

    [Fact]
    public void testSleepDuringABreakInterruptsItAndAShortGapResumesIt()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Clock.Advance(60);

        harness.ClearEffects();
        harness.Send(new SchedulerEvent.Sleep());
        Assert.Contains(new SchedulerEffect.EndFullBreak(new BreakOutcome.Interrupted()), harness.Effects);
        Assert.Contains(new SchedulerEffect.HideHeadsUp(), harness.Effects);
        Assert.Contains(new SchedulerEffect.HideMicro(), harness.Effects);
        Assert.NotNull(harness.Snapshot.InterruptedBreak);

        harness.Clock.Advance(120);
        harness.Send(new SchedulerEvent.Wake(120));
        Assert.IsType<SchedulerState.PostBreakGrace>(harness.State);

        harness.ClearEffects();
        harness.Run(50);
        Assert.DoesNotContain("showHeadsUp", harness.EffectNames);   // nothing fires during the quiet minute
        Assert.DoesNotContain("startFullBreak", harness.EffectNames);

        harness.Run(20);
        Assert.True(harness.State.IsFullBreak(), "the break picks up where it left off");
        Assert.Contains("startFullBreak", harness.EffectNames);
    }

    [Fact]
    public void testALongGapEndsAnInterruptedBreakByTheCompletionRule()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Clock.Advance(3 * Minute);
        harness.Send(new SchedulerEvent.Sleep());

        harness.Clock.Advance(20 * Minute);
        harness.Send(new SchedulerEvent.Wake(1200));
        harness.Run(state => state.IsSitting(), limit: 5 * Minute);

        Assert.True(harness.State.IsSitting(), $"a break that expired while asleep is not resumed, got {harness.State}");
        Assert.True(harness.Snapshot.DoneToday == 1, "three minutes of it counted");
        Assert.Null(harness.Snapshot.InterruptedBreak);
    }

    [Fact]
    public void testAFiveHourGapIsStandby()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSkip());
        Assert.Equal(1, harness.Snapshot.SkipsToday);

        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(5 * 3600);
        harness.Send(new SchedulerEvent.Wake(5 * 3600));
        harness.Run(70);

        Assert.True(harness.State.IsSitting());
        Assert.True(harness.Snapshot.SkipsToday == 1, "the day's counters outlast any absence; only midnight rolls them");
        Assert.Equal(0, harness.Snapshot.DoneToday);
        DateAssert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 12);
    }

    [Fact]
    public void testATenSecondLockChangesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var due = harness.Snapshot.NextFullDueAt;
        var bout = harness.Snapshot.BoutStartedAt;

        harness.Send(new SchedulerEvent.Lock());
        harness.Clock.Advance(10);
        harness.Send(new SchedulerEvent.Unlock(10));
        harness.Run(70);

        Assert.True(harness.State.IsSitting());
        Assert.True(harness.Snapshot.NextFullDueAt == due, "the countdown is exactly where it was");
        Assert.Equal(bout, harness.Snapshot.BoutStartedAt);
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    // Suppression

    [Fact]
    public void testACallDefersTheBreakAndBringsItBackWithABadge()
    {
        var harness = new SchedulerHarness();
        harness.Run(50 * Minute);
        var dueBefore = harness.Snapshot.NextFullDueAt;
        harness.Scheduler.Snapshot.NextMicroDueAt = harness.Now.AddSeconds(2 * Minute);

        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.IsType<SchedulerState.Suppressed>(harness.State);

        harness.ClearEffects();
        harness.Run(10 * Minute);
        var suppressed = Assert.IsType<SchedulerState.Suppressed>(harness.State);
        Assert.True(suppressed.DeferredFullDue is not null, "the break is waiting, not gone");
        Assert.True(harness.Snapshot.NextFullDueAt == dueBefore, "the due time never moved");
        Assert.DoesNotContain("showMicroCountIn", harness.EffectNames);   // no micro-break during a call

        harness.Run(35 * Minute);
        harness.Send(new SchedulerEvent.Signals(SignalSnapshot.Quiet));
        Assert.IsType<SchedulerState.PostBreakGrace>(harness.State);   // the 2 min grace

        harness.Run(130);
        Assert.True(harness.State.IsPendingFull());

        harness.ClearEffects();
        harness.Send(new SchedulerEvent.Input(12));
        var info = harness.Effects.OfType<SchedulerEffect.ShowHeadsUp>().Select(effect => effect.Info).FirstOrDefault();
        Assert.Equal(true, info?.ShowDeferredBadge);
        Assert.Equal(1, info?.MaxSnoozes);
        Assert.Equal(harness.Snapshot.BoutStartedAt, info?.SittingSince);
        Assert.Equal(1, harness.Scheduler.SnoozesLeft);
    }

    [Fact]
    public void testSignalsDoNotInterruptABreakAlreadyOnScreen()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        Assert.Empty(harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { FullscreenActive = true })));
        Assert.True(harness.State.IsFullBreak());
    }

    // Pause

    [Fact]
    public void testPauseHandsBackTheRemainingCountdown()
    {
        var harness = new SchedulerHarness();
        harness.Run(35 * Minute);
        var remaining = (int)((harness.Snapshot.NextFullDueAt - harness.Now)?.TotalSeconds ?? 0);
        Assert.InRange(remaining, (20 * 60) - 2, (20 * 60) + 2);

        harness.ClearEffects();
        harness.Send(new SchedulerEvent.UserPause(30 * 60));
        var paused = Assert.IsType<SchedulerState.Paused>(harness.State);
        Assert.Equal(harness.Now.AddSeconds(30 * Minute), paused.Until);
        Assert.Contains(new SchedulerEffect.PollingChanged(false), harness.Effects);
        Assert.False(harness.Scheduler.PollingRequired);

        harness.Send(new SchedulerEvent.UserExtendPause(15 * 60));
        var extended = Assert.IsType<SchedulerState.Paused>(harness.State);
        Assert.Equal(harness.Now.AddSeconds(45 * Minute), extended.Until);

        harness.ClearEffects();
        harness.Run(state => state.IsSitting(), limit: 60 * Minute);
        Assert.True(harness.State.IsSitting());
        DateAssert.Equal(harness.Now.AddSeconds(remaining), harness.Snapshot.NextFullDueAt, accuracy: 3);
        Assert.Contains(new SchedulerEffect.PollingChanged(true), harness.Effects);
    }

    [Fact]
    public void testResumeAndTakeABreakBothEndAPause()
    {
        var harness = new SchedulerHarness();
        harness.Run(20 * Minute);
        harness.Send(new SchedulerEvent.UserPause(2 * 3600));
        harness.Clock.Advance(Minute);
        harness.Send(new SchedulerEvent.UserResume());
        Assert.True(harness.State.IsSitting());

        harness.Send(new SchedulerEvent.UserPause(2 * 3600));
        harness.Send(new SchedulerEvent.UserTakeBreakNow());
        Assert.True(harness.State.IsFullBreak());
        Assert.True(harness.Scheduler.PollingRequired);
    }

    [Fact]
    public void testFocusFilterPausesAndOnlyLiftsItsOwnPause()
    {
        var harness = new SchedulerHarness();
        harness.Run(20 * Minute);
        harness.Send(new SchedulerEvent.FocusFilter(true));
        Assert.Equal(new SchedulerState.Paused(null), harness.State);

        harness.Send(new SchedulerEvent.FocusFilter(false));
        Assert.True(harness.State.IsSitting());

        harness.Send(new SchedulerEvent.UserPause(3600));
        Assert.Empty(harness.Send(new SchedulerEvent.FocusFilter(false)));   // a hand-set pause outranks Focus
        Assert.IsType<SchedulerState.Paused>(harness.State);
    }

    [Fact]
    public void testRestOfDayPauseRunsToTheEndOfWorkingHours()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard);
        harness.Send(new SchedulerEvent.UserPause(null));
        var paused = Assert.IsType<SchedulerState.Paused>(harness.State);
        var expected = WorkingHours.Standard.EndOfToday(harness.Now, Current);
        Assert.Equal(expected, paused.Until);
    }

    // Working hours

    [Fact]
    public void testSaturdayIsOffHoursUntilAHandStartedSession()
    {
        var saturday = Current.AddingDays(5, SchedulerHarness.MondayMorning);
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: saturday.AddSeconds(101 * Minute));
        harness.Run(10);
        Assert.Equal(new SchedulerState.OffHours(), harness.State);
        Assert.False(harness.Scheduler.PollingRequired);

        var nextStart = harness.Scheduler.NextWorkingStart(harness.Now);
        var weekday = nextStart is { } start ? Current.Weekday(start) : (int?)null;
        Assert.True(weekday == 2, "the next opening is Monday");
        Assert.Equal<int?>(9 * 60, nextStart is { } opening ? WorkingHours.Minutes(opening, Current) : null);

        harness.Send(new SchedulerEvent.UserStartSession());
        Assert.True(harness.State.IsSitting());
        Assert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.True(harness.Scheduler.PollingRequired);

        harness.Send(new SchedulerEvent.UserEndSession());
        Assert.Equal(new SchedulerState.OffHours(), harness.State);
    }

    [Fact]
    public void testAnAdHocSessionEndsAtMidnight()
    {
        var saturday = Current.AddingDays(5, SchedulerHarness.MondayMorning);
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: saturday.AddSeconds(13 * 3600));
        harness.Run(10);
        harness.Send(new SchedulerEvent.UserStartSession());
        Assert.True(harness.Snapshot.AdHocSession);

        harness.Clock.Advance(3 * 3600);
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal(new SchedulerState.OffHours(), harness.State);
        Assert.False(harness.Snapshot.AdHocSession);
    }

    [Fact]
    public void testWorkingHoursStartOpensAFreshInterval()
    {
        // Sunday 09:00 plus 23 hours is Monday 08:00, an hour before the working day opens.
        var sunday = Current.AddingDays(6, SchedulerHarness.MondayMorning);
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: sunday.AddSeconds(23 * 3600));
        harness.Run(10);
        Assert.Equal(new SchedulerState.OffHours(), harness.State);

        harness.Clock.Advance(90 * Minute);
        harness.Send(new SchedulerEvent.Tick());
        Assert.True(harness.State.IsSitting());
        DateAssert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    // Polling

    [Fact]
    public void testPollingIsOffOnlyWhenPausedOrOffHours()
    {
        var harness = new SchedulerHarness();
        Assert.True(harness.Scheduler.PollingRequired);

        harness.Send(new SchedulerEvent.UserPause(3600));
        Assert.False(harness.Scheduler.PollingRequired);
        harness.Send(new SchedulerEvent.UserResume());
        Assert.True(harness.Scheduler.PollingRequired);

        harness.Send(new SchedulerEvent.Idle(400));
        Assert.True(harness.Scheduler.PollingRequired, "away still needs to notice the user coming back");
        harness.Send(new SchedulerEvent.Input(0));

        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.True(harness.Scheduler.PollingRequired, "suppressed still needs to notice the call ending");
    }

    // Evidence

    [Fact]
    public void testWritesSuppressionAndSleepTransitionLogs()
    {
        var suppression = new SchedulerHarness();
        suppression.Run(50 * Minute);
        suppression.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        suppression.Run(40 * Minute);
        suppression.Send(new SchedulerEvent.Signals(SignalSnapshot.Quiet));
        suppression.Run(130);
        suppression.Send(new SchedulerEvent.Input(12));
        RoutineTestSupport.Write(
            "A 40-minute call that starts five minutes before a break is due\n\n"
                + suppression.Snapshot.Transitions.Rendered() + "\n",
            "transition-log-suppression.txt");

        var sleep = new SchedulerHarness();
        sleep.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        sleep.Send(new SchedulerEvent.UserStartNow());
        sleep.Clock.Advance(60);
        sleep.Send(new SchedulerEvent.Sleep());
        sleep.Clock.Advance(2 * Minute);
        sleep.Send(new SchedulerEvent.Wake(120));
        sleep.Run(70);
        RoutineTestSupport.Write(
            "A lid closed one minute into a break and reopened two minutes later\n\n"
                + sleep.Snapshot.Transitions.Rendered() + "\n",
            "transition-log-sleep.txt");

        Assert.True(suppression.Snapshot.Transitions.Count > 3);
        Assert.True(sleep.Snapshot.Transitions.Count > 3);
    }
}
