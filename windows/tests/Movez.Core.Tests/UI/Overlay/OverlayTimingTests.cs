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

/// <summary>
/// The overlay's two countdowns and its pause: the break's time left and the movement's own clock
/// always agree, and a pause stops both.
/// </summary>
/// <remarks>
/// The two small-display tests measure the overlay card and the notice window, which are views;
/// they are skipped until the phase that draws them ports them.
/// </remarks>
public sealed class OverlayTimingTests
{
    /// <summary>The same four-block routine as <c>OverlayViewModelTests</c>, second block per-side.</summary>
    private static OverlayViewModel MakeViewModel(ManualClock? clock = null, RecordingChimePlayer? chimes = null)
    {
        clock ??= new ManualClock(SchedulerHarness.MondayMorning);
        var blocks = new List<string> { "CIR-02", "FLX-01", "STR-04", "BRE-01" }
            .Select(id => RoutineTestSupport.Library.Movement(id))
            .OfType<Movement>()
            .Select(movement => new RoutineBlock(movement, 60));
        return new OverlayViewModel(
            new Routine(Guid.NewGuid(), new ValueList<RoutineBlock>(blocks)),
            clock.Now,
            clock,
            chimes: chimes ?? new RecordingChimePlayer(),
            snoozesLeft: 2,
            skipsToday: 1);
    }

    // The two countdowns

    /// <summary>
    /// The header's time left and the disc never disagree: the header is always the disc's time
    /// plus the blocks still to come, however late the ticks arrive, and both reach zero together.
    /// </summary>
    [Fact]
    public void testTheTwoCountdownsAlwaysAgree()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var routine = viewModel.Routine;
        double[] steps = [1.0, 1.3, 1.1, 1.4, 0.9, 1.2];
        var index = 0;

        while (viewModel.Phase == OverlayPhase.Running)
        {
            var block = viewModel.Block!;
            var later = routine.Blocks.Skip(viewModel.BlockIndex + 1).Aggregate(0, (total, next) => total + 5 + next.Seconds);
            var disc = viewModel.IsLeadIn ? viewModel.LeadInRemaining + block.Seconds : viewModel.BlockRemaining;
            Assert.True(viewModel.BreakRemaining - later == disc, $"block {viewModel.BlockIndex}");

            clock.Advance(steps[index % steps.Length]);
            index += 1;
            viewModel.Tick();
        }

