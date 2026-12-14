using Movez.Core.Audio;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.Tests.Scheduler;
using Movez.Core.Tests.Strength;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.Core.Tests.UI;

using Kind = StrengthSessionTimeline.Kind;

/// <summary>What the strength overlay draws at each moment of a break, driven by a <see cref="ManualClock"/>.</summary>
public sealed class StrengthOverlayViewModelTests
{
    private static StrengthOverlayViewModel MakeViewModel(
        ManualClock clock,
        RecordingChimePlayer? chimes = null,
        string thirdSet = "COR-05",
        bool reduceMotion = false) =>
        new(
            StrengthTimelineFixture.StrengthBreak(thirdSet),
            clock.Now,
            clock,
            chimes: chimes ?? new RecordingChimePlayer(),
            snoozesLeft: 2,
            skipsToday: 1,
            reduceMotion: reduceMotion);

    /// <summary>Ticks one second at a time until the overlay shows a segment of <paramref name="kind"/>.</summary>
    private static void Run(StrengthOverlayViewModel viewModel, ManualClock clock, Kind kind)
    {
        var ticks = 0;
        while (viewModel.State.Segment != kind && ticks < 1_000)
        {
            clock.Advance(1);
            viewModel.Tick();
            ticks += 1;
        }
    }

    private static string Name(string id) => StrengthTestSupport.Movement(id).Name;

    // Each segment

    [Fact]
    public void testTheLeadInShowsTheWarmUp()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var state = MakeViewModel(clock).State;

