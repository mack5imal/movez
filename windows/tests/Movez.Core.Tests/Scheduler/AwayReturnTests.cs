using Movez.Core.Audio;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Tests.App;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// Absences and returns, driven the way the real monitors drive them: an input age and an idle
/// reading every two seconds whether or not anyone is at the desk, and several wake notifications
/// for one return, each measuring its gap from a poll that has already run.
/// </summary>
/// <remarks>
/// Every test here is a regression. The first two reproduce the loop that credited a break every
/// two seconds of every absence; the wake tests reproduce the later notification that shrank a
/// twenty-hour absence to nothing and served a break prompt to someone who had just come back.
/// </remarks>
public sealed class AwayReturnTests
{
    private const double Minute = 60;

    /// <summary>One poll, in the order <c>SignalAggregator.poll()</c> sends it, then the tick.</summary>
    private static void Poll(SchedulerHarness harness, int idle)
    {
        harness.Send(new SchedulerEvent.Input(idle));
        harness.Send(new SchedulerEvent.Idle(idle));
        harness.Send(new SchedulerEvent.Tick());
    }

    /// <summary>Advances the clock in two-second polls while the idle age climbs with it.</summary>
    private static int StayAway(SchedulerHarness harness, double seconds, int idleFrom = 0)
    {
        var idle = idleFrom;
        double elapsed = 0;
        while (elapsed < seconds)
        {
            harness.Clock.Advance(2);
            elapsed += 2;
            idle += 2;
            Poll(harness, idle);
        }
        return idle;
    }

    private static int ToastCount(IEnumerable<SchedulerEffect> effects) => effects.Count(effect => effect is SchedulerEffect.ShowToast);

    private static int AbsenceCount(IEnumerable<SchedulerEffect> effects) => effects.Count(effect => effect is SchedulerEffect.RecordAbsence);

    private static bool IsAway(SchedulerState state) => state is SchedulerState.Away;

    private static readonly SchedulerEffect ToastChime = new SchedulerEffect.Chime(Chime.Toast);

    // The credit loop

    [Fact]
    public void testPollingThroughAnAbsenceHandlesItOnceOnReturn()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.ClearEffects();

        _ = StayAway(harness, 30 * Minute);
        Assert.True(IsAway(harness.State), $"got {harness.State}");
        Assert.True(AbsenceCount(harness.Effects) == 0, "nothing is logged while the user is still gone");
        Assert.Equal(0, ToastCount(harness.Effects));

        harness.Clock.Advance(2);
        Poll(harness, 0);

