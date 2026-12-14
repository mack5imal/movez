using System.Globalization;
using Movez.Core.Audio;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;
using Movez.Core.Tests.Strength;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.Core.Tests.UI;

using Kind = StrengthSessionTimeline.Kind;

/// <summary>
/// The overlay is read from standing distance and the panels appear while the user is typing. Both
/// have to work for someone who cannot see them at all.
/// </summary>
/// <remarks>
/// The words a screen reader hears are worked out in this layer, so they are checked here. The Mac
/// tests that read SwiftUI view source for accessibility modifiers are mapped "n/a": the Windows
/// views are WPF, and their automation names are the WPF phases' to check.
/// </remarks>
public sealed class AccessibilityTests
{
    [Fact]
    public void testTheTimerDiscSpeaksItsCountdownAndWhatItDoes()
    {
        Assert.Equal("0:42, NEXT →", TimerDisc.Announcement("0:42", "NEXT →"));
        Assert.Equal("32", TimerDisc.Announcement("32", null));
    }

    [Fact]
    public void testTheSequenceStripNamesEachBlockAndWhichIsCurrent()
    {
        var items = SnapshotFixtures.Strip(2);
        var strip = new SequenceStrip(items);

        Assert.Equal("March in place, block 1 of 5, done", strip.Announcement(items[0]));
        Assert.Equal("Hip flexor /side, block 3 of 5, current", strip.Announcement(items[2]));
        Assert.Equal("Box breathing, block 5 of 5, upcoming", strip.Announcement(items[4]));
    }

    // The mode surfaces

