using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.Strength;

using Event = StrengthSessionTimeline.TimelineEvent;
using Kind = StrengthSessionTimeline.Kind;

/// <summary>
/// A strength break and an end-range break built by hand from the bundled library, so each test
/// knows every set's dose and length.
/// </summary>
internal static class StrengthTimelineFixture
{
    /// <summary>
    /// Warm-up, then a two-sided rep set ("12 reps"), a per-side rep set ("10/side"), a set with a
    /// hold ("12 reps, alternating, 2 s hold"), then a per-side cool-down.
    /// </summary>
    public static StrengthBreak StrengthBreak(string thirdSet = "COR-05") => new(
        Guid.NewGuid(),
        StrengthDayLetter.DayA,
        new StrengthBlock(StrengthTestSupport.Movement("SQT-02"), StrengthTiming.WarmUpSeconds),
        new ValueList<StrengthSet>(
        [
            new StrengthSet(StrengthTestSupport.Movement("PSH-04"), 1),
            new StrengthSet(StrengthTestSupport.Movement("SQT-06"), 2),
            new StrengthSet(StrengthTestSupport.Movement(thirdSet), 3),
        ]),
        new StrengthBlock(StrengthTestSupport.Movement("END-01"), StrengthTiming.CoolDownSeconds),
        new ValueList<StrengthRelaxation>([]));

    private static readonly string[] EndRangeIds = ["END-01", "END-07", "END-02", "END-13"];

    /// <summary>Four end-range blocks, the first per-side.</summary>
    public static EndRangeBreak EndRangeBreak() => new(
        Guid.NewGuid(),
        new ValueList<StrengthBlock>(EndRangeIds
            .Select(id => new StrengthBlock(StrengthTestSupport.Movement(id), StrengthTiming.EndRangeBlockSeconds))),
        new ValueList<StrengthRelaxation>([]));
}

/// <summary>
/// The strength break's timeline: the order and length of every segment, and what Done, pause and
/// late ticks do to it.
/// </summary>
public sealed class StrengthTimelineTests
{
    private static StrengthSessionTimeline MakeTimeline(ManualClock clock) =>
        new(StrengthTimelineFixture.StrengthBreak(), clock.Now);

    /// <summary>Advances the clock in one-second ticks until the timeline is on a segment of <paramref name="kind"/>.</summary>
    private static void Run(StrengthSessionTimeline timeline, ManualClock clock, Kind kind)
    {
        var guardTicks = 0;
        while (timeline.Current?.Kind != kind && guardTicks < 1_000)
        {
            clock.Advance(1);
            _ = timeline.Update(clock.Now);
            guardTicks += 1;
        }
    }

    // The sequence

    /// <summary>
    /// Lead-in → warm-up → lead-in → set 1 → rest 45 s → set 2 → rest 45 s → set 3 → cool-down →
    /// closed, with each set as long as its dose: reps × 3 s + 5 s, plus 3 s and both sides on a
    /// per-side set, and (3 + hold) s a rep with a hold.
    /// </summary>
    [Fact]
    public void testTheBreakRunsInOrderWithEachSetAsLongAsItsDose()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        var seen = new List<(Kind Kind, double At)> { (timeline.Current!.Kind, 0) };

        while (!timeline.IsClosed)
        {
            clock.Advance(0.5);
            foreach (var @event in timeline.Update(clock.Now))
            {
                if (@event.Value == Event.EventCase.Started)
                {
                    seen.Add((@event.StartedKind, timeline.SegmentStart));
                }
            }
        }

