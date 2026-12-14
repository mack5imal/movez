using Movez.Core.Audio;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.UI;

/// <summary>
/// The micro-break panel once its count-in is over: a lead-in before each movement, the side
/// switch, the chimes, and a ring that runs the way the full break's does.
/// </summary>
public sealed class MicroPanelTests
{
    private readonly MovementLibrary library = RoutineTestSupport.Library;
    private readonly DateTimeOffset start = SchedulerHarness.MondayMorning;

    private static PanelViewModel MicroCountIn(ManualClock clock) =>
        new(PanelPhase.MicroCountIn, clock, clock.Now.AddSeconds(21 - 30), 30)
        {
            MicroSeconds = 70,
        };

    // The running micro-break

    private PanelViewModel Running(IReadOnlyList<(string Id, int Seconds)> blocks, ManualClock clock, RecordingChimePlayer chimes)
    {
        var model = MicroCountIn(clock);
        model.Micro = new MicroPanelBreak(new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>(blocks
            .Select(entry => library.Movement(entry.Id) is { } movement ? new RoutineBlock(movement, entry.Seconds) : null)
            .OfType<RoutineBlock>())));
        model.Chimes = chimes;
        model.BeginMicroRunning(clock.Now);
        return model;
    }

    /// <summary>
    /// Both movements are on screen in turn. The panel used to run the first for the whole minute
    /// while history recorded the second as done too.
    /// </summary>
    [Fact]
    public void testATwoMovementMicroBreakShowsBothWithALeadInBetween()
    {
        var clock = new ManualClock(start);
        var chimes = new RecordingChimePlayer();
        var model = Running([("CIR-06", 30), ("EYE-01", 30)], clock, chimes);
        var ended = 0;
        model.Actions.MicroEnded = () => ended += 1;

        model.Tick();
        Assert.Equal("Arm circles", model.Title);
        Assert.Equal("−0:05", model.DiscNumerals);
        Assert.Equal(new TimerDiscMode.LeadIn(), model.DiscMode);
        Assert.True(chimes.Count(Chime.Transition) == 1, "the first movement chimes as it appears, as the second does");

        clock.Advance(5);
        model.Tick();
        Assert.Equal("0:30", model.DiscNumerals);
        Assert.Equal(new TimerDiscMode.Full(), model.DiscMode);

        clock.Advance(30);
        model.Tick();
        // The second movement appears to be read.
        Assert.Equal("Distance gaze (20-20-20)", model.Title);
        Assert.Equal("MOVEMENT MICRO-BREAK", model.Eyebrow);
        Assert.Equal("−0:05", model.DiscNumerals);
        Assert.Equal(new TimerDiscMode.LeadIn(), model.DiscMode);
        Assert.True(chimes.Count(Chime.Transition) == 2, "the chime plays as it appears");

        clock.Advance(5);
        model.Tick();
        Assert.Equal("0:30", model.DiscNumerals);
        Assert.Equal(new TimerDiscMode.Full(), model.DiscMode);
        Assert.Equal(library.Movement("EYE-01")?.Instructions, model.Body);

        clock.Advance(25);
        model.Tick();
        Assert.True(ended == 0, "two halves and two lead-ins run 70 seconds");

        clock.Advance(5);
        model.Tick();
        Assert.Equal(1, ended);
        Assert.True(chimes.Count(Chime.Transition) == 2, "the completion chime is the scheduler's");
    }

    [Fact]
    public void testAPerSideMicroBreakSwitchesSidesHalfway()
    {
        var clock = new ManualClock(start);
        var chimes = new RecordingChimePlayer();
        var model = Running([("HWF-01", 60)], clock, chimes);
        var ended = 0;
        model.Actions.MicroEnded = () => ended += 1;

        Assert.Equal("Wrist flexor stretch", model.Title);
        Assert.Equal(new TimerDiscMode.LeadIn(), model.DiscMode);

        clock.Advance(5);
        model.Tick();
        Assert.True(model.Eyebrow == "MOVEMENT MICRO-BREAK", "the side is no longer in the eyebrow");
        Assert.Equal(new TimerDiscMode.HalfShare(0), model.DiscMode);
        Assert.True(chimes.Count(Chime.Transition) == 1, "the lead-in's chime");

        clock.Advance(29);
        model.Tick();
        Assert.Equal(1, chimes.Count(Chime.Transition));

        clock.Advance(1);
        model.Tick();
        Assert.Equal("MOVEMENT MICRO-BREAK", model.Eyebrow);
        Assert.Equal(new TimerDiscMode.HalfShare(1), model.DiscMode);
        Assert.True(chimes.Count(Chime.Transition) == 2, "the halfway chime");

        clock.Advance(30);
        model.Tick();
        Assert.True(ended == 1, "a single movement runs its lead-in and the minute");
    }

    [Fact]
    public void testOnlyTheMovementsThatRanHalfwayAreRecorded()
    {
        var first = library.Movement("CIR-06");
        var second = library.Movement("EYE-01");
        Assert.NotNull(first);
        Assert.NotNull(second);
        var micro = new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>(
        [
            new RoutineBlock(first, 30),
            new RoutineBlock(second, 30),
        ]));
        Assert.Equal(70, micro.TotalSeconds);
        Assert.Equal(5, micro.StartsAt(0));
        Assert.Equal(40, micro.StartsAt(1));
        // The lead-in is not movement time.
        Assert.Empty(micro.BlocksRun(15).Select(block => block.Movement.Id));
        Assert.Equal(new List<string> { "CIR-06" }, micro.BlocksRun(45).Select(block => block.Movement.Id));
        Assert.Equal(new List<string> { "CIR-06", "EYE-01" }, micro.BlocksRun(55).Select(block => block.Movement.Id));
    }

    /// <summary>
    /// A movement's ring fills as it runs, as the full break's does; only lead-ins and count-ins
    /// drain, counting down to a start.
    /// </summary>
    [Fact]
    public void testTheMicroRingFillsLikeTheFullBreaks()
    {
        var clock = new ManualClock(start);
        var chimes = new RecordingChimePlayer();
        var model = Running([("CIR-06", 30), ("EYE-01", 30)], clock, chimes);
        // A lead-in starts full.
        Assert.Equal(1, model.DiscProgress, 0.01);
        clock.Advance(2.5);
        model.Tick();
        // And drains.
        Assert.Equal(0.5, model.DiscProgress, 0.01);

        clock.Advance(2.5);
        model.Tick();
        // A movement starts empty.
        Assert.Equal(0, model.DiscProgress, 0.01);
        clock.Advance(10);
        model.Tick();
        // And fills.
        Assert.Equal(1.0 / 3.0, model.DiscProgress, 0.01);
    }

    [Fact]
    public void testAPerSideMicroRingFillsEachSide()
    {
        var clock = new ManualClock(start);
        var model = Running([("HWF-01", 60)], clock, new RecordingChimePlayer());
        clock.Advance(5 + 15);
        model.Tick();
        Assert.Equal(BreakSide.Left, model.MicroSide);
        Assert.Equal(0.5, model.DiscProgress, 0.01);
        clock.Advance(10);
        model.Tick();
        // Filling, not draining.
        Assert.Equal(5.0 / 6.0, model.DiscProgress, 0.01);

        clock.Advance(6);
        model.Tick();
        Assert.Equal(BreakSide.Right, model.MicroSide);
        // The right side starts again from empty.
        Assert.Equal(1.0 / 30.0, model.DiscProgress, 0.01);
    }

    [Fact]
    public void testTheSecondMicroSnoozeIsASkip()
    {
        var clock = new ManualClock(start);
        var model = MicroCountIn(clock);
        var snoozes = 0;
        var skips = 0;
        model.Actions.MicroSnooze = () => snoozes += 1;
        model.Actions.MicroSkip = () => skips += 1;

        model.Snooze();
        Assert.Equal(1, snoozes);
        Assert.Equal(0, skips);

        model.Snooze();
        Assert.Equal(1, snoozes);
        Assert.True(skips == 1, "one snooze is the allowance; asking again is a skip");
    }

    [Fact]
    public void testAMicroBreakSkipCarriesNoCount()
    {
        var clock = new ManualClock(start);
        var model = MicroCountIn(clock);
        Assert.Equal("Skip", model.SkipLabel);
        Assert.True(model.ShowSnooze);
    }
}
