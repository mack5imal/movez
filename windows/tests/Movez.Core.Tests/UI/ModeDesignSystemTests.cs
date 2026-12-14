using System.Text.RegularExpressions;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Modes;
using Movez.Core.Strength;
using Movez.Core.Tests.Routine;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Tests.UI;

/// <summary>
/// The mode design system: glyphs looked up through the definition, the badge's words, the tray
/// icon's numbers, the rep meter's two looks and the colour rules. The tests that draw (the tray
/// icon's pixels, a rendered badge, a resolved face) are the app's <c>ModeDesignSystemTests</c>.
/// </summary>
public sealed partial class ModeDesignSystemTests
{
    /// <summary>
    /// A mode that exists only here. Its glyph ids are the design's, its definition is not in the
    /// standard table, and nothing in the app was changed to serve it.
    /// </summary>
    internal static readonly ModeDefinition Hundreds = new()
    {
        Id = "hundreds-test",
        DisplayName = "100s",
        EyebrowWord = "100s",
        BadgeGlyph = "mode.hundreds",
        MenuBarGlyph = "mode.pt",
        SettingsGroup = new ModeSettingsGroup("hundreds-test", "100s"),
        IsSetUp = null,
    };

    // Glyphs come from the definition

    [Fact]
    public void testEachModesBadgeAndMenuBarGlyphComeFromItsDefinition()
    {
        foreach (var definition in ModeDefinition.All.Append(Hundreds))
        {
            Assert.Equal(definition.BadgeGlyph, new ModeBadge(definition).Glyph?.Id);
            Assert.Equal(definition.MenuBarGlyph, ModeGlyph.MenuBar(definition)?.Id);
        }
        Assert.Equal("mode.movement", new ModeBadge(BreakMode.Movement.Definition()).Glyph?.Id);
        Assert.Equal("mode.strength", new ModeBadge(BreakMode.Strength.Definition()).Glyph?.Id);
        // The two glyphs are separate fields, so the test mode wears different ones.
        Assert.Equal("mode.hundreds", new ModeBadge(Hundreds).Glyph?.Id);
        Assert.Equal("mode.pt", ModeGlyph.MenuBar(Hundreds)?.Id);
        Assert.Null(ModeGlyph.Named("mode.unknown"));
    }

    [Fact]
    public void testANameInACapitalsStyleUsesTheEyebrowWord()
    {
        var hundreds = new ModeBadge(Hundreds, ModeBadge.BadgeSize.Overlay, ModeBadge.Label.Name, MovezType.EyebrowOverlay);
        Assert.Equal("100s", hundreds.Text);
        Assert.False(hundreds.ResolvedStyle.Uppercase);
        var strength = new ModeBadge(BreakMode.Strength.Definition(), ModeBadge.BadgeSize.Overlay, ModeBadge.Label.Name, MovezType.EyebrowOverlay);
        Assert.Equal("STRENGTH", strength.Text);
        // Outside a capitals style the name stays as the definition writes it.
        Assert.Equal("Strength", new ModeBadge(BreakMode.Strength.Definition(), ModeBadge.BadgeSize.Dropdown, ModeBadge.Label.Name).Text);
    }

    [Fact]
    public void testEyebrowsReadAsTheDesignWritesThem()
    {
        Assert.Equal("MOVEMENT BREAK", ModeBadge.TextFor(BreakMode.Movement.Definition(), ModeBadge.Label.BreakEyebrow));
        Assert.Equal("MOVEMENT MICRO-BREAK", ModeBadge.TextFor(BreakMode.Movement.Definition(), ModeBadge.Label.MicroBreakEyebrow));
        Assert.Equal("STRENGTH BREAK", ModeBadge.TextFor(BreakMode.Strength.Definition(), ModeBadge.Label.BreakEyebrow));
        Assert.Equal("Strength", ModeBadge.TextFor(BreakMode.Strength.Definition(), ModeBadge.Label.Name));
        Assert.Equal("100s MICRO-BREAK", ModeBadge.TextFor(SnapshotFixtures.HundredsMode, ModeBadge.Label.MicroBreakEyebrow));
        Assert.Equal("PT BREAK", ModeBadge.TextFor(SnapshotFixtures.PersonalTrainingMode, ModeBadge.Label.BreakEyebrow));
        Assert.Equal("PT MICRO-BREAK", ModeBadge.TextFor(SnapshotFixtures.PersonalTrainingMode, ModeBadge.Label.MicroBreakEyebrow));
        Assert.Equal("PT", ModeBadge.TextFor(SnapshotFixtures.PersonalTrainingMode, ModeBadge.Label.Name));
        // The sheet-only modes never reach the app's table.
        foreach (var fixture in new[] { SnapshotFixtures.HundredsMode, SnapshotFixtures.PersonalTrainingMode })
        {
            Assert.Null(ModeDefinitionTable.Standard.Definition(fixture.Id));
        }
    }