        Assert.True(harness.State.IsSitting());
        Assert.True(harness.Snapshot.DoneToday == 0, "an absence is never a break");
        Assert.Equal(1, AbsenceCount(harness.Effects));
        Assert.Equal(1, ToastCount(harness.Effects));
        Assert.Contains(ToastChime, harness.Effects); // the toast announces itself
        var toast = harness.Effects.OfType<SchedulerEffect.ShowToast>().Select(effect => effect.Info).FirstOrDefault();
        Assert.Equal(15, toast?.SecondsOnScreen);
        Assert.InRange(toast?.AwaySeconds ?? 0, (30 * 60) - 4, (30 * 60) + 4);
    }

    [Fact]
    public void testALatePollWhileAwayIsNotAReturn()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Clock.Advance(6 * Minute);
        harness.Send(new SchedulerEvent.Idle(6 * 60));

        // App Nap throttles a menu-bar agent whose display is off; the poll runs thirty seconds late.
        harness.Clock.Advance(30);
        harness.Send(new SchedulerEvent.GapDetected(30));
        harness.Run(70);

        Assert.True(IsAway(harness.State), $"a late poll is not the user, got {harness.State}");
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    [Fact]
    public void testAnAbsenceCannotBeginBeforeTheLastAbsenceEnded()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.ClearEffects();
        var idle = StayAway(harness, 8 * Minute);
        harness.Clock.Advance(60);
        harness.Send(new SchedulerEvent.Wake(60));
        harness.Run(70);
        Assert.True(AbsenceCount(harness.Effects) == 1, "the machine woke with nobody at it");

        // Still nobody there: the idle clock has not reset, but those minutes were just handled.
        harness.Clock.Advance(2);
        Poll(harness, idle + 132);
        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.Equal(1, AbsenceCount(harness.Effects));
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    // A break the display slept on

    [Fact]
    public void testABreakCutShortByDisplaySleepCountsOnceWhenInputArrivesFirst()
    {
        var harness = BreakInterruptedByDisplaySleep();
        harness.Clock.Advance(10 * Minute);
        Poll(harness, 0);
        harness.Clock.Advance(1);
        harness.Send(new SchedulerEvent.Wake(1));
        harness.Run(70);

        Assert.True(harness.Snapshot.DoneToday == 1, "three minutes of the break counted, exactly once");
        Assert.Null(harness.Snapshot.InterruptedBreak);
        Assert.True(harness.State.IsSitting());
    }

    [Fact]
    public void testABreakCutShortByDisplaySleepCountsOnceWhenTheWakeArrivesFirst()
    {
        var harness = BreakInterruptedByDisplaySleep();
        harness.Clock.Advance(10 * Minute);
        harness.Send(new SchedulerEvent.Wake(1));
        Poll(harness, 0);
        harness.Run(70);

        Assert.Equal(1, harness.Snapshot.DoneToday);
        Assert.Null(harness.Snapshot.InterruptedBreak);
        Assert.True(harness.State.IsSitting());
    }

    private static SchedulerHarness BreakInterruptedByDisplaySleep()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Clock.Advance(3 * Minute);
        harness.Send(new SchedulerEvent.Sleep());
        // The display slept but the machine did not, so the monitors keep polling.
        harness.Clock.Advance(2);
        Poll(harness, 182);
        return harness;
    }

    // Standby

    /// <summary>
    /// The line between a toasted reset and standby is the sitting interval itself, whatever that
    /// interval has been set to. Both are logged; only the shorter one says so.
    /// </summary>
    [Fact]
    public void testJustUnderTheSittingIntervalIsToastedAndJustOverIsStandby()
    {
        var toasted = new SchedulerHarness();
        toasted.Run(10 * Minute);
        toasted.ClearEffects();
        _ = StayAway(toasted, 54 * Minute);
        toasted.Clock.Advance(2);
        Poll(toasted, 0);

        Assert.True(toasted.Snapshot.DoneToday == 0, "54 minutes away is not a break");
        Assert.Equal(1, ToastCount(toasted.Effects));
        Assert.Equal(1, AbsenceCount(toasted.Effects));

        var standby = new SchedulerHarness();
        standby.Run(10 * Minute);
        standby.ClearEffects();
        _ = StayAway(standby, 56 * Minute);
        var back = standby.Now;
        standby.Clock.Advance(2);
        Poll(standby, 0);

        Assert.True(standby.Snapshot.DoneToday == 0, "56 minutes is standby");
        Assert.True(ToastCount(standby.Effects) == 0, "standby says nothing");
        Assert.True(AbsenceCount(standby.Effects) == 1, "but is logged");
        Assert.DoesNotContain(ToastChime, standby.Effects);
        Assert.True(standby.State.IsSitting());
        DateAssert.Equal(back, standby.Snapshot.BoutStartedAt, accuracy: 6, "the countdown starts again");
        DateAssert.Equal(back.AddSeconds(55 * Minute), standby.Snapshot.NextFullDueAt, accuracy: 6);
    }

    [Fact]
    public void testTheStandbyThresholdFollowsThePreset()
    {
        var harness = new SchedulerHarness(SchedulerConfig.From(PresetId.TwentyFiveFive));
        harness.Run(5 * Minute);
        harness.ClearEffects();
        _ = StayAway(harness, 26 * Minute);
        harness.Clock.Advance(2);
        Poll(harness, 0);

        Assert.True(harness.Snapshot.DoneToday == 0, "26 minutes is a whole 25/5 interval");
        Assert.Equal(0, ToastCount(harness.Effects));
        DateAssert.Equal(harness.Now.AddSeconds(25 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 6);
    }

    /// <summary>
    /// The bout the user was in when they left is still time spent sitting, and the longest bout of
    /// the day has to remember it.
    /// </summary>
    [Fact]
    public void testStandbyKeepsTheBoutThatEndedWhenTheUserLeft()
    {
        var harness = new SchedulerHarness();
        harness.Run(40 * Minute);
        _ = StayAway(harness, 90 * Minute);
        harness.Clock.Advance(2);
        Poll(harness, 0);

        Assert.InRange(harness.Snapshot.LongestBoutSeconds, (40 * 60) - 10, (40 * 60) + 10);
    }

    [Fact]
    public void testAnAbsenceRollsTheCountersOnlyWhenItCrossedMidnight()
    {
        var afternoon = new SchedulerHarness(startAt: SchedulerHarness.MondayMorning.AddSeconds(5 * 3600));
        afternoon.Scheduler.Snapshot.SnoozedToday = 3;
        afternoon.Run(2 * Minute);
        _ = StayAway(afternoon, 5 * 3600);
        afternoon.Clock.Advance(2);
        Poll(afternoon, 0);
        Assert.True(afternoon.Snapshot.SnoozedToday == 3, "14:00 to 19:00 is one day");

        var overnight = new SchedulerHarness(startAt: SchedulerHarness.MondayMorning.AddSeconds((14 * 3600) + (30 * 60)));
        overnight.Scheduler.Snapshot.SnoozedToday = 3;
        overnight.Run(2 * Minute);
        _ = StayAway(overnight, 90 * Minute);
        overnight.Clock.Advance(2);
        Poll(overnight, 0);
        Assert.True(overnight.Snapshot.SnoozedToday == 0, "23:30 to 01:00 crosses into a new day");
    }

    /// <summary>
    /// A break that was on screen when the lid closed is resumed only if the user comes back to it.
    /// An hour later there is nothing to come back to.
    /// </summary>
    [Fact]
    public void testStandbyDiscardsABreakTheLidClosedOn()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Clock.Advance(Minute);
        harness.Send(new SchedulerEvent.Sleep());
        Assert.NotNull(harness.Snapshot.InterruptedBreak);

        harness.Clock.Advance(2 * 3600);
        harness.Send(new SchedulerEvent.Wake(2 * 3600));
        harness.Run(70);

        Assert.Null(harness.Snapshot.InterruptedBreak);
        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    /// <summary>
    /// The app was not running at all. It knows nothing about those minutes, so it judges them the
    /// same way it judges a stretch of idle: long enough, and the interval starts again.
    /// </summary>
    [Fact]
    public void testALaunchGapAsLongAsTheIntervalStartsTheIntervalAgain()
    {
        var harness = new SchedulerHarness();
        harness.Scheduler.Snapshot.SkipsToday = 1;
        harness.Run(10 * Minute);
        _ = harness.Scheduler.ApplyLaunchGap(70 * 60, harness.Now);

        DateAssert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 6);
        Assert.True(harness.Snapshot.SkipsToday == 1, "a gap is not a new day");
    }

    [Fact]
    public void testAShortLaunchGapStillOnlyMovesTheCountdownOn()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var due = harness.Snapshot.NextFullDueAt;
        _ = harness.Scheduler.ApplyLaunchGap(20 * 60, harness.Now);

        DateAssert.Equal((due ?? harness.Now).AddSeconds(20 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 2);
    }

    // Display sleep without system sleep

    [Fact]
    public void testThreeHoursWithTheDisplayAsleepIsStandbyWhenInputArrivesFirst()
    {
        var harness = DisplayAsleep(3);
        var back = harness.Now;
        harness.Clock.Advance(2);
        Poll(harness, 0);
        harness.Clock.Advance(1);
        harness.Send(new SchedulerEvent.Wake(1));
        harness.ClearEffects();
        harness.Run(70);

        Assert.True(harness.Snapshot.DoneToday == 0, "three hours away is standby, not a break");
        DateAssert.Equal(back, harness.Snapshot.BoutStartedAt, accuracy: 4, "a fresh bout from the return");
        Assert.DoesNotContain("showToast", harness.EffectNames); // standby says nothing
        Assert.DoesNotContain("showHeadsUp", harness.EffectNames); // no break prompt for someone just back
    }

    [Fact]
    public void testThreeHoursWithTheDisplayAsleepIsStandbyWhenTheWakeArrivesFirst()
    {
        var harness = DisplayAsleep(3);
        harness.Clock.Advance(2);
        harness.Send(new SchedulerEvent.Wake(2));
        Poll(harness, 0);
        harness.ClearEffects();
        harness.Run(70);

        Assert.Equal(0, harness.Snapshot.DoneToday);
        Assert.True(harness.State.IsSitting());
        Assert.True((harness.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue) > harness.Now.AddSeconds(50 * Minute));
        Assert.DoesNotContain("showToast", harness.EffectNames);
        Assert.DoesNotContain("showHeadsUp", harness.EffectNames);
    }

    [Fact]
    public void testFourAndAHalfHoursAwayWithInputFirstIsStandbyAndKeepsTheDay()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Scheduler.Snapshot.SkipsToday = 2;
        _ = StayAway(harness, 4.5 * 3600);
        harness.Clock.Advance(2);
        Poll(harness, 0);

        Assert.True(harness.State.IsSitting());
        Assert.True(harness.Snapshot.SkipsToday == 2, "only midnight ends a day, however long the absence");
        Assert.True(harness.Snapshot.DoneToday == 0, "and an absence is never credited as a break");
        DateAssert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 12);
    }

    private static SchedulerHarness DisplayAsleep(double hours)
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Send(new SchedulerEvent.Sleep());
        _ = StayAway(harness, hours * 3600);
        return harness;
    }

    // Several notifications for one wake

    [Fact]
    public void testALaterWakeNotificationCannotShrinkTheAbsence()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Scheduler.Snapshot.SkipsToday = 2;
        harness.Send(new SchedulerEvent.Sleep());

        harness.Clock.Advance(5 * 3600);
        harness.Send(new SchedulerEvent.Wake(5 * 3600));
        // The monitors have polled by now, so screens-wake and unlock measure almost nothing.
        harness.Clock.Advance(3);
        harness.Send(new SchedulerEvent.Wake(1));
        harness.Clock.Advance(2);
        harness.Send(new SchedulerEvent.Unlock(2));
        harness.ClearEffects();
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.True(harness.Snapshot.SkipsToday == 2, "five hours is standby, and standby keeps the day");
        Assert.True((harness.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue) > harness.Now);
        Assert.DoesNotContain("showHeadsUp", harness.EffectNames);
    }

    [Fact]
    public void testSleepingAgainInsideTheQuietMinuteKeepsTheAbsence()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Scheduler.Snapshot.SkipsToday = 2;
        var left = harness.Now;
        harness.Send(new SchedulerEvent.Sleep());

        harness.Clock.Advance(5 * 3600);
        harness.Send(new SchedulerEvent.Wake(5 * 3600));
        harness.Clock.Advance(20);
        harness.Send(new SchedulerEvent.Sleep());
        var away = Assert.IsType<SchedulerState.Away>(harness.State);
        Assert.True(away.Since == left, "still measured from when the user first left");

        harness.Clock.Advance(60);
        harness.Send(new SchedulerEvent.Wake(3));
        harness.Run(70);
        Assert.Equal(2, harness.Snapshot.SkipsToday);
        Assert.True(harness.State.IsSitting());
    }

    // Wakes that have nothing to resolve

    [Fact]
    public void testAWakeOffHoursChangesNothing()
    {
        var evening = SchedulerHarness.MondayMorning.AddSeconds(11 * 3600);
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: evening);
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);

        Assert.Empty(harness.Send(new SchedulerEvent.Wake(3 * 3600)));
        Assert.True(harness.State.Name == "off_hours", "a wake off hours must not leave the monitors stopped");
    }

    [Fact]
    public void testAnAbsenceThatRanIntoOffHoursLeavesNoStaleDueTimeForTheMorning()
    {
        var lateAfternoon = SchedulerHarness.MondayMorning.AddSeconds((8 * 3600) + (40 * 60));
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: lateAfternoon);
        harness.Send(new SchedulerEvent.Tick());
        harness.Clock.Advance(6 * Minute);
        harness.Send(new SchedulerEvent.Idle(6 * 60));
        Assert.NotNull(harness.Snapshot.DueAtAway);

        harness.Clock.Set(SchedulerHarness.MondayMorning.AddSeconds((9 * 3600) + (5 * 60)));
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);
        Assert.True(harness.Snapshot.DueAtAway is null, "the absence ended with the working day");

        harness.Clock.Set(SchedulerHarness.MondayMorning.AddSeconds((24 * 3600) + (30 * 60)));
        harness.Send(new SchedulerEvent.Tick());
        harness.Send(new SchedulerEvent.Unlock(2));
        harness.ClearEffects();
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.True((harness.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue) > harness.Now);
        Assert.DoesNotContain("showHeadsUp", harness.EffectNames);
    }

    [Fact]
    public void testAnUnlockForAReturnAlreadyHandledLeavesTheHeadsUpAlone()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        var before = harness.State;

        Assert.Empty(harness.Send(new SchedulerEvent.Unlock(2)));
        Assert.Equal(before, harness.State);
    }

    // Evidence of input

    [Fact]
    public void testALockAtTheDebugTimeScaleStaysAwayUntilSomethingIsTouched()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Send(new SchedulerEvent.Lock());

        // At 60x the clock moves a minute for every real second the idle counter moves.
        harness.Clock.Advance(60);
        harness.Send(new SchedulerEvent.Input(1));
        harness.Clock.Advance(60);
        harness.Send(new SchedulerEvent.Input(2));

        Assert.True(IsAway(harness.State), $"got {harness.State}");
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    [Fact]
    public void testATenSecondLockWithInputBeforeTheUnlockChangesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var due = harness.Snapshot.NextFullDueAt;
        var bout = harness.Snapshot.BoutStartedAt;

        harness.Send(new SchedulerEvent.Lock());
        harness.Clock.Advance(2);
        Poll(harness, 2);
        harness.Clock.Advance(8);
        Poll(harness, 0);
        harness.Send(new SchedulerEvent.Unlock(10));
        harness.Run(70);

        Assert.True(harness.State.IsSitting());
        Assert.True(harness.Snapshot.NextFullDueAt == due, "the countdown is exactly where it was");
        Assert.Equal(bout, harness.Snapshot.BoutStartedAt);
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    [Fact]
    public void testARelaunchWhileAwayIsNotAReturn()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        harness.Clock.Advance(6 * Minute);
        harness.Send(new SchedulerEvent.Idle(6 * 60));

        harness.Clock.Advance(10 * Minute);
        _ = harness.Scheduler.ApplyLaunchGap(10 * 60, harness.Now);
        // The system idle counter kept climbing while movez was gone.
        harness.Send(new SchedulerEvent.Input(16 * 60));

        Assert.True(IsAway(harness.State), $"got {harness.State}");
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }
}

