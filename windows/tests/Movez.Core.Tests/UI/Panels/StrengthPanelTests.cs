using Movez.Core.Audio;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;
using Movez.Core.Tests.Strength;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.UI;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// The heads-up and micro-break panels in both modes: the mode badge's eyebrow, the strength and
/// end-range heads-up words, and the strength micro-break's dose line and posture.
/// </summary>
public sealed class StrengthPanelTests
{
    private readonly StrengthLibrary strengthLibrary = StrengthTestSupport.Library;
    private readonly DateTimeOffset start = SchedulerHarness.MondayMorning;

    // Fixtures

    private PanelViewModel HeadsUp(BreakMode mode, HeadsUpAnnouncement announced, int snoozesLeft = 2, bool deferred = false)
    {
        var clock = new ManualClock(start);
        var model = new PanelViewModel(PanelPhase.HeadsUp, clock, clock.Now, 60)
        {
            ModeDefinition = mode.Definition(),
            Announced = announced,
            BlockCount = 5,
            BreakMinutes = 5,
            SnoozesLeft = snoozesLeft,
        };
        if (deferred)
        {
            model.Deferred = new PanelViewModel.DeferredInfo(5_700, SuppressionReason.Microphone);
        }
        return model;
    }

    private StrengthMovement StrengthMove(string id)
    {
        var movement = strengthLibrary.Movement(id);
        Assert.True(movement is not null, $"the bundled strength library has {id}");
        return movement!;
    }

    private StrengthMicroBreak StrengthMicro(IEnumerable<string> ids, int seconds) => new(
        Guid.NewGuid(),
        new ValueList<StrengthBlock>(ids.Select(id => new StrengthBlock(StrengthMove(id), seconds))),
        new ValueList<StrengthRelaxation>([]));

    private static PanelViewModel MicroCountIn(MicroPanelBreak micro, BreakMode mode, ManualClock clock) =>
        new(PanelPhase.MicroCountIn, clock, clock.Now.AddSeconds(-9), 30)
        {
            Micro = micro,
            ModeDefinition = mode.Definition(),
        };

    // Heads-up

    [Fact]
    public void testTheStrengthHeadsUpNamesItsModeAndHasTheDesignsWords()
    {
        var model = HeadsUp(BreakMode.Strength, HeadsUpAnnouncement.Strength(loaded: true));
        Assert.Equal(ModeBadge.Label.BreakEyebrow, model.EyebrowLabel);
        Assert.Equal("STRENGTH BREAK", model.Eyebrow);
        Assert.Equal("Strength break in a minute", model.Title);
        Assert.Equal("About 5 minutes, three sets. Have your weights nearby.", model.Body);
        Assert.Equal("−1:00", model.DiscNumerals);
    }

    [Fact]
    public void testTheEndRangeHeadsUpKeepsTheStrengthEyebrow()
    {
        var model = HeadsUp(BreakMode.Strength, HeadsUpAnnouncement.EndRange);
        Assert.True(model.Eyebrow == "STRENGTH BREAK", "the design has no end-range label in the eyebrow");
        Assert.Equal("End-range break in a minute", model.Title);
        Assert.Equal("Four minutes, four stretches. No weights needed.", model.Body);
    }

    [Fact]
    public void testTheMovementHeadsUpOnlyGainsTheBadge()
    {
        var model = HeadsUp(BreakMode.Movement, HeadsUpAnnouncement.Movement);
        Assert.Equal(ModeBadge.Label.BreakEyebrow, model.EyebrowLabel);
        Assert.Equal("MOVEMENT BREAK", model.Eyebrow);
        Assert.Equal("Movement break in a minute", model.Title);
        Assert.Equal("Five minutes, five movements.", model.Body);
    }

    [Fact]
    public void testTheDeferredStrengthHeadsUpWidensAndDropsASpentSnooze()
    {
        var model = HeadsUp(BreakMode.Strength, HeadsUpAnnouncement.Strength(loaded: true), snoozesLeft: 0, deferred: true);
        Assert.Equal(Tokens.Metric.PanelWidthDeferred, model.PanelWidth);
        Assert.Equal(420, model.PanelWidth);
        Assert.Equal("Sitting for 1 h 35 m · break waited for your call", model.DeferredBadge);
        Assert.False(model.ShowSnooze);
    }

