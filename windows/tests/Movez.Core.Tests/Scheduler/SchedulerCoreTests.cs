using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Scheduler;

using Scheduler = Movez.Core.Scheduler.Scheduler;

public class SchedulerCoreTests
{
    private const double Minute = 60;

    // MARK: - The core cycle

    [Fact]
    public void testSittingToPendingToHeadsUpToBreak()
    {
        var harness = new SchedulerHarness();
        var start = harness.Start;
        Assert.Equal(start.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);

        harness.Run(state => state.IsPendingFull());
        Assert.True(harness.State.IsPendingFull());
        Assert.True(Math.Abs((harness.Now - start).TotalSeconds - 55 * Minute) < 2);

        harness.ClearEffects();
        harness.Send(new SchedulerEvent.Input(12));
        Assert.True(harness.State.IsHeadsUp());
        Assert.Contains("showHeadsUp", harness.EffectNames);
        Assert.Contains("chime(headsUp)", harness.EffectNames);

        var headsUpAt = harness.Now;
        harness.ClearEffects();
        harness.Run(state => state.IsFullBreak());
        Assert.True(harness.State.IsFullBreak());
        Assert.True(Math.Abs((harness.Now - headsUpAt).TotalSeconds - 60) < 2.5);
        Assert.Contains("startFullBreak", harness.EffectNames);
        Assert.Contains("hideHeadsUp", harness.EffectNames);
    }