    [Fact]
    public void testTheDropdownCollapsesInactiveModesOnlyPastTwo()
    {
        Assert.False(ModeSegmentedControl.CollapsesInactive(ModeSegmentedControl.Variant.Dropdown, modeCount: 2));
        Assert.True(ModeSegmentedControl.CollapsesInactive(ModeSegmentedControl.Variant.Dropdown, modeCount: 3));
        Assert.False(ModeSegmentedControl.CollapsesInactive(ModeSegmentedControl.Variant.Settings, modeCount: 4));
    }

    // Tray icon states

    [Fact]
    public void testTheIconStatesUseTheDesignsOpacities()
    {
        Assert.Equal(18, MenuBarIcon.PointSize);
        Assert.Equal(0.35, MenuBarIcon.RingAlpha(MenuBarMode.Sitting), 0.001);
        Assert.Equal(0.75, MenuBarIcon.RingAlpha(MenuBarMode.Paused), 0.001);
        Assert.Equal(0.55, MenuBarIcon.RingAlpha(MenuBarMode.OffHours), 0.001);
        Assert.Equal(0.60, MenuBarIcon.RingAlpha(MenuBarMode.Away), 0.001);
        Assert.Equal(0.55, MenuBarIcon.GlyphAlpha(MenuBarMode.OffHours), 0.001);
        foreach (var mode in new[] { MenuBarMode.Sitting, MenuBarMode.Paused, MenuBarMode.Away })
        {
            Assert.Equal(1, MenuBarIcon.GlyphAlpha(mode));
        }
        Assert.True(MenuBarIcon.ShowsProgress(MenuBarMode.Sitting));
        Assert.False(MenuBarIcon.ShowsProgress(MenuBarMode.Paused));
        Assert.False(MenuBarIcon.ShowsProgress(MenuBarMode.Away));
    }

    [Fact]
    public void testOnlyThePausedRingIsDashedSixOnFiveInAHundred()
    {
        var dashes = MenuBarIcon.DashPattern(MenuBarMode.Paused);
        Assert.NotNull(dashes);
        var circumference = 2 * Math.PI * 8;
        Assert.Equal(circumference * 6 / 100, dashes[0], 0.001);
        Assert.Equal(circumference * 5 / 100, dashes[1], 0.001);
        Assert.Null(MenuBarIcon.DashPattern(MenuBarMode.Sitting));
        Assert.Null(MenuBarIcon.DashPattern(MenuBarMode.OffHours));
        Assert.Null(MenuBarIcon.DashPattern(MenuBarMode.Away));
    }

    // Rep meter

