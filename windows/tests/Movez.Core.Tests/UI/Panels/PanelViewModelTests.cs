using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.UI;

/// <summary>
/// The heads-up, the micro-break count-in and the away toast: their words, their countdowns and
/// what each button asks the app to do, and where the panels sit (Swift's
/// <c>PanelWindowController</c> placement, ported as <see cref="PanelPlacement"/>).
/// </summary>
public sealed class PanelViewModelTests
{
    private readonly MovementLibrary library = RoutineTestSupport.Library;
    private readonly DateTimeOffset start = SchedulerHarness.MondayMorning;

    // Fixtures

    private static PanelViewModel HeadsUp(ManualClock clock, int snoozesLeft = 2, PanelViewModel.DeferredInfo? deferred = null) =>
        new(PanelPhase.HeadsUp, clock, clock.Now, 60)
        {
            BlockCount = 5,
            BreakMinutes = 5,
            SkipsToday = 1,
            SnoozesLeft = snoozesLeft,
            Deferred = deferred,
        };

    private MicroBreak MakeMicroBreak(string id = "CIR-06")
    {
        var movement = library.Movement(id) ?? throw new InvalidOperationException($"the bundled library has no {id}");
        return new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>([new RoutineBlock(movement, 60)]));
    }

    private PanelViewModel MicroCountIn(ManualClock clock, double remaining = 21) =>
        new(PanelPhase.MicroCountIn, clock, clock.Now.AddSeconds(remaining - 30), 30)
        {
            Micro = new MicroPanelBreak(MakeMicroBreak()),
            MicroSeconds = 60,
        };

    private PanelViewModel Toast(ManualClock clock, int awaySeconds, AwayBehaviour behaviour = AwayBehaviour.Reset) =>
        new(PanelPhase.Toast, clock, clock.Now, ToastInfo.DefaultSecondsOnScreen)
        {
            Toast = new ToastInfo(behaviour, awaySeconds, NextBreakAtTwoPastTwo, ToastReversal.WasSitting),
        };

    /// <summary>14:02 on the start's day, in the zone the clock labels are read in.</summary>
    private DateTimeOffset NextBreakAtTwoPastTwo
    {
        get
        {
            var zone = SchedulerCalendar.AutoupdatingCurrent.TimeZone;
            var day = TimeZoneInfo.ConvertTime(start, zone).Date;
            var wall = new DateTime(day.Year, day.Month, day.Day, 14, 2, 0, DateTimeKind.Unspecified);
            return new DateTimeOffset(wall, zone.GetUtcOffset(wall));
        }
    }

    // Heads-up

    [Fact]
    public void testHeadsUpCopyMatchesTheHandoff()
    {
        var model = HeadsUp(new ManualClock(start));
        Assert.Equal("MOVEMENT BREAK", model.Eyebrow);
        Assert.Equal("Movement break in a minute", model.Title);
        Assert.Equal("Five minutes, five movements.", model.Body);
        Assert.Equal("Skip · 1 today", model.SkipLabel);
    }

    [Fact]
    public void testNumberWordsAreSpelledOutAndAgreeInNumber()
    {
        Assert.Equal("Five minutes, four movements.", PanelViewModel.HeadsUpBody(5, 4));
        Assert.Equal("One minute, one movement.", PanelViewModel.HeadsUpBody(1, 1));
        Assert.Equal("Three minutes, five movements.", PanelViewModel.HeadsUpBody(3, 5));
    }

    /// <summary>
    /// The minute counts down to the break rather than through it, so it wears a minus, exactly as
    /// the micro-break's count-in does.
    /// </summary>
    [Fact]
    public void testTheDiscDrainsOverTheHeadsUpMinute()
    {
        var clock = new ManualClock(start);
        var model = HeadsUp(clock);

        Assert.Equal(60, model.Remaining);
        Assert.Equal(1, model.Progress, 0.001);
        Assert.Equal("−1:00", model.DiscNumerals);

        clock.Advance(30);
        model.Tick();
        Assert.Equal(30, model.Remaining);
        Assert.Equal(0.5, model.Progress, 0.001);
        Assert.Equal("−0:30", model.DiscNumerals);

        clock.Advance(30);
        model.Tick();
        Assert.Equal(0, model.Remaining);
        Assert.Equal(0, model.Progress, 0.001);
        Assert.Equal("−0:00", model.DiscNumerals);
    }

    [Fact]
    public void testStartNowGoesToTheCoordinator()
    {
        var model = HeadsUp(new ManualClock(start));
        var started = 0;
        model.Actions.StartNow = () => started += 1;
        model.StartNow();
        Assert.Equal(1, started);
    }

    [Fact]
    public void testSnoozeSpendsAnAllowanceAndThenDisappears()
    {
        var model = HeadsUp(new ManualClock(start), snoozesLeft: 1);
        var snoozes = 0;
        model.Actions.Snooze = () => snoozes += 1;

        Assert.True(model.ShowSnooze);
        model.Snooze();
        Assert.Equal(1, snoozes);
        Assert.Equal(0, model.SnoozesLeft);
        Assert.False(model.ShowSnooze, "a spent allowance removes the button rather than disabling it");

        model.Snooze();
        Assert.True(snoozes == 1, "there is nothing left to spend");
    }

    [Fact]
    public void testSkipIsInertForTheFirstThreeSeconds()
    {
        var clock = new ManualClock(start);
        var model = HeadsUp(clock);
        var skips = 0;
        model.Actions.Skip = () => skips += 1;

        Assert.False(model.SkipEnabled);
        model.Skip();
        Assert.Equal(0, skips);

        clock.Advance(3);
        model.Tick();
        Assert.True(model.SkipEnabled);
        model.Skip();
        Assert.Equal(1, skips);
    }

    // The deferred variant

    [Fact]
    public void testTheDeferredBadgeNamesTheSignalThatHeldTheBreakBack()
    {
        var deferred = new PanelViewModel.DeferredInfo(5_700, SuppressionReason.Microphone);
        var model = HeadsUp(new ManualClock(start), snoozesLeft: 0, deferred: deferred);

        Assert.Equal("Sitting for 1 h 35 m · break waited for your call", model.DeferredBadge);
        Assert.False(model.ShowSnooze, "a break that waited half an hour has already spent its one snooze");
        Assert.Equal(Tokens.Metric.PanelWidthDeferred, model.PanelWidth);
    }

    [Fact]
    public void testEverySuppressionReasonHasItsOwnPhrase()
    {
        var clock = new ManualClock(start);
        var phrases = SuppressionReasonExtensions.AllCases
            .Select(reason => HeadsUp(clock, deferred: new PanelViewModel.DeferredInfo(2_100, reason)).DeferredBadge)
            .ToList();
        Assert.Equal(
        new List<string?>
        {
            "Sitting for 35 m · break waited for your call",
            "Sitting for 35 m · break waited for your screen share",
            "Sitting for 35 m · break waited for your fullscreen app",
        }, phrases);
    }

    [Fact]
    public void testAnUndeferredPanelHasNoBadgeAndTheNarrowerWidth()
    {
        var model = HeadsUp(new ManualClock(start));
        Assert.Null(model.DeferredBadge);
        Assert.Equal(Tokens.Metric.PanelWidth, model.PanelWidth);
    }

    // Micro-break count-in

    [Fact]
    public void testTheCountInCountsDownInWordsAndNumerals()
    {
        var clock = new ManualClock(start);
        var model = MicroCountIn(clock);

        Assert.Equal("MOVEMENT MICRO-BREAK", model.Eyebrow);
        Assert.Equal("Arm circles in a moment", model.Title);
        Assert.Equal("−0:21", model.DiscNumerals);
        Assert.Equal("One minute, standing. Starts in 21 seconds.", model.Body);

        clock.Advance(20);
        model.Tick();
        Assert.Equal("−0:01", model.DiscNumerals);
        Assert.Equal("One minute, standing. Starts in 1 second.", model.Body);
    }

    [Fact]
    public void testAChairOnlyMicroBreakIsDoneSeated()
    {
        var movement = library.Movement("EYE-04");
        Assert.True(movement is not null, "the bundled library has EYE-04 Palming");
        Assert.Equal(new ValueList<MovementSetting>([MovementSetting.Chair]), movement!.Settings);

        var clock = new ManualClock(start);
        var model = MicroCountIn(clock);
        model.Micro = new MicroPanelBreak(new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>([new RoutineBlock(movement, 60)])));
        Assert.True(model.Body.Contains("seated", StringComparison.Ordinal), model.Body);
    }

    /// <summary>
    /// The count-in hands over to a lead-in, not straight to the movement: five seconds with the
    /// movement's name and instructions on screen before its clock starts.
    /// </summary>
    [Fact]
    public void testTheCountInBecomesTheFirstMovementsLeadInAtZero()
    {
        var clock = new ManualClock(start);
        var model = MicroCountIn(clock);

        clock.Advance(21);
        model.Tick();

        Assert.Equal(PanelPhase.MicroRunning, model.Phase);
        Assert.True(model.IsMicroLeadIn);
        Assert.Equal("Arm circles", model.Title);
        // The instructions are there to read.
        Assert.Equal(library.Movement("CIR-06")?.Instructions, model.Body);
        Assert.Equal(65, model.Remaining);
        Assert.Equal("−0:05", model.DiscNumerals);
        Assert.Equal(new TimerDiscMode.LeadIn(), model.DiscMode);

        clock.Advance(5);
        model.Tick();
        Assert.False(model.IsMicroLeadIn);
        Assert.Equal("1:00", model.DiscNumerals);
    }

    [Fact]
    public void testTheMinuteEndsExactlyOnce()
    {
        var clock = new ManualClock(start);
        var model = MicroCountIn(clock);
        var ended = 0;
        model.Actions.MicroEnded = () => ended += 1;

        clock.Advance(21);
        model.Tick();
        Assert.True(ended == 0, "the movement has only just started");

        clock.Advance(65);
        model.Tick();
        Assert.Equal("0:00", model.DiscNumerals);
        Assert.Equal(1, ended);

        clock.Advance(5);
        model.Tick();
        Assert.True(ended == 1, "a finished micro-break does not keep reporting itself");
    }

    // The away toast

    /// <summary>The toast says what the absence did to the timer. It never calls the absence a break.</summary>
    [Fact]
    public void testToastCopyForBothBehaviours()
    {
        var clock = new ManualClock(start);
        Assert.Equal("Away 7 min · break timer reset", Toast(clock, 420, AwayBehaviour.Reset).ToastTitle);
        Assert.Equal("Away 4 min · break timer paused", Toast(clock, 240, AwayBehaviour.Pause).ToastTitle);
        Assert.Equal("Next break at 14:02", Toast(clock, 420).ToastSubtitle);
    }

    [Fact]
    public void testTheHairlineShrinksOverFifteenSeconds()
    {
        var clock = new ManualClock(start);
        var model = Toast(clock, 420);
        Assert.Equal(15, ToastInfo.DefaultSecondsOnScreen);

        Assert.Equal(1, model.Progress, 0.001);
        clock.Advance(7.5);
        model.Tick();
        Assert.Equal(0.5, model.Progress, 0.001);
        clock.Advance(7.5);
        model.Tick();
        Assert.Equal(0, model.Progress, 0.001);
    }

    [Fact]
    public void testTheToastDismissesItselfWhenItRunsOut()
    {
        var clock = new ManualClock(start);
        var model = Toast(clock, 420);
        var dismissed = 0;
        model.Actions.Dismiss = () => dismissed += 1;

        clock.Advance(14);
        model.Tick();
        Assert.True(dismissed == 0, "six seconds was too short to reach; fifteen is not up yet");
        clock.Advance(1);
        model.Tick();
        Assert.Equal(1, dismissed);
    }

    [Fact]
    public void testDismissTakesTheToastAwayAndLetsTheResetStand()
    {
        var clock = new ManualClock(start);
        var model = Toast(clock, 420);
        var reversed = 0;
        var dismissed = 0;
        model.Actions.ReverseToast = () => reversed += 1;
        model.Actions.Dismiss = () => dismissed += 1;

        model.DismissToast();
        Assert.Equal(1, dismissed);
        Assert.True(reversed == 0, "dismissing is not reversing");
    }

    [Fact]
    public void testIWasSittingUndoesTheAbsenceAndTakesTheToastAway()
    {
        var clock = new ManualClock(start);
        var model = Toast(clock, 420);
        var reversed = 0;
        var dismissed = 0;
        model.Actions.ReverseToast = () => reversed += 1;
        model.Actions.Dismiss = () => dismissed += 1;

        model.Reverse();
        Assert.Equal(1, reversed);
        Assert.Equal(1, dismissed);
    }

    // Placement

    /// <summary>
    /// A 1440×900 display with a 25 px bar along the top and a 70 px taskbar along the bottom: the
    /// Mac test's <c>visibleFrame</c> in Windows' y-down coordinates.
    /// </summary>
    private static readonly ScreenRect Visible = new(0, 25, 1440, 805);

    /// <summary>Panels sit top-centre, twelve points under the top of the visible frame.</summary>
    [Fact]
    public void testPanelsSitTopCentreUnderTheMenuBar()
    {
        var frame = PanelPlacement.PanelFrame(new MovezSize(400, 140), Visible);
        Assert.InRange(Math.Abs(frame.MidX - Visible.MidX), 0, 1);
        Assert.InRange(Math.Abs(frame.MinY - (Visible.MinY + PanelPlacement.TopInset)), 0, 1);
        Assert.Equal(12, PanelPlacement.TopInset);
    }

    /// <summary>Top-right, level with the panels under the menu bar and twenty points in from the edge.</summary>
    [Fact]
    public void testTheToastSitsInTheTopRightCorner()
    {
        var frame = PanelPlacement.ToastFrame(new MovezSize(380, 64), Visible);
        Assert.InRange(Math.Abs(Visible.MaxX - frame.MaxX - 20), 0, 1);
        Assert.InRange(Math.Abs(frame.MinY - Visible.MinY - PanelPlacement.TopInset), 0, 1);
    }

    [Fact]
    public void testTheShellFrameIsTheWindowFrameWithoutItsShadowMargin()
    {
        var shell = new ScreenRect(100, 200, 400, 140);
        var window = PanelPlacement.WindowFrame(shell);
        Assert.Equal(shell, window.InsetBy(PanelPlacement.ShadowMargin, PanelPlacement.ShadowMargin));
    }

    /// <summary>
    /// With no display attached there is no active screen, and asking for one must not crash.
    /// </summary>
    [Fact]
    public void testNoDisplayMeansNoActiveScreen()
    {
        Assert.Null(PanelPlacement.ActiveScreen([], null, new ScreenPoint(0, 0)));
    }
}