    [Fact]
    public void testContinuousInputCapsTheWaitAtSixtySeconds()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull());
        var dueAt = harness.Now;

        harness.Run(90, inputAge: 1);
        Assert.True(harness.State.IsHeadsUp() || harness.State.IsFullBreak());

        var headsUp = harness.Snapshot.Transitions.Transitions.FirstOrDefault(transition => transition.To.IsHeadsUp());
        Assert.NotNull(headsUp);
        var elapsed = (headsUp.At - dueAt).TotalSeconds;
        Assert.True(Math.Abs(elapsed - 60) <= 2, "heads-up should fire at due + 60 s");
    }

    [Fact]
    public void testCompletionAnchorsTheNextBreakToTheEnd()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull());
        harness.Send(new SchedulerEvent.Input(12));
        harness.Run(state => state.IsFullBreak());

        harness.Clock.Advance(4 * Minute);
        var endedAt = harness.Now;
        harness.ClearEffects();
        harness.Send(new SchedulerEvent.BreakEnded(4, 4, 240));

        Assert.True(harness.State.IsSitting());
        Assert.Equal(endedAt.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.Equal(endedAt.AddSeconds(30 * Minute), harness.Snapshot.NextMicroDueAt);
        Assert.Equal(endedAt, harness.Snapshot.BoutStartedAt);
        Assert.Equal(1, harness.Snapshot.DoneToday);
        Assert.Contains("chime(completion)", harness.EffectNames);
    }

    // MARK: - Snooze

    /// <summary>
    /// A break left paused past its limit is snoozed even with no snoozes left: it is coming back,
    /// not being skipped.
    /// </summary>
    [Fact]
    public void testAPauseThatRunsOutSnoozesEvenWithNoneLeft()
    {
        var harness = new SchedulerHarness();
        for (var i = 0; i < 2; i++)
        {
            harness.Run(state => state.IsHeadsUp(), limit: 120 * Minute);
            harness.Clock.Advance(4);
            harness.Send(new SchedulerEvent.UserSnooze());
        }
        harness.Run(state => state.IsHeadsUp());
        harness.Send(new SchedulerEvent.UserStartNow());
        Assert.True(harness.State.IsFullBreak());
        Assert.Equal(0, harness.Scheduler.SnoozesLeft);

        harness.Send(new SchedulerEvent.UserSnooze());
        Assert.True(harness.State.IsFullBreak(), "an ordinary snooze is refused");

        harness.Clock.Advance(300);
        var effects = harness.Send(new SchedulerEvent.OverlayPauseExpired());
        Assert.True(harness.State.IsSnoozed());
        Assert.Contains(new SchedulerEffect.EndFullBreak(new BreakOutcome.Snoozed()), effects);
        Assert.Equal(3, harness.Snapshot.SnoozedToday);
    }

    [Fact]
    public void testAPauseExpiryOutsideABreakDoesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 120 * Minute);
        var effects = harness.Send(new SchedulerEvent.OverlayPauseExpired());
        Assert.Empty(effects);
        Assert.True(harness.State.IsHeadsUp());
    }

    [Fact]
    public void testSnoozeReturnsThroughHeadsUpAndIsCapped()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        Assert.True(harness.State.IsHeadsUp());

        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSnooze());
        var snoozed = Assert.IsType<SchedulerState.Snoozed>(harness.State);
        Assert.Equal(harness.Now.AddSeconds(5 * Minute), snoozed.Until);
        Assert.Equal(1, harness.Snapshot.SnoozedToday);

        harness.Run(state => state.IsHeadsUp());
        Assert.True(harness.State.IsHeadsUp(), "a snooze comes back through the heads-up, not the overlay");

        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSnooze());
        Assert.True(harness.State.IsSnoozed());
        Assert.Equal(2, harness.Snapshot.SnoozedToday);

        harness.Run(state => state.IsHeadsUp());
        harness.Clock.Advance(4);
        var before = harness.State;
        var effects = harness.Send(new SchedulerEvent.UserSnooze());
        Assert.Empty(effects); // a third snooze is refused
        Assert.Equal(before, harness.State);
        Assert.Equal(2, harness.Snapshot.SnoozedToday);
        Assert.Equal(0, harness.Scheduler.SnoozesLeft);
    }

    // MARK: - Skip

    [Fact]
    public void testSkipIsBlockedForThreeSecondsThenReschedules()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        var boutStart = harness.Snapshot.BoutStartedAt;

        Assert.Empty(harness.Send(new SchedulerEvent.UserSkip())); // skip is inert for the first 3 s
        Assert.True(harness.State.IsHeadsUp());
        Assert.Equal(0, harness.Snapshot.SkipsToday);

        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSkip());
        Assert.True(harness.State.IsSitting());
        Assert.Equal(1, harness.Snapshot.SkipsToday);
        Assert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.Equal(boutStart, harness.Snapshot.BoutStartedAt); // skipping does not restart the sitting bout
    }

    [Fact]
    public void testSkipIsBlockedForThreeSecondsInsideTheOverlayToo()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        Assert.True(harness.State.IsFullBreak());

        Assert.Empty(harness.Send(new SchedulerEvent.UserSkip()));
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSkip());
        Assert.True(harness.State.IsSitting());
        Assert.Equal(1, harness.Snapshot.SkipsToday);
    }

    // MARK: - Completion rule

    /// <summary>
    /// The overlay offers Done only once this rule holds (OverlayViewModelTests), so a break that
    /// ends short of it ran out or was left, and is a skip.
    /// </summary>
    [Fact]
    public void testABreakCountsOnlyOnceItMeetsTheCompletionRule()
    {
        var config = new SchedulerConfig();
        Assert.False(Scheduler.MeetsCompletionRule(1, 4, 40, config));
        Assert.True(Scheduler.MeetsCompletionRule(2, 4, 40, config));
        // Half the planned time, lead-ins included: 162 of 325 s.
        Assert.Equal(162, config.CompletionSeconds);
        Assert.False(Scheduler.MeetsCompletionRule(0, 4, 161, config));
        Assert.True(Scheduler.MeetsCompletionRule(0, 4, 162, config));
        Assert.True(Scheduler.MeetsCompletionRule(3, 5, 10, config));

        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());

        harness.Send(new SchedulerEvent.BreakEnded(1, 4, 40));
        Assert.True(harness.State.IsSitting());
        Assert.Equal(1, harness.Snapshot.SkipsToday); // an early exit is recorded as a skip
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    [Fact]
    public void testABreakCountsAtHalfTheBlocks()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Send(new SchedulerEvent.BreakEnded(2, 4, 130));
        Assert.True(harness.State.IsSitting());
        Assert.Equal(1, harness.Snapshot.DoneToday);
        Assert.Equal(0, harness.Snapshot.SkipsToday);
    }

    // MARK: - Longest bout and make due in

    [Fact]
    public void testLongestBoutMeasuresSittingNotBreaks()
    {
        var harness = new SchedulerHarness();
        var boutStart = harness.Snapshot.BoutStartedAt;
        harness.Run(state => state.IsFullBreak(), limit: 90 * Minute);
        var breakStart = harness.Now;
        harness.Clock.Advance(5 * Minute);
        harness.Send(new SchedulerEvent.BreakEnded(4, 4, 300));

        var sitting = (int)(breakStart - boutStart).TotalSeconds;
        Assert.InRange(harness.Snapshot.LongestBoutSeconds, sitting - 4, sitting + 4);
        Assert.True(
            harness.Snapshot.LongestBoutSeconds < (int)(harness.Now - boutStart).TotalSeconds,
            "the five minutes of break are not sitting time");
    }

    [Fact]
    public void testMakeDueInResetsOnlyTheDueTime()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * Minute);
        var boutStart = harness.Snapshot.BoutStartedAt;
        harness.Send(new SchedulerEvent.UserMakeDueIn(5 * 60));
        Assert.Equal(harness.Now.AddSeconds(5 * Minute), harness.Snapshot.NextFullDueAt);
        Assert.Equal(boutStart, harness.Snapshot.BoutStartedAt);
        Assert.Null(harness.Snapshot.NextMicroDueAt); // a micro inside the 10 min quiet zone is dropped
    }

    // MARK: - Transition log

    [Fact]
    public void testTransitionLogKeepsTheLastTwenty()
    {
        var harness = new SchedulerHarness();
        for (var i = 0; i < 12; i++)
        {
            harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
            harness.Send(new SchedulerEvent.UserStartNow());
            harness.Clock.Advance(5 * Minute);
            harness.Send(new SchedulerEvent.BreakEnded(4, 4, 300));
        }
        Assert.Equal(TransitionLog.Capacity, harness.Snapshot.Transitions.Count);
        Assert.Equal(new SchedulerState.Sitting(), harness.Snapshot.Transitions.NewestFirst[0].To);
        foreach (var transition in harness.Snapshot.Transitions.Transitions)
        {
            Assert.False(string.IsNullOrEmpty(transition.Reason));
        }
    }

    [Fact]
    public void testWritesOneFullCycleForEvidence()
    {
        // Micro-breaks off so the evidence shows the core cycle on its own.
        var config = new SchedulerConfig { MicroEnabled = false };
        var harness = new SchedulerHarness(config);
        harness.Run(state => state.IsPendingFull());
        harness.Send(new SchedulerEvent.Input(12));
        harness.Run(state => state.IsFullBreak());
        harness.Clock.Advance(5 * Minute);
        harness.Send(new SchedulerEvent.BreakEnded(4, 4, 300));

        var rendered = harness.Snapshot.Transitions.Rendered();
        RoutineTestSupport.Write(
            "One full 55/5 cycle on a manual clock (ticks every 2 s)\n\n" + rendered + "\n",
            "transition-log-core.txt");
        Assert.Equal<string>(
            ["pending_full", "heads_up", "full_break", "sitting"],
            harness.Snapshot.Transitions.Transitions.Select(transition => transition.To.Name));
    }
}
