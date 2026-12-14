using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>Midnight, crossed while the user is still at the desk.</summary>
/// <remarks>
/// The day-scoped counters and the routine seed all start over. The sitting bout does not: fifteen
/// minutes from a break at 23:45 is fifteen minutes from a break at 00:01.
/// </remarks>
public class SchedulerDayBoundaryTests
{
    private const double Minute = 60;

    /// <summary>Monday 7 September 2026, at whatever time the test needs.</summary>
    private static DateTimeOffset Date(int day = 7, int hour = 0, int minute = 0) => SchedulerHarness.Date(day, hour, minute);

    private static DateTimeOffset LateEvening(int minute = 45) => Date(hour: 23, minute: minute);

    // MARK: - The countdown

    [Fact]
    public void testCrossingMidnightWhileSittingKeepsTheCountdown()
    {
        var harness = new SchedulerHarness(startAt: LateEvening());
        var due = harness.Snapshot.NextFullDueAt;
        var boutStart = harness.Start;

        harness.Run(20 * Minute);

        Assert.True(harness.State.IsSitting());
        DateAssert.Equal(due, harness.Snapshot.NextFullDueAt, accuracy: 2, "midnight must not hand back a fresh fifty-five minutes");
        DateAssert.Equal(boutStart, harness.Start, accuracy: 2, "nor move the bout it is measuring");
    }

    [Fact]
    public void testTheBreakAfterMidnightLandsOnTheOriginalSchedule()
    {
        // Micro-breaks off: they come due every half hour and would be the first thing to interrupt
        // the sitting run, which is not what this test is measuring.
        var config = new SchedulerConfig { MicroEnabled = false };
        var harness = new SchedulerHarness(config, startAt: LateEvening());

        // 23:45 + 55 min = 00:40, with the heads-up a minute before it.
        harness.Run(state => !state.IsSitting(), limit: 90 * Minute);

        Assert.True(harness.State.IsPendingFull() || harness.State.IsHeadsUp(), $"expected the break to come due, got {harness.State}");
        DateAssert.Equal(Date(day: 8, hour: 0, minute: 39), harness.Now, accuracy: 90, "the break belongs at 00:39–00:40, not 01:35");
    }

    [Fact]
    public void testCrossingMidnightRollsTheCountersAndTheDayKey()
    {
        var harness = new SchedulerHarness(startAt: LateEvening(minute: 58));
        harness.Scheduler.Snapshot.DoneToday = 4;
        harness.Scheduler.Snapshot.SkipsToday = 2;
        harness.Scheduler.Snapshot.SnoozedToday = 1;
        harness.Scheduler.Snapshot.LongestBoutSeconds = 3000;
        harness.Scheduler.Snapshot.MicroEmphasisIndex = 3;

        harness.Run(4 * Minute);

        Assert.Equal(0, harness.Snapshot.DoneToday);
        Assert.Equal(0, harness.Snapshot.SkipsToday);
        Assert.Equal(0, harness.Snapshot.SnoozedToday);
        Assert.Equal(0, harness.Snapshot.LongestBoutSeconds);
        Assert.Equal(0, harness.Snapshot.MicroEmphasisIndex);
        Assert.Equal(DayKey.Key(harness.Now, TimeZoneInfo.Local), harness.Snapshot.DayKey);
    }

    // MARK: - Every state outlasts midnight

    [Fact]
    public void testCrossingMidnightDuringABreakLeavesTheBreakOnScreen()
    {
        var harness = new SchedulerHarness(startAt: LateEvening(minute: 58));
        harness.Send(new SchedulerEvent.UserTakeBreakNow());
        var started = Assert.IsType<SchedulerState.FullBreak>(harness.State);
        harness.ClearEffects();

        harness.Run(4 * Minute);

        var still = Assert.IsType<SchedulerState.FullBreak>(harness.State);
        DateAssert.Equal(started.StartedAt, still.StartedAt, accuracy: 2);
        Assert.DoesNotContain("endFullBreak", harness.EffectNames);
    }