/// <summary>
/// The coordinator's half: what reaches history, and what reaches the speaker.
/// </summary>
/// <remarks>
/// <c>testTheToastChimeShipsWithTheApp</c> is skipped: the chime files are not yet embedded in
/// Movez.Core or shipped by Movez.App, so there is nothing for it to find.
/// </remarks>
public sealed class AwayReturnCoordinatorTests
{
    [Fact]
    public void testPollingThroughAnAbsenceWritesOneHistoryRecord()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        harness.Run(10 * 60);

        var idle = 0;
        while (idle < 20 * 60)
        {
            harness.Clock.Advance(2);
            idle += 2;
            harness.Coordinator.Inject(new SchedulerEvent.Input(idle));
            harness.Coordinator.Inject(new SchedulerEvent.Idle(idle));
            harness.Coordinator.Tick();
        }
        Assert.True(harness.History.Data.BreakRecords.Count == 0, "nothing is recorded while the user is gone");

        harness.Clock.Advance(2);
        harness.Coordinator.Inject(new SchedulerEvent.Input(0));

        Assert.Equal<BreakResult>([BreakResult.AwayReset], harness.History.Data.BreakRecords.Select(record => record.Outcome).ToList());
        Assert.Equal(0, harness.History.Stats(harness.Now).Done);
        Assert.Equal(1, harness.Sink.Names.Count(name => name == "showToast"));
        Assert.Equal(1, harness.Sink.Names.Count(name => name == "chime(toast)"));
    }

    [Fact]
    public void testTheToastChimeIsSilentWithSoundsOff()
    {
        var recorder = new RecordingChimePlayer();
        var soundsOn = false;
        var player = new GatedChimePlayer(recorder, isEnabled: () => soundsOn);

        player.Play(Chime.Toast);
        Assert.Empty(recorder.Played);

        soundsOn = true;
        player.Play(Chime.Toast);
        Assert.Equal<Chime>([Chime.Toast], recorder.Played);
    }

    [Fact(Skip = "The chimes (Sources/movez/Resources/Chimes/*.wav) are not yet embedded in Movez.Core or shipped by Movez.App, so there is no Windows counterpart of MovezBundle.resources' Chimes/toast.wav to find; the phase that ships the chimes ports this test.")]
    public void testTheToastChimeShipsWithTheApp()
    {
    }

    /// <summary>A thirty-second lock one minute into a five-minute snooze must not end the snooze.</summary>
    [Fact]
    public void testAShortLockDuringASnoozeKeepsTheSnooze()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull(), limit: 3600);
        harness.Send(new SchedulerEvent.Input(12));
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSnooze());
        var snoozed = Assert.IsType<SchedulerState.Snoozed>(harness.State);

        harness.Clock.Advance(60);
        harness.Send(new SchedulerEvent.Lock());
        harness.Clock.Advance(30);
        harness.Send(new SchedulerEvent.Unlock(30));
        harness.Run(70);

        Assert.False(harness.State.IsHeadsUp(), $"got {harness.State}");
        Assert.False(harness.State.IsPendingFull(), $"got {harness.State}");
        DateAssert.Equal(snoozed.Until, harness.Snapshot.NextFullDueAt, accuracy: 2, "the break waits for the snooze to run out");
    }
}