    /// <summary>
    /// Bodyweight only is a valid setup (DECISIONS 56), and its breaks hold no weights, so its
    /// heads-up does not ask for them (LIB-6).
    /// </summary>
    [Fact]
    public void testABodyweightStrengthBreakIsNotToldToHaveWeightsNearby()
    {
        var builder = new StrengthBreakBuilder(StrengthTestSupport.Library);
        var order = StrengthTestSupport.Plans[0].Order;
        var bodyweight = new StrengthContext { Seed = 7 };
        var unloaded = builder.Build(StrengthDayLetter.DayA, order, bodyweight);
        Assert.Equal(HeadsUpAnnouncement.Strength(loaded: false), HeadsUpAnnouncement.From(new PlannedBreak.Strength(unloaded)));
        Assert.Equal("About 5 minutes, three sets.", HeadsUpAnnouncement.Strength(loaded: false).FixedBody);

        var loaded = builder.Build(StrengthDayLetter.DayA, order, StrengthTestSupport.EverythingContext(7));
        Assert.Contains(loaded.Sets, set => !set.Movement.IsBodyweight);
        Assert.Equal(HeadsUpAnnouncement.Strength(loaded: true), HeadsUpAnnouncement.From(new PlannedBreak.Strength(loaded)));

        var model = HeadsUp(BreakMode.Strength, HeadsUpAnnouncement.Strength(loaded: false));
        Assert.Equal("About 5 minutes, three sets.", model.Body);
    }

    [Fact]
    public void testAHeadsUpAnnouncesTheKindOfBreakItWasBuiltFor()
    {
        var routine = new Routine(Guid.NewGuid(), new ValueList<RoutineBlock>([]));
        Assert.Equal(HeadsUpAnnouncement.Movement, HeadsUpAnnouncement.From(new PlannedBreak.Movement(routine)));
        var endRange = new EndRangeBreak(Guid.NewGuid(), new ValueList<StrengthBlock>([]), new ValueList<StrengthRelaxation>([]));
        Assert.Equal(HeadsUpAnnouncement.EndRange, HeadsUpAnnouncement.From(new PlannedBreak.EndRange(endRange)));
    }

    // Micro-break eyebrow, both modes

    [Fact]
    public void testEveryMicroStateCarriesTheModesMicroBreakEyebrow()
    {
        var hwf = RoutineTestSupport.Library.Movement("HWF-01");
        Assert.NotNull(hwf);
        var movementMicro = new MicroPanelBreak(new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>([new RoutineBlock(hwf, 60)])));
        var strength = new MicroPanelBreak(StrengthMicro(["END-35"], 60));

