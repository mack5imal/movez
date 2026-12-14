using Movez.Core.Audio;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.Core.Tests.UI;

using Routine = Movez.Core.Routine.Routine;

/// <summary>The overlay's view model on the four-block routine the handoff draws.</summary>
/// <remarks>
/// <c>testTheRealPlayerLoadsAllThreeChimes</c> is skipped: the real chime player and the chime
/// files belong to the app, which does not ship them yet.
/// </remarks>
public sealed class OverlayViewModelTests
{
    private static MovementLibrary Library => RoutineTestSupport.Library;

    /// <summary>A four-block routine whose second block is per-side: the shape the handoff draws.</summary>
    private static Routine FixtureRoutine()
    {
        var ids = new List<string> { "CIR-02", "FLX-01", "STR-04", "BRE-01" };
        var blocks = ids
            .Select(id => Library.Movement(id))
            .OfType<Movement>()
            .Select(movement => new RoutineBlock(movement, 60));
        return new Routine(Guid.NewGuid(), new ValueList<RoutineBlock>(blocks));
    }

    private static OverlayViewModel MakeViewModel(ManualClock? clock = null, IChimes? chimes = null, bool reduceMotion = false)
    {
        clock ??= new ManualClock(SchedulerHarness.MondayMorning);
        return new OverlayViewModel(
            FixtureRoutine(),
            clock.Now,
            clock,
            chimes: chimes ?? new RecordingChimePlayer(),
            snoozesLeft: 2,
            skipsToday: 1,
            reduceMotion: reduceMotion);
    }

    [Fact]
    public void testFixtureRoutineHasExactlyOnePerSideBlock()
    {
        var routine = FixtureRoutine();
        Assert.Equal(4, routine.Blocks.Count);
        Assert.True(routine.Blocks[1].PerSide, "FLX-01 is a per-side movement");
        Assert.Equal(1, routine.Blocks.Count(block => block.PerSide));
    }

    // Progression

    [Fact]
    public void testNextAdvancesAndRecordsTheBlock()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var recorded = new List<string>();
        viewModel.OnBlockCompleted = (block, _) => recorded.Add(block.Movement.Id);

