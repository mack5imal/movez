using Movez.App.Overlay;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.UI.Overlay;

namespace Movez.App.Tests.Overlay;

using Kind = StrengthSessionTimeline.Kind;
using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// The strength overlay's keys, disc, header and close, driven through the view model and the
/// view values the overlay is built from. The port of Swift's <c>StrengthOverlayViewTests</c>.
/// </summary>
public sealed class StrengthOverlayViewTests
{
    /// <summary>Windows' Escape key, standing in for the Mac's key code 53.</summary>
    private const int Escape = 0x1B;

    private static StrengthOverlayViewModel MakeViewModel(ManualClock clock, StrengthBreak? strengthBreak = null) => new(
        strengthBreak ?? Fixture.StrengthBreak(),
        clock.Now,
        clock,
        snoozesLeft: 2,
        skipsToday: 1,
        mode: BreakMode.Strength);

    /// <summary>Ticks one second at a time until the overlay shows a segment of <paramref name="kind"/>.</summary>
    private static void Run(StrengthOverlayViewModel viewModel, ManualClock clock, Kind kind)
    {
        var ticks = 0;
        while (viewModel.State.Segment != kind && ticks < 1_000)
        {
            clock.Advance(1);
            viewModel.Tick();
            ticks++;
        }
    }

    // Done

    [Fact]
    public void testSpaceEndsTheSetAndStartsTheRest()
    {
        var clock = new ManualClock(Fixture.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Set(1));
        clock.Advance(10);
        viewModel.Tick();

        Assert.True(viewModel.HandleKey(OverlayKeyMap.Space), "Space is the disc on a strength break");
        Assert.Equal(Kind.Rest(2), viewModel.State.Segment);
        Assert.Equal("Rest", viewModel.State.Headline);
        Assert.Equal("REST", viewModel.State.DiscLabel);
    }

    [Fact]
    public void testClickingTheDiscEndsTheSet()
    {
        var clock = new ManualClock(Fixture.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Set(1));
        clock.Advance(10);
        viewModel.Tick();
        Assert.Equal("DONE", viewModel.State.DiscLabel);

        Wpf.Run(() => new StrengthOverlayScreen(viewModel).Actions.Disc());

        Assert.Equal(Kind.Rest(2), viewModel.State.Segment);
    }

    [Fact]
    public void testSpaceNeverPausesAStrengthBreakButStillPausesAMovementBreak()
    {
        Assert.Equal(OverlayKeyAction.Disc, OverlayKeyMap.Timeline(OverlayKeyMap.Space));
        Assert.Equal(OverlayKeyAction.Disc, OverlayKeyMap.Timeline(OverlayKeyMap.ReturnKey));
        Assert.True(OverlayKeyMap.Timeline(Escape) == OverlayKeyAction.Ignored, "Escape does nothing");
        Assert.Equal(OverlayKeyAction.TogglePause, OverlayKeyMap.Routine(OverlayKeyMap.Space));
        Assert.Equal(OverlayKeyAction.Next, OverlayKeyMap.Routine(OverlayKeyMap.RightArrow));

        var clock = new ManualClock(Fixture.MondayMorning);
        var viewModel = MakeViewModel(clock);
        Run(viewModel, clock, Kind.Set(1));
        Assert.False(viewModel.HandleKey(Escape));
        Assert.Equal(Kind.Set(1), viewModel.State.Segment);
        Assert.False(viewModel.State.IsPaused);
    }

    // Close

    [Fact]
    public void testTheClosedSessionDismissesTheCardWithNoEndScreen()
    {
        var clock = new ManualClock(Fixture.MondayMorning);
        var viewModel = MakeViewModel(clock);
        var finished = new List<List<int>>();
        var worked = 0;
        viewModel.OnFinished = (done, total, sets) => finished.Add([done, total, sets]);
        viewModel.OnWorkCompleted = _ => worked++;
        Assert.True(new StrengthOverlayView(viewModel.State).ShowsCard);

        var ticks = 0;
        while (!viewModel.IsClosed && ticks < 2_000)
        {
            clock.Advance(1);
            viewModel.Tick();
            ticks++;
        }

        Assert.True(viewModel.State.IsClosed);
        Assert.True(viewModel.State.Segment is null, "nothing is left on screen: no end state follows the cool-down");
        Assert.Equal("", viewModel.State.Headline);
        Assert.Equal("", viewModel.State.MovementName);
        Assert.False(new StrengthOverlayView(viewModel.State).ShowsCard, "the card fades as the session closes");
        Assert.True(finished.Count == 1, "the close ends the break once, which dismisses the overlay");
        Assert.Equal(new List<int> { 5, 5 }, finished[0].Take(2).ToList());
        Assert.True(worked == 5, "warm-up, three sets and cool-down are each recorded once");
    }

    [Fact]
    public void testTheCardFadesFasterThanTheDim()
    {
        Assert.Equal(0.24, StrengthOverlayScreen.CardFade);
        Assert.Equal(0.3, OverlayWindowController.DismissFade);
    }

    // Header badge

    [Fact]
    public void testTheStrengthHeaderShowsTheStrengthBadgeFromTheSessionsMode()
    {
        var clock = new ManualClock(Fixture.MondayMorning);
        var state = MakeViewModel(clock).State;
        var badge = OverlayHeader.Badge(state.Mode);

        Assert.Equal(BreakMode.Strength.Definition(), badge.Definition);
        Assert.Equal("STRENGTH BREAK", badge.Text);
        Assert.Equal("mode.strength", badge.Glyph?.Id);
    }