        Assert.Equal(
            [Kind.LeadIn, Kind.WarmUp, Kind.LeadIn, Kind.Set(1), Kind.Rest(2), Kind.Set(2), Kind.Rest(3), Kind.Set(3), Kind.CoolDown],
            seen.Select(item => item.Kind));
        var starts = seen.Select(item => item.At).Append(timeline.TotalSeconds).ToList();
        var lengths = starts.Skip(1).Zip(starts, (next, start) => (int)(next - start));
        var twoSided = 12 * 3 + 5;
        var perSide = 10 * 3 * 2 + 3 + 5;
        var withHold = 12 * (3 + 2) + 5;
        Assert.Equal([5, 30, 5, twoSided, 45, perSide, 45, withHold, 30], lengths);
        Assert.Equal(StrengthTimelineFixture.StrengthBreak().PlannedSeconds, timeline.TotalSeconds);
        Assert.Equal(5, timeline.CompletedWork);
        Assert.True(timeline.IsClosed, "the break closes itself after the cool-down");
    }

    [Fact]
    public void testTheBreakClosesExactlyAsTheCoolDownEnds()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        clock.Advance(timeline.TotalSeconds - 0.1);
        Assert.DoesNotContain(Event.Closed, timeline.Update(clock.Now));
        Assert.Equal(Kind.CoolDown, timeline.Current?.Kind);
        clock.Advance(0.1);
        Assert.Equal(Event.Closed, timeline.Update(clock.Now).Last());
        Assert.Null(timeline.Current);
    }

    /// <summary>One update an hour late walks through every segment at its planned end.</summary>
    [Fact]
    public void testALateUpdateHandsOverAtPlannedEnds()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        clock.Advance(100);
        var events = timeline.Update(clock.Now);
        Assert.Equal(
            [Event.Started(Kind.WarmUp), Event.Started(Kind.LeadIn), Event.Started(Kind.Set(1)), Event.SetEnded(1), Event.Started(Kind.Rest(2))],
            events);
        // 5 + 30 + 5 + 41 = 81 s in, so the rest has 19 s behind it and 26 s left.
        Assert.Equal(26, timeline.SegmentRemaining(clock.Now), 0.001);
    }

    // Done

    [Fact]
    public void testDoneMidSetStartsTheRestAtOnce()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        Run(timeline, clock, Kind.Set(1));
        clock.Advance(10.4);
        _ = timeline.Update(clock.Now);

        var events = timeline.Press(clock.Now);
        Assert.Equal([Event.SetEnded(1), Event.Started(Kind.Rest(2))], events);
        Assert.Equal(Kind.Rest(2), timeline.Current?.Kind);
        Assert.Equal(45, timeline.SegmentRemaining(clock.Now), 0.001);
        Assert.Equal(45 + 68 + 45 + 65 + 30, timeline.BreakRemaining(clock.Now), 0.001);
    }

    [Fact]
    public void testDoneDuringALeadInIsIgnored()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        clock.Advance(2);
        Assert.Empty(timeline.Press(clock.Now));
        Assert.Equal(Kind.LeadIn, timeline.Current?.Kind);
        Assert.Equal(0, timeline.Index);

        Run(timeline, clock, Kind.WarmUp);
        Run(timeline, clock, Kind.LeadIn);
        clock.Advance(1);
        Assert.True(timeline.Press(clock.Now).Count == 0, "the lead-in before set 1 ignores Done too");
        Assert.Equal(Kind.LeadIn, timeline.Current?.Kind);

        // A rest's last five seconds are the next set's lead-in.
        Run(timeline, clock, Kind.Rest(2));
        clock.Advance(41);
        Assert.Empty(timeline.Press(clock.Now));
        Assert.Equal(4, timeline.SegmentRemaining(clock.Now), 0.001);
    }

    [Fact]
    public void testTwoPressesInOneSetAdvanceOnce()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        Run(timeline, clock, Kind.Set(1));
        clock.Advance(5);

        _ = timeline.Press(clock.Now);
        Assert.True(timeline.Press(clock.Now).Count == 0, "a double click is one Done");
        clock.Advance(0.3);
        Assert.True(timeline.Press(clock.Now).Count == 0, "so is Space pressed twice");
        Assert.Equal(Kind.Rest(2), timeline.Current?.Kind);
        Assert.Equal(44.7, timeline.SegmentRemaining(clock.Now), 0.001);
    }

    /// <summary>Done during the rest skips it to the set's lead-in, so the set never starts unannounced.</summary>
    [Fact]
    public void testDoneDuringTheRestSkipsToTheNextSetsLeadIn()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        Run(timeline, clock, Kind.Rest(2));
        clock.Advance(10);

        Assert.Empty(timeline.Press(clock.Now));
        Assert.Equal(Kind.Rest(2), timeline.Current?.Kind);
        Assert.Equal(5, timeline.SegmentRemaining(clock.Now), 0.001);
        clock.Advance(5);
        Assert.Equal([Event.Started(Kind.Set(2))], timeline.Update(clock.Now));
    }

    /// <summary>
    /// A press that lands after the set's clock ran out, before any tick noticed, was aimed at the
    /// set: it ends the set and leaves the rest whole, less only the overrun.
    /// </summary>
    [Fact]
    public void testDoneJustAfterASetRanOutDoesNotSkipTheRest()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        Run(timeline, clock, Kind.Set(1));
        clock.Advance(timeline.Current!.Seconds + 0.5);

        Assert.Equal([Event.SetEnded(1), Event.Started(Kind.Rest(2))], timeline.Press(clock.Now));
        Assert.Equal(Kind.Rest(2), timeline.Current?.Kind);
        Assert.Equal(44.5, timeline.SegmentRemaining(clock.Now), 0.001);
    }

    [Fact]
    public void testDoneOnTheWarmUpAndTheCoolDownMovesOn()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        Run(timeline, clock, Kind.WarmUp);
        clock.Advance(3);
        Assert.Equal([Event.Started(Kind.LeadIn)], timeline.Press(clock.Now));

        Run(timeline, clock, Kind.CoolDown);
        clock.Advance(3);
        Assert.Equal([Event.Closed], timeline.Press(clock.Now));
        Assert.True(timeline.IsClosed);
        Assert.True(timeline.Press(clock.Now).Count == 0, "nothing happens after the break has closed");
    }

    // Pause

    [Fact]
    public void testPauseFreezesEveryClockAndResumeContinues()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        Run(timeline, clock, Kind.Set(2));
        clock.Advance(12.5);
        _ = timeline.Update(clock.Now);
        var elapsed = timeline.Elapsed(clock.Now);
        var segment = timeline.SegmentRemaining(clock.Now);
        var whole = timeline.BreakRemaining(clock.Now);

        timeline.Pause(clock.Now);
        clock.Advance(200);
        Assert.True(timeline.Update(clock.Now).Count == 0, "the side switch due meanwhile waits");
        Assert.True(timeline.Press(clock.Now).Count == 0, "Done does nothing while paused");
        Assert.Equal(elapsed, timeline.Elapsed(clock.Now));
        Assert.Equal(segment, timeline.SegmentRemaining(clock.Now));
        Assert.Equal(whole, timeline.BreakRemaining(clock.Now));

        timeline.Resume(clock.Now);
        Assert.Equal(elapsed, timeline.Elapsed(clock.Now), 0.001);
        clock.Advance(2);
        _ = timeline.Update(clock.Now);
        Assert.Equal(segment - 2, timeline.SegmentRemaining(clock.Now), 0.001);
        Assert.Equal(Kind.Set(2), timeline.Current?.Kind);
    }

    // Sides

    [Fact]
    public void testPerSideSetsAndTheCoolDownSwitchSides()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = MakeTimeline(clock);
        Run(timeline, clock, Kind.Set(2));
        clock.Advance(29);
        Assert.Empty(timeline.Update(clock.Now));
        clock.Advance(1);
        Assert.True(timeline.Update(clock.Now).SequenceEqual([Event.SideSwitched]), "after ten reps on the first side");
        Assert.True(timeline.SideSwitched);

        Run(timeline, clock, Kind.CoolDown);
        Assert.False(timeline.SideSwitched);
        clock.Advance(15);
        Assert.True(timeline.Update(clock.Now).SequenceEqual([Event.SideSwitched]), "halfway through the cool-down");
    }

    // End-range

    [Fact]
    public void testAnEndRangeBreakIsFourBlocksEachAfterItsLeadIn()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var endRange = StrengthTimelineFixture.EndRangeBreak();
        var timeline = new StrengthSessionTimeline(endRange, clock.Now);
        Assert.Equal(
            [Kind.LeadIn, Kind.Block(1), Kind.LeadIn, Kind.Block(2), Kind.LeadIn, Kind.Block(3), Kind.LeadIn, Kind.Block(4)],
            timeline.Segments.Select(segment => segment.Kind));
        Assert.Equal(endRange.PlannedSeconds, timeline.TotalSeconds);

        clock.Advance(2);
        Assert.True(
            timeline.Press(clock.Now).SequenceEqual([Event.Started(Kind.Block(1)), Event.Started(Kind.LeadIn)]),
            "Next in a lead-in passes its block, as in a movement break");
        Assert.Equal(1, timeline.Current?.Column);
        clock.Advance(timeline.TotalSeconds);
        Assert.Equal(Event.Closed, timeline.Update(clock.Now).Last());
        Assert.Equal(4, timeline.CompletedWork);
    }

    /// <summary>
    /// Next pressed after a block's clock ran out, before any tick noticed, was aimed at that block:
    /// it must not also pass the next block and count it as done.
    /// </summary>
    [Fact]
    public void testNextJustAfterAnEndRangeBlockRanOutDoesNotPassTheNextBlock()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var timeline = new StrengthSessionTimeline(StrengthTimelineFixture.EndRangeBreak(), clock.Now);
        Run(timeline, clock, Kind.Block(1));
        clock.Advance(timeline.Current!.Seconds + 0.5);

        Assert.Equal([Event.Started(Kind.LeadIn)], timeline.Press(clock.Now));
        Assert.Equal(Kind.LeadIn, timeline.Current?.Kind);
        Assert.Equal(1, timeline.Current?.Column);
        Assert.True(timeline.CompletedWork == 1, "only the block that ran out counts");
    }

    /// <summary>
    /// A block the builder times shows the time it runs, not the library's: the cool-down runs
    /// 30 s, so 15 s a side, and an end-range block a minute. A rep dose is still shown as it is
    /// (LIB-16).
    /// </summary>
    [Fact]
    public void testTimedBlocksShowTheTimeTheyRunNotTheLibrarys()
    {
        Assert.Equal("25 s/side", StrengthTestSupport.Movement("END-01").Dose);
        Assert.Equal("30 s", StrengthTestSupport.Movement("END-07").Dose);
        var strength = new StrengthSessionTimeline(StrengthTimelineFixture.StrengthBreak(), DateTimeOffset.Now);
        Assert.Equal("15 s/side", strength.Segments[^1].Dose);

        var endRange = new StrengthSessionTimeline(StrengthTimelineFixture.EndRangeBreak(), DateTimeOffset.Now);
        var doses = endRange.Segments.Where(segment => segment.Movement is not null).Select(segment => segment.Dose);
        Assert.Equal(["30 s/side", "60 s", "6/side", "4 reps"], doses);

        Assert.Equal("30 s", new StrengthBlock(StrengthTestSupport.Movement("END-07"), 30).ShownDose);
        Assert.Equal("60 s", new StrengthBlock(StrengthTestSupport.Movement("END-07"), 60).ShownDose);
        Assert.Equal("6/side", new StrengthBlock(StrengthTestSupport.Movement("END-02"), 60).ShownDose);
    }

    /// <summary>A strength micro-break's lone move runs the whole minute, and its panel says so.</summary>
    [Fact]
    public void testAStrengthMicroBlockShowsTheTimeItRuns()
    {
        var block = new StrengthBlock(StrengthTestSupport.Movement("END-07"), 60);
        var panel = new MicroPanelBreak(new StrengthMicroBreak(
            Guid.NewGuid(), new ValueList<StrengthBlock>([block]), new ValueList<StrengthRelaxation>([])));
        Assert.Equal(new DoseText("60 s"), (panel.Moves.Count > 0 ? panel.Moves[0] : null)?.Dose);
    }
}