        Assert.Equal(0, viewModel.BlockIndex);
        viewModel.Next();
        Assert.Equal(1, viewModel.BlockIndex);
        Assert.Equal(1, viewModel.CompletedBlocks);
        Assert.Equal(["CIR-02"], recorded);
        Assert.Equal(StripItemState.Done, viewModel.State.Strip[0].State);
        Assert.Equal(StripItemState.Current, viewModel.State.Strip[1].State);
    }

    [Fact]
    public void testThereIsNoWayBack()
    {
        var viewModel = MakeViewModel();
        viewModel.Next();
        Assert.Equal(1, viewModel.BlockIndex);

        // The design is explicit that the overlay has no Back control. The Mac test reads
        // OverlayView.swift; here every overlay view source of the Windows app is read, whatever it
        // is written in.
        var app = Path.Combine(RoutineTestSupport.RepoRoot, "windows", "src", "Movez.App");
        var views = Directory.Exists(app)
            ? Directory.EnumerateFiles(app, "OverlayView*", SearchOption.AllDirectories)
                .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj"))
            : [];
        foreach (var view in views)
        {
            var source = File.ReadAllText(view);
            var backMentions = source.Split("Back").Length - 1;
            Assert.True(backMentions == 0, $"{Path.GetFileName(view)} should not mention Back at all");
        }
    }

    [Fact]
    public void testTheLastBlockEndsTheBreak()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var viewModel = MakeViewModel(clock, chimes);
        (int Completed, int Total)? finished = null;
        viewModel.OnFinished = (completed, total, _) => finished = (completed, total);

        for (var press = 0; press < 4; press++)
        {
            clock.Advance(60);
            viewModel.Next();
        }
        Assert.Equal(OverlayPhase.Complete, viewModel.Phase);
        Assert.Equal(4, finished?.Completed);
        Assert.Equal(4, finished?.Total);
        Assert.True(viewModel.State.Strip.All(item => item.State == StripItemState.Done));
    }

    [Fact]
    public void testTicksAdvanceWhenABlockRunsOut()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        clock.Advance(5 + 30);
        viewModel.Tick();
        Assert.Equal(0, viewModel.BlockIndex);
        Assert.Equal("0:30", viewModel.State.DiscNumerals);

        clock.Advance(30);
        viewModel.Tick();
        Assert.True(viewModel.BlockIndex == 1, "the block ran out");
    }

    // Lead-in

    /// <summary>
    /// Every movement, the first included, opens with five seconds to read it before its clock
    /// starts, on a hollow disc counting down with a minus.
    /// </summary>
    [Fact]
    public void testEveryMovementOpensWithAFiveSecondLeadIn()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);

        Assert.True(viewModel.IsLeadIn);
        Assert.Equal("−0:05", viewModel.State.DiscNumerals);
        Assert.Equal(new TimerDiscMode.LeadIn(), viewModel.State.DiscMode);
        Assert.Equal("GET READY", viewModel.State.DiscLabel);
        Assert.Equal("March in place", viewModel.State.MovementName);

        clock.Advance(4);
        viewModel.Tick();
        Assert.Equal("−0:01", viewModel.State.DiscNumerals);

        clock.Advance(1);
        viewModel.Tick();
        Assert.False(viewModel.IsLeadIn);
        Assert.Equal("1:00", viewModel.State.DiscNumerals);
        Assert.Equal(new TimerDiscMode.Full(), viewModel.State.DiscMode);
        Assert.Equal("NEXT →", viewModel.State.DiscLabel);

        viewModel.Next();
        Assert.True(viewModel.IsLeadIn, "the next movement opens with its own lead-in");
        Assert.Equal("−0:05", viewModel.State.DiscNumerals);
        Assert.Equal(new TimerDiscMode.LeadIn(), viewModel.State.DiscMode);
    }

    [Fact]
    public void testNextDuringALeadInGoesToTheNextMovement()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        clock.Advance(2);
        viewModel.Next();
        Assert.Equal(1, viewModel.BlockIndex);
        Assert.True(viewModel.CompletedBlocks == 1, "as Next always has, it counts the movement");
    }

    [Fact]
    public void testTheBreakIsFiveMovementsAndFiveLeadIns()
    {
        var routine = RoutineTestSupport.Routine(1);
        Assert.Equal(5 * (60 + 5), routine.TotalSeconds);
        Assert.Equal(new SchedulerConfig().BreakSeconds, routine.TotalSeconds);

        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = new OverlayViewModel(routine, clock.Now, clock);
        Assert.Equal("5:25 LEFT", viewModel.State.HeaderTrailing);
    }

    // Per-side blocks

    [Fact]
    public void testSideSwitchesAtTheHalfwayChime()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var viewModel = MakeViewModel(clock, chimes);
        viewModel.Next();
        chimes.Clear();

        Assert.Equal(BreakSide.Left, viewModel.Side);
        Assert.Equal(0, viewModel.State.Strip[1].SideIndex);
        clock.Advance(5);
        viewModel.Tick();
        Assert.Equal("THEN RIGHT", viewModel.State.DiscLabel);
        Assert.Equal(new TimerDiscMode.HalfShare(0), viewModel.State.DiscMode);

        clock.Advance(29);
        viewModel.Tick();
        Assert.Equal(BreakSide.Left, viewModel.Side);
        Assert.Equal(0, chimes.Count(Chime.Transition));

        clock.Advance(1);
        viewModel.Tick();
        Assert.Equal(BreakSide.Right, viewModel.Side);
        Assert.True(chimes.Count(Chime.Transition) == 1, "the halfway chime");
        Assert.Equal("NEXT →", viewModel.State.DiscLabel);
        Assert.Equal(new TimerDiscMode.HalfShare(1), viewModel.State.DiscMode);
        Assert.Equal(1, viewModel.State.Strip[1].SideIndex);
    }

    [Fact]
    public void testTheRingShowsOnlyTheHalfsShare()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        viewModel.Next();

        clock.Advance(5 + 15);
        viewModel.Tick();
        Assert.Equal(0.5, viewModel.State.DiscProgress, 0.02);

        clock.Advance(30);
        viewModel.Tick();
        Assert.Equal(BreakSide.Right, viewModel.Side);
        Assert.Equal(0.5, viewModel.State.DiscProgress, 0.05);
    }

    // The instruction

    [Fact]
    public void testTheInstructionIsAlwaysOnScreen()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        for (var block = 0; block < viewModel.TotalBlocks; block++)
        {
            Assert.Equal(viewModel.Block?.Movement.Instructions, viewModel.State.Instruction);
            Assert.False(string.IsNullOrEmpty(viewModel.State.Instruction));
            viewModel.Next();
        }
    }

    // Snooze, done and skip

    [Fact]
    public void testSnoozeBecomesDoneHalfwayThrough()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var snoozed = 0;
        viewModel.OnSnooze = () => snoozed += 1;

        Assert.True(viewModel.State.SnoozeAvailable);
        Assert.False(viewModel.State.DoneAvailable);
        clock.Advance(4);
        viewModel.Snooze();
        Assert.Equal(1, snoozed);

        // Two of four blocks is half the break.
        viewModel.Next();
        clock.Advance(2);
        viewModel.Next();
        Assert.True(viewModel.State.DoneAvailable);
        Assert.False(viewModel.State.SnoozeAvailable, "Done replaces Snooze once the break counts");

        viewModel.Snooze();
        Assert.True(snoozed == 1, "snoozing is refused once Done is offered");
    }

    [Fact]
    public void testSkipIsInertForThreeSeconds()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var skipped = 0;
        viewModel.OnSkip = () => skipped += 1;

        Assert.False(viewModel.State.SkipEnabled);
        viewModel.Skip();
        Assert.Equal(0, skipped);

        clock.Advance(3);
        viewModel.Refresh();
        Assert.True(viewModel.State.SkipEnabled);
        viewModel.Skip();
        Assert.Equal(1, skipped);
        Assert.Equal("Skip · 1 today", viewModel.State.SkipLabel);
    }

    /// <summary>The delay is the scheduler's, so Skip never lights up before the scheduler would take it.</summary>
    [Fact]
    public void testSkipWaitsForTheSchedulersDelay()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var config = new SchedulerConfig { SkipDelaySeconds = 10 };
        var viewModel = new OverlayViewModel(FixtureRoutine(), clock.Now, clock, config);
        clock.Advance(9);
        viewModel.Refresh();
        Assert.False(viewModel.State.SkipEnabled);
        clock.Advance(1);
        viewModel.Refresh();
        Assert.True(viewModel.State.SkipEnabled);
    }

    [Fact]
    public void testDoneIsRefusedUntilTheBreakCounts()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var finished = 0;
        viewModel.OnFinished = (_, _, _) => finished += 1;

        viewModel.Done();
        Assert.Equal(0, finished);
        Assert.Equal(OverlayPhase.Running, viewModel.Phase);

        viewModel.Next();
        clock.Advance(2);
        viewModel.Next();
        viewModel.Done();
        Assert.Equal(1, finished);
        Assert.Equal(OverlayPhase.Complete, viewModel.Phase);
    }

    [Fact]
    public void testHalfTheTimeAlsoCounts()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Assert.False(viewModel.DoneAvailable);
        clock.Advance(new SchedulerConfig().CompletionSeconds);
        viewModel.Refresh();
        Assert.True(viewModel.DoneAvailable, "half the planned time counts even with no blocks done");
    }

    /// <summary>
    /// The overlay's Done gate and the scheduler's completion rule have to be the same rule. When
    /// they were not, a routine shorter than the configured break let the user press Done and be
    /// recorded as having skipped.
    /// </summary>
    [Fact]
    public void testDoneIsNeverOfferedBeforeTheSchedulerWouldAcceptIt()
    {
        // A four-block break of 260 s, shorter than the Movement default, as the scheduler's
        // config carries it through `.breakLength`. The overlay is handed that config.
        var config = new SchedulerConfig { BreakSeconds = 260 };
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = new OverlayViewModel(FixtureRoutine(), clock.Now, clock, config);

        for (var elapsed = 0; elapsed <= config.BreakSeconds; elapsed += 10)
        {
            clock.Set(SchedulerHarness.MondayMorning.AddSeconds(elapsed));
            viewModel.Refresh();

            // What a real scheduler on the same config does with Done pressed now.
            var harness = new SchedulerHarness(config);
            harness.Run(state => state.IsPendingFull(), limit: 3600);
            harness.Send(new SchedulerEvent.Input(12));
            harness.Send(new SchedulerEvent.UserStartNow());
            var effects = harness.Send(new SchedulerEvent.BreakEnded(viewModel.CompletedBlocks, viewModel.TotalBlocks, elapsed));
            var accepted = effects.Any(effect => effect is SchedulerEffect.EndFullBreak { Outcome: BreakOutcome.Completed });
            Assert.True(viewModel.DoneAvailable == accepted, $"at {elapsed} s");
        }
    }

    // The end

    /// <summary>
    /// A finished break leaves no end screen behind (DECISIONS 76): the overlay fades out on the
    /// last state it drew, and finishing reports the break once.
    /// </summary>
    [Fact]
    public void testAFinishedBreakKeepsItsLastStateAndReportsOnce()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = new OverlayViewModel(FixtureRoutine(), clock.Now, clock);
        var finished = 0;
        viewModel.OnFinished = (_, _, _) => finished += 1;
        for (var press = 0; press < 3; press++)
        {
            viewModel.Next();
            clock.Advance(2);
        }
        var last = viewModel.State;

        viewModel.Next();
        clock.Advance(5);
        viewModel.Tick();

        Assert.Equal(OverlayPhase.Complete, viewModel.Phase);
        Assert.Equal(last.MovementName, viewModel.State.MovementName);
        Assert.Equal(OverlayState.MovementBreakEyebrow, viewModel.State.Eyebrow);
        Assert.True(viewModel.State.Strip.All(item => item.State == StripItemState.Done));
        Assert.Equal(1, finished);
    }

    [Fact]
    public void testSmallCountsAreSpelledOutAndClocksReadMinutesAndSeconds()
    {
        Assert.Equal("Three", OverlayState.NumberWord(3));
        Assert.Equal("Five", OverlayState.NumberWord(5));
        Assert.Equal("4:12", OverlayState.Clock(252));
        Assert.Equal("0:42", OverlayState.Clock(42));
        Assert.Equal("0:00", OverlayState.Clock(-5));
    }

    // Chimes

    [Fact]
    public void testChimesForAWholeBreak()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var viewModel = MakeViewModel(clock, chimes);

        // Run the break in real time, lead-ins and all, so the per-side halfway chime fires too.
        for (var second = 0; second < 4 * (5 + 60); second++)
        {
            clock.Advance(1);
            viewModel.Tick();
        }

        Assert.Equal(OverlayPhase.Complete, viewModel.Phase);
        Assert.True(chimes.Count(Chime.Transition) == 4, "three movements appearing plus one halfway");
        Assert.Equal(1, chimes.Count(Chime.Completion));
    }

    /// <summary>
    /// The overlay plays through whatever player it is given; the Sounds setting is the gate the
    /// app wraps around the real one. Through that gate a whole break makes no sound.
    /// </summary>
    [Fact]
    public void testNoChimesWhenSoundsAreOff()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var recorder = new RecordingChimePlayer();
        var gated = new GatedChimePlayer(recorder, () => false);
        var viewModel = MakeViewModel(clock, gated);
        for (var press = 0; press < 4; press++)
        {
            viewModel.Next();
            clock.Advance(2);
        }
        Assert.Equal(OverlayPhase.Complete, viewModel.Phase);
        Assert.Empty(recorder.Played);
    }

    [Fact(Skip = "The real chime player and the chimes (Sources/movez/Resources/Chimes/*.wav) belong to Movez.App, which does not ship them yet; the phase that ships the chimes ports this test.")]
    public void testTheRealPlayerLoadsAllThreeChimes()
    {
    }

    // Reduce motion

    [Fact]
    public void testReduceMotionTurnsAnimationsOff()
    {
        Assert.True(MakeViewModel().AnimationsEnabled);
        Assert.False(MakeViewModel(reduceMotion: true).AnimationsEnabled);
    }

    // Strip naming

    [Fact]
    public void testPerSideBlocksAreAbbreviatedInTheStrip()
    {
        var viewModel = MakeViewModel();
        Assert.Equal("March in place", viewModel.State.Strip[0].Name);
        Assert.Equal("Hip flexor /side", viewModel.State.Strip[1].Name);
    }

    // Resuming after a wake

    /// <summary>
    /// Two blocks done and the lid closed 140 s in; the break resumes at 230 s. It comes back on the
    /// third block with two done, and the first tick neither chimes nor records anything.
    /// </summary>
    [Fact]
    public void testAResumedBreakComesBackOnTheBlockItWasOn()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var recorded = new List<int>();
        var viewModel = new OverlayViewModel(
            FixtureRoutine(),
            clock.Now.AddSeconds(-230),
            clock,
            chimes: chimes,
            resumingAt: 2,
            completedBlocks: 2);
        viewModel.OnBlockCompleted = (_, index) => recorded.Add(index);

        clock.Advance(1);
        viewModel.Tick();

        Assert.Equal(2, viewModel.BlockIndex);
        Assert.Equal(2, viewModel.CompletedBlocks);
        Assert.True(recorded.Count == 0, "nothing already done is recorded again");
        Assert.True(chimes.Played.Count == 0, "and no burst of chimes for blocks long over");
        Assert.True(viewModel.IsLeadIn, "the block starts again with its lead-in");
        Assert.True(viewModel.ElapsedSeconds >= 230, "the break keeps the time it had run");
    }

    // Presses

    /// <summary>
    /// A double click on the disc, or Return pressed twice, is one press: it moves on one block, not
    /// two. Presses a person makes a second or more apart each count.
    /// </summary>
    [Fact]
    public void testADoublePressMovesOnOneBlock()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        viewModel.Next();
        clock.Advance(0.1);
        viewModel.Next();
        Assert.Equal(1, viewModel.BlockIndex);
        Assert.Equal(1, viewModel.CompletedBlocks);

        clock.Advance(1);
        viewModel.Next();
        Assert.Equal(2, viewModel.BlockIndex);
    }
}