    [Fact]
    public void testAnEndRangeBreakWearsTheStrengthBadge()
    {
        var clock = new ManualClock(Fixture.MondayMorning);
        var viewModel = new StrengthOverlayViewModel(Fixture.EndRangeBreak(), clock.Now, clock, mode: BreakMode.Strength);
        var badge = OverlayHeader.Badge(viewModel.State.Mode);

        Assert.Equal("STRENGTH BREAK", badge.Text);
        Assert.Equal(new List<string> { "1", "2", "3", "4" }, viewModel.State.Strip.Select(item => item.Heading).ToList());
    }

    [Fact]
    public void testTheMovementHeaderShowsTheMovementBadgeFromTheSessionsMode()
    {
        var clock = new ManualClock(Fixture.MondayMorning);
        var blocks = new List<string> { "CIR-02", "FLX-01", "STR-04", "BRE-01" }
            .Select(id => Fixture.MovementLibrary.Movement(id))
            .OfType<Movement>()
            .Select(movement => new RoutineBlock(movement, 60));
        var viewModel = new OverlayViewModel(
            new Routine(Guid.NewGuid(), new ValueList<RoutineBlock>(blocks)), clock.Now, clock, mode: BreakMode.Movement);
        var badge = OverlayHeader.Badge(viewModel.State.Mode);

        Assert.Equal(BreakMode.Movement.Definition(), badge.Definition);
        Assert.Equal("MOVEMENT BREAK", badge.Text);
        Assert.Equal("mode.movement", badge.Glyph?.Id);
    }

    // Copy

    /// <summary>
    /// The instruction is the library's text, shown exactly as written. The design's sample
    /// instruction stands in for a library entry here.
    /// </summary>
    [Fact]
    public void testTheSetShowsItsInstructionVerbatim()
    {
        const string sample = "Hold the weight at your chest. Sit back between your heels, chest up, then stand tall.";
        var movement = Fixture.Movement("PSH-04") with { Instructions = sample };
        var fixture = Fixture.StrengthBreak();
        var strengthBreak = new StrengthBreak(
            fixture.Id, fixture.Letter, fixture.WarmUp,
            new ValueList<StrengthSet>([new StrengthSet(movement, 1), .. fixture.Sets.Skip(1)]),
            fixture.CoolDown, new ValueList<StrengthRelaxation>([]));
        var clock = new ManualClock(Fixture.MondayMorning);
        var viewModel = MakeViewModel(clock, strengthBreak);
        Run(viewModel, clock, Kind.Set(1));

        Assert.Equal(sample, viewModel.State.Instruction);
        Assert.True(viewModel.State.ShowsMeter, "a rep-counted set has the two-column body");
        Assert.Equal("Rep 1 of 12", viewModel.State.Counter);
    }

    [Fact]
    public void testTheSideToggleSaysLeftAndRight()
    {
        Assert.Equal("Left", BreakSide.Left.Label());
        Assert.Equal("Right", BreakSide.Right.Label());
    }

    /// <summary>
    /// The core tests' <c>StrengthTimelineFixture</c> and <c>SchedulerHarness.mondayMorning</c>,
    /// which this project cannot reach: the same breaks built by hand from the bundled libraries.
    /// </summary>
    private static class Fixture
    {
        /// <summary>Monday 7 September 2026, 09:00 local.</summary>
        public static readonly DateTimeOffset MondayMorning = Local(new DateTime(2026, 9, 7, 9, 0, 0, DateTimeKind.Unspecified));

        public static readonly MovementLibrary MovementLibrary = LibraryLoader.LoadBundled();

        private static readonly StrengthLibrary Strengths = StrengthLibraryLoader.LoadBundled(MovementLibrary);

        public static StrengthMovement Movement(string id) =>
            Strengths.Movement(id) ?? throw new InvalidOperationException($"no strength movement {id}");

        /// <summary>
        /// Warm-up, then a two-sided rep set ("12 reps"), a per-side rep set ("10/side"), a set with
        /// a hold, then a per-side cool-down.
        /// </summary>
        public static StrengthBreak StrengthBreak() => new(
            Guid.NewGuid(),
            StrengthDayLetter.DayA,
            new StrengthBlock(Movement("SQT-02"), StrengthTiming.WarmUpSeconds),
            new ValueList<StrengthSet>(
            [
                new StrengthSet(Movement("PSH-04"), 1),
                new StrengthSet(Movement("SQT-06"), 2),
                new StrengthSet(Movement("COR-05"), 3),
            ]),
            new StrengthBlock(Movement("END-01"), StrengthTiming.CoolDownSeconds),
            new ValueList<StrengthRelaxation>([]));

        /// <summary>Four end-range blocks, the first per-side.</summary>
        public static EndRangeBreak EndRangeBreak() => new(
            Guid.NewGuid(),
            new ValueList<StrengthBlock>(new List<string> { "END-01", "END-07", "END-02", "END-13" }
                .Select(id => new StrengthBlock(Movement(id), StrengthTiming.EndRangeBlockSeconds))),
            new ValueList<StrengthRelaxation>([]));

        private static DateTimeOffset Local(DateTime wall) => new(wall, TimeZoneInfo.Local.GetUtcOffset(wall));
    }
}