    [Fact]
    public void testCrossingMidnightDuringAPauseKeepsThePause()
    {
        var harness = new SchedulerHarness(startAt: LateEvening(minute: 58));
        harness.Send(new SchedulerEvent.UserPause(60 * 60));
        var paused = Assert.IsType<SchedulerState.Paused>(harness.State);
        var held = harness.Snapshot.RemainingAtPauseSeconds;

        harness.Run(4 * Minute);

        var still = Assert.IsType<SchedulerState.Paused>(harness.State);
        DateAssert.Equal(paused.Until, still.Until, accuracy: 2);
        Assert.Equal(held, harness.Snapshot.RemainingAtPauseSeconds);
    }

    [Fact]
    public void testCrossingMidnightWhileAwayKeepsTheAbsence()
    {
        var harness = new SchedulerHarness(startAt: LateEvening(minute: 58));
        harness.Send(new SchedulerEvent.Idle(4 * 60));
        var away = Assert.IsType<SchedulerState.Away>(harness.State);

        harness.Run(4 * Minute);

        var still = Assert.IsType<SchedulerState.Away>(harness.State);
        DateAssert.Equal(away.Since, still.Since, accuracy: 2,
            "the absence must still be measured from when it began, not from midnight");
    }

    [Fact]
    public void testCrossingMidnightDuringACallStillOwesTheBreak()
    {
        var harness = new SchedulerHarness(startAt: LateEvening(minute: 50));
        // The break has to come due *during* the call for there to be anything to defer.
        harness.Send(new SchedulerEvent.UserMakeDueIn(5 * 60));
        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.IsType<SchedulerState.Suppressed>(harness.State);

        harness.Run(20 * Minute);

        Assert.IsType<SchedulerState.Suppressed>(harness.State);
        Assert.True(harness.Snapshot.DeferredFullDueAt is not null,
            "a break deferred by a call is still owed on the other side of midnight");
    }

    [Fact]
    public void testCrossingMidnightKeepsTheSessionTransients()
    {
        var harness = new SchedulerHarness(startAt: LateEvening(minute: 58));
        harness.Scheduler.Snapshot.InterruptedBreak = new InterruptedBreak(
            StartedAt: harness.Now,
            PlannedEnd: harness.Now.AddSeconds(300),
            ElapsedSeconds: 60,
            CompletedBlocks: 1,
            TotalBlocks: 4);
        harness.Scheduler.Snapshot.DeferredFullDueAt = harness.Now.AddSeconds(600);

        harness.Run(4 * Minute);

        Assert.True(harness.Snapshot.InterruptedBreak is not null, "a break interrupted at 23:58 must still be resumable at 00:02");
        Assert.NotNull(harness.Snapshot.DeferredFullDueAt);
    }

    // MARK: - Gaps that cross midnight