        Assert.Equal("STRENGTH BREAK", state.Eyebrow);
        Assert.Equal(Kind.LeadIn, state.Segment);
        Assert.Equal("Warm-up", state.Kicker);
        Assert.Equal(Name("SQT-02"), state.MovementName);
        Assert.Equal("", state.Dose); // the warm-up has no rep target
        Assert.Null(state.Pacer);
        Assert.Equal("−0:05", state.DiscNumerals);
        Assert.Equal("GET READY", state.DiscLabel);
        Assert.Equal(new TimerDiscMode.LeadIn(), state.DiscMode);
        Assert.Equal("5:34 LEFT", state.HeaderTrailing);
        Assert.Equal(new List<string> { "Warm-up", "Set 1", "Set 2", "Set 3", "Cool-down" }, state.Strip.Select(item => item.Title));
        // Each column names its move under the label, with no /side.
        Assert.Equal(new List<string> { "SQT-02", "PSH-04", "SQT-06", "COR-05", "END-01" }.Select(Name), state.Strip.Select(item => item.Name));
        Assert.Equal(
            new[] { StripItemState.Current, StripItemState.Upcoming, StripItemState.Upcoming, StripItemState.Upcoming, StripItemState.Upcoming },
            state.Strip.Select(item => item.State));
    }

    [Fact]
    public void testTheWarmUpRunsWithNext()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.WarmUp);
        Assert.Equal("Warm-up", viewModel.State.Kicker);
        Assert.Equal("0:30", viewModel.State.DiscNumerals);
        Assert.Equal("NEXT →", viewModel.State.DiscLabel);
        Assert.Equal(new TimerDiscMode.Full(), viewModel.State.DiscMode);
    }

    [Fact]
    public void testTheLeadInBeforeSetOneShowsItsEmptyMeter()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.WarmUp);
        Run(viewModel, clock, Kind.LeadIn);

        var state = viewModel.State;
        Assert.Equal("Set 1 of 3", state.Kicker);
        Assert.Equal(Name("PSH-04"), state.MovementName);
        Assert.Equal("12 reps", state.Dose);
        var pacer = Assert.IsType<RepPacerState>(state.Pacer);
        Assert.Equal(RepPacerState.DirectionKind.Up, pacer.Direction);
        Assert.Equal(RepPacerLevel.Smooth(0), pacer.Level);
        Assert.Equal("Rep 1 of 12", state.Counter);
        Assert.Equal("GET READY", state.DiscLabel);
        Assert.Equal(StripItemState.Current, state.Strip[1].State);
    }

    [Fact]
    public void testASetShowsItsKickerDoseMeterAndDone()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Set(1));
        clock.Advance(7);
        viewModel.Tick();

        var state = viewModel.State;
        Assert.Equal("Set 1 of 3", state.Kicker);
        Assert.Equal("12 reps", state.Dose);
        Assert.Null(state.DoseModifier);
        Assert.Equal("Rep 3 of 12", state.Counter);
        Assert.Equal("DONE", state.DiscLabel);
        Assert.Equal(new TimerDiscMode.Full(), state.DiscMode);
        Assert.Equal("0:34", state.DiscNumerals);
        Assert.Equal(StrengthTestSupport.Movement("PSH-04").Instructions, state.Instruction);
    }

    [Fact]
    public void testTheRestShowsWhatIsNext()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Rest(2));
        clock.Advance(13);
        viewModel.Tick();

        var state = viewModel.State;
        Assert.Equal("Rest", state.Headline);
        Assert.Equal($"Up next: {Name("SQT-06")} · 10 each side", state.UpNext);
        Assert.Equal("Set 2 of 3", state.Kicker);
        Assert.Equal(StrengthTestSupport.Movement("SQT-06").Instructions, state.Instruction);
        Assert.Null(state.Pacer); // a rest has no meter
        Assert.Equal(new TimerDiscMode.LeadIn(), state.DiscMode);
        Assert.Equal("REST", state.DiscLabel);
        Assert.Equal("−0:32", state.DiscNumerals);
        // The next set's column is current during its rest.
        Assert.Equal(
            new[] { StripItemState.Done, StripItemState.Done, StripItemState.Current, StripItemState.Upcoming, StripItemState.Upcoming },
            state.Strip.Select(item => item.State));
        Assert.Equal(0, state.Strip[2].SideIndex);
    }

    [Fact]
    public void testAPerSideSetSwitchesSides()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Set(2));
        Assert.Equal("10 each side", viewModel.State.Dose);
        Assert.Equal(BreakSide.Left, viewModel.State.Side);
        Assert.True(viewModel.State.IsSideBlock);

        clock.Advance(31);
        viewModel.Tick();
        Assert.Equal("Switch sides", viewModel.State.Counter);
        Assert.Equal(BreakSide.Right, viewModel.State.Side);
        Assert.Equal(1, viewModel.State.Strip[2].SideIndex);
        clock.Advance(2);
        viewModel.Tick();
        Assert.Equal("Rep 1 of 10", viewModel.State.Counter);
    }

    [Fact]
    public void testADoseWithModifiersShowsThemOnTheirOwnLine()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Set(3));
        Assert.Equal("12 reps", viewModel.State.Dose);
        Assert.Equal("Alternating · 2 s hold", viewModel.State.DoseModifier);
        clock.Advance(1.5);
        viewModel.Tick();
        Assert.Equal(RepPacerState.DirectionKind.Hold, viewModel.State.Pacer?.Direction);
    }

    [Fact]
    public void testThePerSideCoolDownShowsTheHalfThenNext()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.CoolDown);
        Assert.Equal("Cool-down", viewModel.State.Kicker);
        // The 30 s cool-down runs 15 s a side, whatever the library dose (LIB-16).
        Assert.Equal("15 s each side", viewModel.State.Dose);
        Assert.Equal("THEN RIGHT", viewModel.State.DiscLabel);
        Assert.Equal(new TimerDiscMode.HalfShare(0), viewModel.State.DiscMode);
        clock.Advance(16);
        viewModel.Tick();
        Assert.Equal("NEXT →", viewModel.State.DiscLabel);
        Assert.Equal(new TimerDiscMode.HalfShare(1), viewModel.State.DiscMode);
    }

    // Done, pause and the end

    [Fact]
    public void testDoneMidSetStartsTheRestWithOneChime()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var viewModel = MakeViewModel(clock, chimes);
        Run(viewModel, clock, Kind.Set(1));
        clock.Advance(4);
        viewModel.Tick();

        viewModel.Done();
        viewModel.Done();
        Assert.Equal(Kind.Rest(2), viewModel.State.Segment);
        Assert.Equal("−0:45", viewModel.State.DiscNumerals);
        // One set-end chime for two presses.
        Assert.Equal(new[] { Chime.Transition }, chimes.Played);
    }

    [Fact]
    public void testPauseFreezesTheMeterAndEveryClock()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Set(1));
        // A quarter-second step keeps every time exact, so frozen values compare equal.
        clock.Advance(7.25);
        viewModel.Tick();
        var before = viewModel.State;
        var beforePacer = Assert.IsType<RepPacerState>(before.Pacer);

        viewModel.TogglePause();
        for (var tick = 0; tick < 60; tick++)
        {
            clock.Advance(1);
            viewModel.Tick();
        }
        var paused = viewModel.State;
        var pausedPacer = Assert.IsType<RepPacerState>(paused.Pacer);
        Assert.Equal(beforePacer.Rep, pausedPacer.Rep);
        Assert.Equal(beforePacer.Phase, pausedPacer.Phase);
        Assert.Equal(beforePacer.Level, pausedPacer.Level);
        Assert.Equal(RepPacerState.DirectionKind.Paused, pausedPacer.Direction);
        Assert.Equal(before.Counter, paused.Counter);
        Assert.Equal(before.DiscNumerals, paused.DiscNumerals);
        Assert.Equal(before.DiscProgress, paused.DiscProgress);
        Assert.Equal("PAUSED", paused.DiscLabel);
        Assert.Equal("PAUSED · ENDS IN 4:00", paused.HeaderTrailing);
        Assert.True(paused.IsPaused);

        viewModel.TogglePause();
        // Resume picks up from the same values.
        Assert.Equal(beforePacer, viewModel.State.Pacer);
        Assert.Equal(before.HeaderTrailing, viewModel.State.HeaderTrailing);
        clock.Advance(1.5);
        viewModel.Tick();
        var meter = Assert.IsType<RepPacer>(viewModel.Timeline.Current?.Pacer);
        Assert.Equal(meter.State(7.25 + 1.5), viewModel.State.Pacer);
    }

    /// <summary>
    /// The only chimes are the set ends, the side switches and the completion chime as the break
    /// closes; the meter never sounds a rep.
    /// </summary>
    [Fact]
    public void testNoChimePerRepOnlySetEndsAndSideSwitches()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var viewModel = MakeViewModel(clock, chimes);
        var finished = Array.Empty<int>();
        viewModel.OnFinished = (completed, total, seconds) => finished = new[] { completed, total, seconds };
        var counters = new HashSet<string>();

        while (!viewModel.IsClosed)
        {
            clock.Advance(0.5);
            viewModel.Tick();
            counters.Add(viewModel.State.Counter);
        }

        // The counter moved through every rep.
        Assert.True(counters.IsSupersetOf(new List<string> { "Rep 12 of 12", "Rep 10 of 10", "Switch sides" }));
        // Three set ends, the per-side set's switch and the per-side cool-down's switch, then the
        // completion chime once as the break closes.
        Assert.Equal(Enumerable.Repeat(Chime.Transition, 5).Append(Chime.Completion), chimes.Played);
        // The break closes itself; there is no end screen.
        Assert.True(viewModel.State.IsClosed);
        // Every move done, of five, over the planned 334 s.
        Assert.Equal(new List<int> { 5, 5, 334 }, finished);
    }

    /// <summary>
    /// The overlay sink drops the scheduler's completion chime while the overlay is up, so a break
    /// that runs to its end must play it itself, once (DECISIONS 31).
    /// </summary>
    [Fact]
    public void testABreakThatRunsToItsEndPlaysTheCompletionChimeOnce()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var strengthChimes = new RecordingChimePlayer();
        var strength = MakeViewModel(clock, strengthChimes);
        var lastChimeAtFinish = new List<Chime?>();
        strength.OnFinished = (_, _, _) => lastChimeAtFinish.Add(strengthChimes.Played.Count > 0 ? strengthChimes.Played[^1] : null);
        while (!strength.IsClosed)
        {
            clock.Advance(1);
            strength.Tick();
        }
        strength.Tick();
        Assert.Equal(1, strengthChimes.Count(Chime.Completion));
        Assert.Equal(Chime.Completion, strengthChimes.Played[^1]);
        // The chime plays before the break ends, and it ends once.
        Assert.Equal(new Chime?[] { Chime.Completion }, lastChimeAtFinish);

        var endRangeChimes = new RecordingChimePlayer();
        var endRange = new StrengthOverlayViewModel(
            StrengthTimelineFixture.EndRangeBreak(), clock.Now, clock, chimes: endRangeChimes);
        while (!endRange.IsClosed)
        {
            clock.Advance(1);
            endRange.Tick();
        }
        endRange.Tick();
        Assert.Equal(1, endRangeChimes.Count(Chime.Completion));
        Assert.Equal(Chime.Completion, endRangeChimes.Played[^1]);
    }

    /// <summary>
    /// Each finished part is reported by its index in the break's part order, so the app can record
    /// the part the overlay finished rather than its own position.
    /// </summary>
    [Fact]
    public void testEachFinishedPartIsReportedByItsIndex()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var indices = new List<int>();
        viewModel.OnWorkCompleted = indices.Add;
        while (!viewModel.IsClosed)
        {
            clock.Advance(1);
            viewModel.Tick();
        }
        Assert.Equal(new List<int> { 0, 1, 2, 3, 4 }, indices);
    }

    [Fact]
    public void testReduceMotionGivesASteppedMeter()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock, reduceMotion: true);
        Run(viewModel, clock, Kind.Set(1));
        clock.Advance(7.6);
        viewModel.Tick();
        Assert.Equal(RepPacerLevel.Stepped(2), viewModel.State.Pacer?.Level);
    }

    [Fact]
    public void testASlowMoveSetHasNoMeter()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock, thirdSet: "COR-16");
        Run(viewModel, clock, Kind.Set(3));
        Assert.Null(viewModel.State.Pacer);
        Assert.Equal("", viewModel.State.Counter);
        Assert.Equal("DONE", viewModel.State.DiscLabel);
        Assert.Equal(OverlayState.Clock(StrengthTestSupport.Movement("COR-16").BlockSeconds), viewModel.State.DiscNumerals);
    }

    // End-range

    [Fact]
    public void testAnEndRangeBreakIsTheMovementFlowWithTheDoseLine()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var viewModel = new StrengthOverlayViewModel(
            StrengthTimelineFixture.EndRangeBreak(), clock.Now, clock, chimes: chimes);
        Assert.Equal("STRENGTH BREAK", viewModel.State.Eyebrow);
        Assert.Equal(new List<int> { 1, 2, 3, 4 }, viewModel.State.Strip.Select(item => item.Number));
        Assert.Equal(OverlayViewModel.StripName(Name("END-01"), perSide: true), viewModel.State.Strip[0].Name);
        Assert.Equal("", viewModel.State.Kicker);
        // An end-range block runs a minute, 30 s a side (LIB-16).
        Assert.Equal("30 s each side", viewModel.State.Dose);
        Assert.Equal("GET READY", viewModel.State.DiscLabel);

        Run(viewModel, clock, Kind.Block(1));
        Assert.Equal("THEN RIGHT", viewModel.State.DiscLabel);
        Run(viewModel, clock, Kind.Block(2));
        // The block runs a minute, not the library's 30 s (LIB-16).
        Assert.Equal("60 s", viewModel.State.Dose);
        Assert.Equal("NEXT →", viewModel.State.DiscLabel);
        // The halfway switch, then the next block.
        Assert.Equal(new[] { Chime.Transition, Chime.Transition }, chimes.Played);

        while (!viewModel.IsClosed)
        {
            clock.Advance(1);
            viewModel.Tick();
        }
        // No end state: the overlay closes when the last block ends.
        Assert.True(viewModel.State.IsClosed);
    }

    // A pause that runs out

    /// <summary>
    /// DECISIONS 38 for strength: three of five parts done and paused for five minutes, the break
    /// ends as done, not as snoozed.
    /// </summary>
    [Fact]
    public void testAPauseThatRunsOutAfterTheBreakCountsEndsItAsDone()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        int? finishedWith = null;
        var expired = false;
        viewModel.OnFinished = (completed, _, _) => finishedWith = completed;
        viewModel.OnPauseExpired = () => expired = true;

        var ticks = 0;
        while (viewModel.Timeline.CompletedWork < 3 && ticks < 2_000)
        {
            clock.Advance(1);
            viewModel.Tick();
            ticks += 1;
        }
        // Three of five parts is past the half.
        Assert.True(viewModel.DoneAvailable);
        viewModel.TogglePause();
        clock.Advance(OverlayViewModel.PauseLimitSeconds);
        viewModel.Tick();

        // A break that counts is not snoozed.
        Assert.False(expired);
        Assert.Equal(3, finishedWith);
        Assert.True(viewModel.IsClosed);
    }

    [Fact]
    public void testAPauseThatRunsOutBeforeTheBreakCountsSnoozesIt()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var finished = false;
        var expired = false;
        viewModel.OnFinished = (_, _, _) => finished = true;
        viewModel.OnPauseExpired = () => expired = true;

        clock.Advance(10);
        viewModel.Tick();
        viewModel.TogglePause();
        clock.Advance(OverlayViewModel.PauseLimitSeconds);
        viewModel.Tick();

        Assert.True(expired);
        Assert.False(finished);
    }
}