        foreach (var (micro, mode, eyebrow) in new[]
                 {
                     (movementMicro, BreakMode.Movement, "MOVEMENT MICRO-BREAK"),
                     (strength, BreakMode.Strength, "STRENGTH MICRO-BREAK"),
                 })
        {
            var clock = new ManualClock(start);
            var model = MicroCountIn(micro, mode, clock);
            Assert.Equal(ModeBadge.Label.MicroBreakEyebrow, model.EyebrowLabel);
            Assert.True(model.Eyebrow == eyebrow, "count-in");

            model.BeginMicroRunning(clock.Now);
            Assert.True(model.IsMicroLeadIn);
            Assert.True(model.Eyebrow == eyebrow, "lead-in");

            foreach (var (seconds, side) in new[] { (10, BreakSide.Left), (36, BreakSide.Right) })
            {
                clock.Advance(seconds - model.Elapsed);
                model.Tick();
                Assert.Equal(side, model.MicroSide);
                Assert.True(model.Eyebrow == eyebrow, $"no side in the eyebrow on the {side} side");
                // The design replaced "MICRO-BREAK · {AREA} · {SIDE} SIDE" with the mode's eyebrow.
                Assert.DoesNotContain("SIDE", model.Eyebrow, StringComparison.Ordinal);
                Assert.DoesNotContain("·", model.Eyebrow, StringComparison.Ordinal);
            }
        }
    }

    // Strength micro-break

    [Fact]
    public void testTheStrengthCountInSaysThePostureAndHasNoDose()
    {
        var clock = new ManualClock(start);
        var model = MicroCountIn(new MicroPanelBreak(StrengthMicro(["END-31", "END-37"], 30)), BreakMode.Strength, clock);
        Assert.Equal($"{StrengthMove("END-31").Name} in a moment", model.Title);
        Assert.Equal("One minute, sitting. Starts in 21 seconds.", model.Body);
        // The count-in's title already names the move.
        Assert.Null(model.MicroDose);
    }

    [Fact]
    public void testThePostureWordsAreTheDesigns()
    {
        Assert.Equal("sitting", MicroPanelBreak.StrengthPostureWords([true, true]));
        Assert.Equal("standing", MicroPanelBreak.StrengthPostureWords([false]));
        Assert.Equal("sitting then standing", MicroPanelBreak.StrengthPostureWords([true, false]));
    }

    /// <remarks>
    /// Swift's first two assertions check the panel header's text style and colour
    /// (<c>PanelHeader.doseStyle</c>, <c>PanelHeader.doseColor</c>), which belong to the views the
    /// panel-view phase (17) ports; the dose rule is checked here.
    /// </remarks>
    [Fact]
    public void testTheDoseLineIsPanelDoseInAccentAndFollowsTheDoseRule()
    {
        var move = StrengthMove("END-33");
        Assert.Equal("4/side, 3 s hold", move.Dose);
        var clock = new ManualClock(start);
        var model = MicroCountIn(new MicroPanelBreak(StrengthMicro(["END-33"], 60)), BreakMode.Strength, clock);
        model.BeginMicroRunning(clock.Now);

        var dose = model.MicroDose;
        Assert.True(dose is not null, "the lead-in shows the next move's dose");
        Assert.Equal(new DoseText(move.Dose), dose);
        Assert.Equal("4 each side", dose!.Line);
        Assert.Equal("3 s hold", dose.Modifier);
        Assert.Equal(move.Name, model.Title);
    }

    [Fact]
    public void testAPerSideStrengthMoveSwitchesAtTheHalfwayChime()
    {
        var move = StrengthMove("END-35");
        var clock = new ManualClock(start);
        var chimes = new RecordingChimePlayer();
        var model = MicroCountIn(new MicroPanelBreak(StrengthMicro(["END-35"], 60)), BreakMode.Strength, clock);
        model.Chimes = chimes;
        model.BeginMicroRunning(clock.Now);

        Assert.EndsWith("Switch feet at the chime.", move.Instructions, StringComparison.Ordinal);
        Assert.True(model.Body == move.Instructions, "an instruction that already names the chime is not repeated");
        Assert.True(model.MicroDose?.Line == "30 s each side", "a lone move runs the minute, 30 s a side (LIB-16)");

        clock.Advance(5);
        model.Tick();
        Assert.Equal(BreakSide.Left, model.MicroSide);
        clock.Advance(30);
        model.Tick();
        Assert.Equal(BreakSide.Right, model.MicroSide);
        Assert.Equal(new TimerDiscMode.HalfShare(1), model.DiscMode);
        Assert.True(chimes.Count(Chime.Transition) == 2, "one as the move appears, one at halfway");
    }

    [Fact]
    public void testAPerSideInstructionWithoutTheChimeGainsIt()
    {
        var move = StrengthMove("END-06");
        Assert.True(move.PerSide);
        Assert.DoesNotContain("chime", move.Instructions, StringComparison.Ordinal);
        var panel = new MicroPanelBreak(StrengthMicro(["END-06"], 60));
        var shown = Assert.Single(panel.Moves.Take(1));
        Assert.Equal($"{move.Instructions} Switch at the chime.", panel.Instructions(shown));
    }

    [Fact]
    public void testTwoStrengthMovesRunWithALeadInBeforeTheSecond()
    {
        var micro = StrengthMicro(["END-31", "END-37"], 30);
        var panel = new MicroPanelBreak(micro);
        Assert.Equal(micro.TotalSeconds, panel.TotalSeconds);
        Assert.Equal(40, panel.StartsAt(1));

        var clock = new ManualClock(start);
        var model = MicroCountIn(panel, BreakMode.Strength, clock);
        model.BeginMicroRunning(clock.Now);
        clock.Advance(37);
        model.Tick();
        Assert.Equal(StrengthMove("END-37").Name, model.Title);
        Assert.Equal("−0:03", model.DiscNumerals);
        Assert.Equal(new TimerDiscMode.LeadIn(), model.DiscMode);
        Assert.Equal(new DoseText(StrengthMove("END-37").Dose), model.MicroDose);
        Assert.True(model.Body == StrengthMove("END-37").Instructions, "a two-sided move has no side switch");
    }

    [Fact]
    public void testAMovementMicroBreakHasNoDoseLine()
    {
        var clock = new ManualClock(start);
        var circles = RoutineTestSupport.Library.Movement("CIR-06");
        Assert.NotNull(circles);
        var micro = new MicroPanelBreak(new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>([new RoutineBlock(circles, 60)])));
        var model = MicroCountIn(micro, BreakMode.Movement, clock);
        model.BeginMicroRunning(clock.Now);
        Assert.Null(model.MicroDose);
    }
}