    [Fact]
    public void testTheRepMeterIsSteppedUnderReduceMotionAndSmoothOtherwiseFromOneState()
    {
        var pacer = RepPacer.Make(reps: 8, perSide: false, holdSeconds: null, paceSeconds: 3, switchSidesSeconds: 3);
        Assert.NotNull(pacer);
        // Rep 3, a quarter of the way up.
        var state = pacer.State(6.75);
        Assert.Equal(3, state.Rep);

        var stepped = Assert.IsType<RepMeterLook.Stepped>(new RepMeter(state, ReduceMotion: true).Look);
        Assert.Equal(8, stepped.Segments.Count);
        Assert.Equal(
            [
                RepMeterLook.Segment.Done, RepMeterLook.Segment.Done, RepMeterLook.Segment.Current, RepMeterLook.Segment.Later,
                RepMeterLook.Segment.Later, RepMeterLook.Segment.Later, RepMeterLook.Segment.Later, RepMeterLook.Segment.Later,
            ],
            stepped.Segments);

        var smooth = Assert.IsType<RepMeterLook.Smooth>(new RepMeter(state, ReduceMotion: false).Look);
        Assert.False(state.Level.IsStepped, "a smooth pacer reading");
        Assert.Equal(64 + 200 * state.Level.Fill, smooth.FillHeight, 0.001);
        Assert.Equal(RepPacerState.DirectionKind.Up, smooth.Chevron);

        // The pacer's own stepped reading gives the same ladder.
        var steppedReading = pacer.State(6.75, stepped: true);
        Assert.Equal(new RepMeterLook.Stepped(stepped.Segments), RepMeterLook.Make(steppedReading, reduceMotion: true));
    }

    [Fact]
    public void testTheRepMeterFillRunsFromOnePillToTheWholeTrack()
    {
        Assert.Equal(64, RepMeterLook.FillHeightFor(0));
        Assert.Equal(264, RepMeterLook.FillHeightFor(1));
        Assert.Equal(164, RepMeterLook.FillHeightFor(0.5));
    }

    [Fact]
    public void testTheSwitchCueEmptiesTheMeterInEitherLook()
    {
        var pacer = RepPacer.Make(reps: 4, perSide: true, holdSeconds: null, paceSeconds: 3, switchSidesSeconds: 3);
        Assert.NotNull(pacer);
        var cue = pacer.State(13);
        Assert.Equal("Switch sides", cue.Counter);
        Assert.Equal(new RepMeterLook.SwitchCue(), RepMeterLook.Make(cue, reduceMotion: false));
        Assert.Equal(new RepMeterLook.SwitchCue(), RepMeterLook.Make(cue, reduceMotion: true));
    }

    // By badge, not colour (S12)

    /// <summary>
    /// No colour is read through a mode-dependent path: the mode definitions name no colour, and
    /// the tokens know nothing of modes. Run over the files directly, as
    /// <c>ModeExtensibilityTests.testModeBranchingLivesOnlyInTheModesFolder</c> is, on both apps'
    /// sources.
    /// </summary>
    [Fact]
    public void testNoColourIsReadThroughAModeDependentPath()
    {
        var root = RoutineTestSupport.RepoRoot;
        var folders = new[]
        {
            (Path.Combine(root, "Sources", "movez", "Modes"), "*.swift"),
            (Path.Combine(root, "windows", "src", "Movez.Core", "Modes"), "*.cs"),
        };
        var offenders = new List<string>();
        foreach (var (folder, pattern) in folders)
        {
            var files = Directory.GetFiles(folder, pattern);
            Assert.True(files.Length > 0, $"the mode definitions were found in {folder}");
            offenders.AddRange(files.Where(file => Colour().IsMatch(File.ReadAllText(file))).Select(Path.GetFileName)!);
        }
        Assert.True(offenders.Count == 0, $"a mode definition names a colour: {string.Join(", ", offenders)}");

        var swiftTokens = File.ReadAllText(Path.Combine(root, "Sources", "movez", "UI", "DesignSystem", "Tokens.swift"));
        Assert.True(swiftTokens.Contains("static let accent", StringComparison.Ordinal), "Tokens.swift was read");
        Assert.DoesNotContain("mode", swiftTokens, StringComparison.OrdinalIgnoreCase);
        var tokens = File.ReadAllText(Path.Combine(root, "windows", "src", "Movez.Core", "UI", "DesignSystem", "Tokens.cs"));
        Assert.True(tokens.Contains("public static readonly MovezColor Accent", StringComparison.Ordinal), "Tokens.cs was read");
        Assert.DoesNotContain("mode", tokens, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"Tokens\.|MovezColor|Color")]
    private static partial Regex Colour();
}