    [Fact]
    public void testAMinuteAsleepAcrossMidnightKeepsTheCountdown()
    {
        // The gap itself has to span midnight — that is the case where `shouldResetDay` used to see
        // "a working day opened during the gap" and hand back a fresh fifty-five minutes, because
        // under contiguous hours the day opens at midnight.
        var harness = new SchedulerHarness(startAt: Date(hour: 23, minute: 30));
        harness.Run(29 * Minute);   // 23:59, still the day before
        var due = harness.Snapshot.NextFullDueAt;

        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(90);  // 00:00:30 — asleep across the boundary
        harness.Send(new SchedulerEvent.Wake(90));
        harness.Run(70);

        DateAssert.Equal(due, harness.Snapshot.NextFullDueAt, accuracy: 4, "a minute asleep across a day boundary is not a new day");
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    [Fact]
    public void testSleepingThroughTheStartOfTheWorkingDayStillOpensItFresh()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: Date(day: 8, hour: 8));
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);

        harness.Clock.Set(Date(day: 8, hour: 9, minute: 30));
        harness.Send(new SchedulerEvent.Wake(90 * 60));
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        // Off hours the wake itself changes nothing; the first tick inside working hours opens the
        // day with a fresh interval. Measured from the bout, not from now, which has moved on.
        DateAssert.Equal(harness.Start.AddSeconds(55 * 60), harness.Snapshot.NextFullDueAt, accuracy: 4);
    }

    /// <summary>
    /// A split shift: Monday evening 20:00–23:00, Tuesday 00:30–08:00. A gap this long is standby
    /// whatever else it crossed, so the day it opens into has clean counters.
    /// </summary>
    [Fact]
    public void testAGapAcrossAWorkingDayThatClosedAndReopenedStartsItFresh()
    {
        // WorkingHours.Days is indexed by weekday − 1, so Sunday is 0 and Monday is 1.
        var days = Enumerable.Repeat(DayHours.Off, 7).ToArray();
        days[1] = new DayHours(true, 20 * 60, 23 * 60);   // Monday
        days[2] = new DayHours(true, 30, 8 * 60);         // Tuesday
        var harness = new SchedulerHarness(workingHours: new WorkingHours(days), startAt: Date(hour: 22, minute: 55));
        harness.Send(new SchedulerEvent.Tick());
        Assert.True(harness.State.IsSitting(), $"22:55 on a Monday is inside the evening window, got {harness.State}");
        harness.Scheduler.Snapshot.SkipsToday = 3;

        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Set(Date(day: 8, hour: 0, minute: 45));
        harness.Send(new SchedulerEvent.Wake(110 * 60));   // under four hours
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"00:45 on Tuesday is inside the night window, got {harness.State}");
        Assert.Equal(0, harness.Snapshot.SkipsToday); // the window genuinely closed and reopened, so this is a new working day
    }

    /// <summary>
    /// The one way a gap shorter than the sitting interval can cross the opening of a working day: a
    /// session started by hand before the day opened. Coming back after the opening starts the
    /// working day fresh rather than carrying the early session's counters into it.
    /// </summary>
    [Fact]
    public void testAShortGapAcrossTheOpeningOfTheWorkingDayStartsTheDayFresh()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: Date(hour: 8));
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);
        harness.Send(new SchedulerEvent.UserStartSession());
        Assert.True(harness.State.IsSitting());
        harness.Scheduler.Snapshot.SkipsToday = 3;

        harness.Run(40 * Minute);              // 08:40
        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Set(Date(hour: 9, minute: 10));
        harness.Send(new SchedulerEvent.Wake(30 * 60));   // half an hour, well under the interval
        harness.Run(70);

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.Equal(0, harness.Snapshot.SkipsToday);
        Assert.True(
            harness.Snapshot.Transitions.Transitions.Any(transition => transition.Reason.Contains("new day", StringComparison.Ordinal)),
            "the reset comes from the gap crossing the opening, not from a midnight roll");
    }

    [Fact]
    public void testTheWorkingDayOpensWithCleanCountersAfterMidnightRolledThem()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: Date(hour: 23, minute: 50));
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);
        harness.Scheduler.Snapshot.DoneToday = 5;
        harness.Scheduler.Snapshot.SkipsToday = 2;

        harness.Run(15 * Minute);              // midnight rolls the counters, still off hours
        Assert.Equal("off_hours", harness.State.Name); // the roll must not open the day early
        Assert.Equal(0, harness.Snapshot.DoneToday);
        Assert.Equal(0, harness.Snapshot.SkipsToday);

        harness.Scheduler.Snapshot.InterruptedBreak = new InterruptedBreak(
            StartedAt: harness.Now, PlannedEnd: harness.Now, ElapsedSeconds: 30, CompletedBlocks: 0, TotalBlocks: 4);
        harness.Clock.Set(Date(day: 8, hour: 9));
        harness.Send(new SchedulerEvent.Tick());

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.Equal(0, harness.Snapshot.DoneToday); // the working day opens with clean counters
        Assert.True(harness.Snapshot.InterruptedBreak is null, "a break left over from last night is not resumed this morning");
        DateAssert.Equal(harness.Start.AddSeconds(55 * 60), harness.Snapshot.NextFullDueAt, accuracy: 4);
    }
}