        var ran = SwiftDate.Interval(clock.Now, viewModel.StartedAt);
        Assert.Equal(0, viewModel.BreakRemaining);
        Assert.True(ran < routine.TotalSeconds + 1.5, "late ticks no longer stretch the break");
        Assert.True(ran >= routine.TotalSeconds);
    }

    [Fact]
    public void testNextTakesTheRestOfTheBlockOffTheTimeLeft()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Assert.Equal(4 * 65, viewModel.BreakRemaining);

        clock.Advance(10);
        viewModel.Tick();
        Assert.Equal(4 * 65 - 10, viewModel.BreakRemaining);

        viewModel.Next();
        Assert.True(viewModel.BreakRemaining == 3 * 65, "the skipped fifty-five seconds are gone");
        Assert.Equal("3:15 LEFT", viewModel.State.HeaderTrailing);
    }

    // Pause

    [Fact]
    public void testPausingFreezesBothCountdownsAndResumingPicksUpWhereTheyStopped()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        clock.Advance(5 + 10);
        viewModel.Tick();
        Assert.Equal("0:50", viewModel.State.DiscNumerals);
        var left = viewModel.BreakRemaining;

        viewModel.TogglePause();
        Assert.True(viewModel.State.IsPaused);
        Assert.Equal("Resume", viewModel.State.PauseLabel);
        Assert.Equal("PAUSED", viewModel.State.DiscLabel);
        Assert.Equal("PAUSED · ENDS IN 5:00", viewModel.State.HeaderTrailing);
        Assert.Equal(viewModel.Block?.Movement.Instructions, viewModel.State.Instruction);

        clock.Advance(90);
        viewModel.Tick();
        Assert.Equal("0:50", viewModel.State.DiscNumerals);
        Assert.True(viewModel.BreakRemaining == left, "and so does the break's");
        Assert.Equal("PAUSED · ENDS IN 3:30", viewModel.State.HeaderTrailing);

        viewModel.TogglePause();
        Assert.Equal($"{OverlayState.Clock(left)} LEFT", viewModel.State.HeaderTrailing);
        clock.Advance(10);
        viewModel.Tick();
        Assert.Equal("0:40", viewModel.State.DiscNumerals);
        Assert.Equal(left - 10, viewModel.BreakRemaining);
    }

    [Fact]
    public void testNothingAdvancesOrChimesWhilePaused()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var chimes = new RecordingChimePlayer();
        var viewModel = MakeViewModel(clock, chimes);
        viewModel.Next(); // the per-side block
        chimes.Clear();
        clock.Advance(5 + 20);
        viewModel.Tick();
        viewModel.TogglePause();

        clock.Advance(240);
        viewModel.Tick();
        Assert.Equal(1, viewModel.BlockIndex);
        Assert.True(viewModel.Side == BreakSide.Left, "the side switch waits");
        Assert.True(chimes.Played.Count == 0, "no chime while paused");

        viewModel.Next();
        Assert.True(viewModel.BlockIndex == 1, "Next, the disc and → are inert while paused");
    }

    [Fact]
    public void testSnoozeSkipAndDoneStillWorkWhilePaused()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var snoozed = 0;
        var skipped = 0;
        viewModel.OnSnooze = () => snoozed += 1;
        viewModel.OnSkip = () => skipped += 1;
        clock.Advance(5);
        viewModel.Tick();
        viewModel.TogglePause();

        viewModel.Snooze();
        viewModel.Skip();
        Assert.Equal(1, snoozed);
        Assert.Equal(1, skipped);
    }

    [Fact]
    public void testTimeSpentPausedDoesNotCountTowardDone()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        viewModel.TogglePause();
        clock.Advance(new SchedulerConfig().CompletionSeconds + 30);
        viewModel.TogglePause();
        Assert.False(viewModel.DoneAvailable, "paused time is not break time");
        Assert.True(viewModel.ElapsedSeconds < 1);
    }

    [Fact]
    public void testFiveMinutesPausedEndsTheBreakAsSnoozed()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var expired = 0;
        var finished = 0;
        viewModel.OnPauseExpired = () => expired += 1;
        viewModel.OnFinished = (_, _, _) => finished += 1;
        viewModel.TogglePause();

        clock.Advance(299);
        viewModel.Tick();
        Assert.Equal(0, expired);
        Assert.Equal("PAUSED · ENDS IN 0:01", viewModel.State.HeaderTrailing);

        clock.Advance(1);
        viewModel.Tick();
        viewModel.Tick();
        Assert.True(expired == 1, "once, however many ticks follow");
        Assert.Equal(0, finished);
    }

    [Fact]
    public void testFiveMinutesPausedEndsABreakThatAlreadyCountsAsDone()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var expired = 0;
        (int Completed, int Total)? finished = null;
        viewModel.OnPauseExpired = () => expired += 1;
        viewModel.OnFinished = (completed, total, _) => finished = (completed, total);
        viewModel.Next();
        clock.Advance(2);
        viewModel.Next();
        Assert.True(viewModel.DoneAvailable);

        viewModel.TogglePause();
        clock.Advance(300);
        viewModel.Tick();
        Assert.Equal(0, expired);
        Assert.Equal(2, finished?.Completed);
        Assert.Equal(OverlayPhase.Complete, viewModel.Phase);
    }

    [Fact]
    public void testTheLimitIsPerPause()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var expired = 0;
        viewModel.OnPauseExpired = () => expired += 1;

        viewModel.TogglePause();
        clock.Advance(240);
        viewModel.Tick();
        viewModel.TogglePause();
        viewModel.TogglePause();
        clock.Advance(240);
        viewModel.Tick();
        Assert.True(expired == 0, "eight minutes paused, but never five at once");
        Assert.Equal("PAUSED · ENDS IN 1:00", viewModel.State.HeaderTrailing);
    }

    // Small displays

    /// <summary>
    /// The card is drawn as designed wherever it fits, and shrunk to fit a display that is too small
    /// for it, so the disc, which is Next and Done, is never cut off.
    /// </summary>
    [Fact]
    public void testTheCardIsShrunkOnlyOnADisplayTooSmallForIt()
    {
        Assert.True(FitsOverlayCard.Scale(new MovezSize(1440, 875)) == 1, "a 13-inch laptop, menu bar off");
        Assert.Equal(1, FitsOverlayCard.Scale(new MovezSize(2560, 1415)));
        var projector = FitsOverlayCard.Scale(new MovezSize(1024, 743));
        Assert.True(projector < 1);
        Assert.True(FitsOverlayCard.Footprint.Width * projector <= 1024);
        Assert.True(FitsOverlayCard.Footprint.Height * projector <= 743);
    }

    [Fact(Skip = "NoticeScreen is the notice window's view, which the WPF notice phase ports with this test.")]
    public void testTheNoticeFitsAShortDisplay()
    {
    }
}