    /// <summary>A strength overlay at set 1, <paramref name="seconds"/> into the set.</summary>
    private static StrengthOverlayViewModel StrengthOverlay(double seconds)
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var viewModel = new StrengthOverlayViewModel(
            StrengthTimelineFixture.StrengthBreak(), clock.Now, clock,
            chimes: new RecordingChimePlayer(), snoozesLeft: 2, skipsToday: 1, mode: Movez.Core.Modes.BreakMode.Strength);
        var ticks = 0;
        while (viewModel.State.Segment != Kind.Set(1) && ticks < 1_000)
        {
            clock.Advance(1);
            viewModel.Tick();
            ticks += 1;
        }
        clock.Advance(seconds);
        viewModel.Tick();
        return viewModel;
    }

    /// <summary>The meter's fill has no words, so the whole meter reads as its counter.</summary>
    [Fact]
    public void testTheRepMeterReadsAsItsCounter()
    {
        var viewModel = StrengthOverlay(19.5);
        var pacer = viewModel.State.Pacer;
        Assert.NotNull(pacer);

        Assert.Equal("Rep 7 of 12", new RepMeter(pacer).Announcement);
        Assert.Equal("Rep 7 of 12", new RepMeter(pacer, ReduceMotion: true).Announcement);
    }

    /// <summary>The Done disc names its action as well as the time left in the set.</summary>
    /// <remarks>
    /// The Mac reads the disc off its view, which draws one whenever the card shows (the break is
    /// not closed) and wires it to the Done action; the Windows view draws it from the same state.
    /// The Mac's last check, that the disc has an action and so is a button, is a check on the view,
    /// which is the WPF overlay's to make.
    /// </remarks>
    [Fact]
    public void testTheDoneDiscSaysItIsDone()
    {
        var viewModel = StrengthOverlay(10);
        Assert.False(viewModel.State.IsClosed, "the card, and the disc it hangs from, is on screen");

        Assert.Equal("DONE", viewModel.State.DiscLabel);
        Assert.Equal($"{viewModel.State.DiscNumerals}, DONE", TimerDisc.Announcement(viewModel.State.DiscNumerals, viewModel.State.DiscLabel));
    }

    /// <summary>
    /// Past two modes the menu collapses the inactive segments to their glyphs; each one is still
    /// announced by its mode's name.
    /// </summary>
    [Fact]
    public void testEveryModeSegmentIsNamedEvenWhenItShowsOnlyItsGlyph()
    {
        var modes = SnapshotFixtures.SheetModes;
        Assert.True(ModeSegmentedControl.CollapsesInactive(ModeSegmentedControl.Variant.Dropdown, modes.Count));

        Assert.Equal(new List<string> { "Movement", "Strength", "100s", "PT" }, modes.Select(ModeSegmentedControl.Announcement));
        Assert.True(modes.All(mode => ModeSegmentedControl.Announcement(mode).Length > 0));
    }

    /// <summary>
    /// The text the mode surfaces add, on what it is drawn over: the counter and badge in accent,
    /// the dose and names in text, the weight-guidance chips' tinted fill and the mode control.
    /// </summary>
    [Fact]
    public void testContrastOnTheModeSurfaces()
    {
        var panel = Contrast.Composite(Tokens.Panel, Tokens.Ink);
        var badgeFill = Contrast.Composite(Tokens.AccentTintBadge, panel);
        var segmentFill = Contrast.Composite(Tokens.AccentTintSegmented, panel);
        var pairs = new List<(string Name, double Ratio)>
        {
            ("rep counter, text on panel", Contrast.Ratio(Tokens.Text, panel)),
            ("switch cue, accent on panel", Contrast.Ratio(Tokens.Accent, panel)),
            ("weight guidance, text on its fill", Contrast.Ratio(Tokens.Text, badgeFill)),
            ("weight guidance, text2 on its fill", Contrast.Ratio(Tokens.Text2, badgeFill)),
            ("mode segment, text2 on its track", Contrast.Ratio(Tokens.Text2, segmentFill)),
            ("selected mode segment, ink on accent", Contrast.Ratio(Tokens.Ink, Tokens.Accent)),
        };
        foreach (var (name, ratio) in pairs)
        {
            Assert.True(ratio >= Contrast.Aa, $"{name}: {ratio}");
        }
    }

    // Reduce Motion

    [Fact]
    public void testReduceMotionTurnsTheOverlayAnimationsOff()
    {
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var routine = RoutineTestSupport.Builder.Build(new RoutineContext());

        var animated = new OverlayViewModel(routine, clock.Now, clock, reduceMotion: false);
        var still = new OverlayViewModel(routine, clock.Now, clock, reduceMotion: true);

        Assert.True(animated.AnimationsEnabled);
        Assert.False(still.AnimationsEnabled, "the first thing to go when the system asks for less motion");
    }

    // Contrast

    /// <summary>WCAG 2.1 contrast for every pairing the app actually draws.</summary>
    [Fact]
    public void testContrastRatios()
    {
        var panel = Contrast.Composite(Tokens.Panel, Tokens.Ink);
        var pairs = new List<(string Name, double Ratio)>
        {
            ("accent on ink", Contrast.Ratio(Tokens.Accent, Tokens.Ink)),
            ("ink on accent", Contrast.Ratio(Tokens.Ink, Tokens.Accent)),
            ("text on panel", Contrast.Ratio(Tokens.Text, panel)),
            ("text2 on panel", Contrast.Ratio(Tokens.Text2, panel)),
            ("text3 on panel", Contrast.Ratio(Tokens.Text3, panel)),
            ("accent on panel", Contrast.Ratio(Tokens.Accent, panel)),
            ("warn on panel", Contrast.Ratio(Tokens.Warn, panel)),
            ("accent on panelSolid", Contrast.Ratio(Tokens.Accent, Tokens.PanelSolid)),
        };

        var report = string.Join("\n", pairs.Select(pair =>
            string.Create(CultureInfo.InvariantCulture, $"{pair.Name,-18} {pair.Ratio:F2}:1")));
        RoutineTestSupport.Write(report, "contrast.txt");

        Assert.True(Contrast.Ratio(Tokens.Accent, Tokens.Ink) >= 4.5, report);
        Assert.True(Contrast.Ratio(Tokens.Ink, Tokens.Accent) >= 4.5, report);
        Assert.True(Contrast.Ratio(Tokens.Text, panel) >= 4.5, report);
        Assert.True(Contrast.Ratio(Tokens.Text2, panel) >= 4.5, report);
        // The hollow lead-in disc draws its numerals in accent on the solid panel colour.
        Assert.True(Contrast.Ratio(Tokens.Accent, Tokens.PanelSolid) >= 4.5, report);
        // text3 is decorative (shortcut glyphs, ids, captions) and is recorded, not gated.
        Assert.True(Contrast.Ratio(Tokens.Text3, panel) > 1);
    }
}
