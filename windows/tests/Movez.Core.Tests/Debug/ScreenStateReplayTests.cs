using System.Globalization;
using System.Text.Json;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Parity;
using Movez.Core.Tests.Routine;
using Movez.Core.UI.MenuBar;
using Movez.Core.UI.Notice;
using Movez.Core.UI.Panels;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.Debug;

/// <summary>
/// Rebuilds the state behind every one of the 66 snapshot surfaces and compares it with what the
/// Mac app recorded in <c>Tests/movezTests/Fixtures/screen-states.json</c>
/// (<c>WindowsReferenceScreenStates</c>, DECISIONS 91), value for value.
/// </summary>
/// <remarks>
/// The fixture holds wall-clock strings the Mac built in UTC, so the fixtures are built in UTC too,
/// whatever this machine's zone. It is read from where the Mac app keeps it and never written from
/// here: when the two disagree, the port is wrong. The one value left out of the comparison is in
/// <see cref="ExpectedDifferences"/>.
/// </remarks>
[Trait("Category", "Fixture")]
public sealed class ScreenStateReplayTests
{
    public static string FixturePath => Path.Combine(
        RoutineTestSupport.RepoRoot, "Tests", "movezTests", "Fixtures", "screen-states.json");

    /// <summary>
    /// The values the Windows states leave out by design, each named, with the families it applies
    /// to and the key it is recorded under. There is exactly one: the Focus filter row (SPEC S11,
    /// DECISIONS 94). Windows has no Focus filter, so its settings model has no row for one; a Mac
    /// state that held one would be left out here and nowhere else. The Mac keeps its Focus filter
    /// in the system's Focus settings rather than in Movez's Settings, so today's fixture holds no
    /// such value and the entry removes nothing; the test prints how many it removed. The Settings
    /// "Focus" row that both apps do have is the movement focus (DECISIONS 34), and it is compared
    /// like everything else.
    /// </summary>
    public static readonly IReadOnlyList<(string Name, SnapshotFamily Family, string Key)> ExpectedDifferences =
    [
        ("Focus filter row", SnapshotFamily.Settings, "focusFilter"),
    ];

    private readonly ReferenceDump dump = new();

    [Fact]
    public void testScreenStatesMatchTheRecordedFixture()
    {
        using var zone = SchedulerCalendar.OverrideCurrentTimeZone(TimeZoneInfo.Utc);
        var fixture = LoadFixture();
        Assert.Equal("UTC", fixture["format"]?["timeZone"]?.Text);
        var recorded = fixture["surfaces"]!;

        var compared = new List<string>();
        var excluded = ExpectedDifferences.ToDictionary(difference => difference.Name, _ => 0, StringComparer.Ordinal);
        foreach (var surface in SnapshotSurfaceExtensions.AllCases)
        {
            var key = surface.RawValue();
            var expected = recorded[key];
            Assert.True(expected is not null, $"{key} is not in the fixture");
            var expectedState = expected!["state"]!;
            var actualState = State(surface);
            foreach (var (name, family, field) in ExpectedDifferences.Where(difference => difference.Family == surface.Family()))
            {
                var removed = 0;
                expectedState = Without(expectedState, field, ref removed);
                actualState = Without(actualState, field, ref removed);
                excluded[name] += removed;
            }
            var difference = ReferenceJson.FirstDifference(expectedState, actualState, key);
            Assert.True(difference is null, difference);
            compared.Add(key);
        }
        Assert.Equal(66, compared.Count);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"screen states: {compared.Count} surfaces compared"));
        Console.WriteLine($"screen states surfaces: {string.Join(", ", compared)}");
        foreach (var (name, family, field) in ExpectedDifferences)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"screen states excluded: {name} ({family}, key \"{field}\") — {excluded[name]} values left out"));
        }
    }

    /// <summary>
    /// Every surface the Mac app renders exists here under the same raw value, in the same family
    /// and at the same logical size, so a Windows PNG can be laid over its Mac twin.
    /// </summary>
    [Fact]
    public void testEverySurfaceHasTheMacsNameFamilyAndSize()
    {
        var recorded = LoadFixture()["surfaces"]!;
        var surfaces = SnapshotSurfaceExtensions.AllCases;
        Assert.Equal(66, surfaces.Count);
        Assert.Equal(recorded.Fields.Select(field => field.Key).Order(StringComparer.Ordinal),
            surfaces.Select(surface => surface.RawValue()).Order(StringComparer.Ordinal));
        foreach (var surface in surfaces)
        {
            var key = surface.RawValue();
            var entry = recorded[key]!;
            Assert.Equal(key, entry["surface"]!.Text);
            Assert.Equal(entry["family"]!.Text, dump.Json(surface.Family()).Text);
            var size = surface.Size();
            var logical = ReferenceJson.Map(("w", ReferenceDump.SwiftDouble(size.Width)), ("h", ReferenceDump.SwiftDouble(size.Height)));
            var difference = ReferenceJson.FirstDifference(entry["logicalSize"]!, logical, $"{key}.logicalSize");
            Assert.True(difference is null, difference);
        }
    }

    /// <summary>
    /// Nothing a surface draws from is written as opaque except closures and the framework objects
    /// the Mac writes as opaque too (a settings backend, a subscription), and no state holds a
    /// machine path.
    /// </summary>
    [Fact]
    public void testNoSurfaceStateHidesBehindAnOpaqueValue()
    {
        using var zone = SchedulerCalendar.OverrideCurrentTimeZone(TimeZoneInfo.Utc);
        foreach (var surface in SnapshotSurfaceExtensions.AllCases)
        {
            var text = State(surface).CompactText;
            var opaque = text.Split("\"<opaque:").Skip(1).Select(rest => rest[..rest.IndexOf(">\"", StringComparison.Ordinal)]);
            Assert.All(opaque, type => Assert.True(
                type.Contains("->", StringComparison.Ordinal) || FrameworkOpaques.Contains(type), $"{surface.RawValue()}: <opaque:{type}>"));
            Assert.DoesNotContain("\"/Users/", text, StringComparison.Ordinal);
            Assert.DoesNotContain(":\\\\", text, StringComparison.Ordinal);
        }
    }

    /// <summary>The framework objects the Mac's settings and notice states write as opaque.</summary>
    private static readonly HashSet<string> FrameworkOpaques = new(StringComparer.Ordinal) { "NSUserDefaults", "AnyCancellable" };

    /// <summary>The value with every object field named <paramref name="key"/> taken out, at any depth.</summary>
    private static ReferenceJson Without(ReferenceJson value, string key, ref int removed)
    {
        switch (value.Kind)
        {
            case ReferenceJson.JsonKind.Map:
                var fields = new List<KeyValuePair<string, ReferenceJson>>();
                foreach (var field in value.Fields)
                {
                    if (field.Key == key)
                    {
                        removed += 1;
                        continue;
                    }
                    fields.Add(KeyValuePair.Create(field.Key, Without(field.Value, key, ref removed)));
                }
                return ReferenceJson.Map(fields);
            case ReferenceJson.JsonKind.List:
                var items = new List<ReferenceJson>();
                foreach (var item in value.Items)
                {
                    items.Add(Without(item, key, ref removed));
                }
                return ReferenceJson.List(items);
            default:
                return value;
        }
    }

    // What each surface is drawn from

    /// <summary>
    /// The state the surface's renderer draws: the overlay state for an overlay; the snapshot
    /// wrapper's inputs for a panel (the view model and its placement) or the menu (the menu's state
    /// and whether a notice is pending); the settings or notice view model for a window; and the
    /// view's own inputs for the mode sheets and the gallery.
    /// </summary>
    public ReferenceJson State(SnapshotSurface surface) => surface.Family() switch
    {
        SnapshotFamily.Gallery => dump.Json(new GalleryInputs()),
        SnapshotFamily.Overlay => dump.Json(OverlayState(surface)),
        SnapshotFamily.StrengthOverlay => dump.Json(StrengthOverlayState(surface)),
        SnapshotFamily.Panel or SnapshotFamily.Micro or SnapshotFamily.StrengthPanel => PanelInputs(surface),
        SnapshotFamily.Menu => MenuInputs(surface),
        SnapshotFamily.ModeSheet => ModeSheetInputs(surface),
        SnapshotFamily.Settings => dump.Json(SettingsViewModel(surface)),
        SnapshotFamily.Notice => dump.Json(NoticeViewModel(surface)),
        _ => throw new InvalidOperationException($"{surface.RawValue()} has no family"),
    };

    private ReferenceJson MenuInputs(SnapshotSurface surface)
    {
        MenuBarState? state = surface switch
        {
            SnapshotSurface.MenuSitting => SnapshotFixtures.MenuSitting(),
            SnapshotSurface.MenuPaused => SnapshotFixtures.MenuPaused(),
            SnapshotSurface.MenuOffHours or SnapshotSurface.MenuNotice => SnapshotFixtures.MenuOffHours(),
            SnapshotSurface.MenuAway => SnapshotFixtures.MenuAway(),
            SnapshotSurface.MenuStrength => SnapshotFixtures.MenuStrength(),
            SnapshotSurface.MenuStrengthPaused => SnapshotFixtures.MenuStrengthPaused(),
            SnapshotSurface.MenuStrengthOffHours => SnapshotFixtures.MenuStrengthOffHours(),
            SnapshotSurface.MenuStrengthAway => SnapshotFixtures.MenuStrengthAway(),
            _ => null,
        };
        return state is null ? ReferenceJson.Null : dump.Json(new MenuSnapshot(state, surface == SnapshotSurface.MenuNotice));
    }

    private ReferenceJson ModeSheetInputs(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.MenuIcon => dump.Json(new MenuIconStrip()),
        SnapshotSurface.MenuIconStrength => dump.Json(new MenuIconStrip(SnapshotFixtures.StrengthMode)),
        SnapshotSurface.MenuIcons => dump.Json(new MenuIconSheet(MenuBarMode.Sitting)),
        SnapshotSurface.MenuIconsPaused => dump.Json(new MenuIconSheet(MenuBarMode.Paused)),
        SnapshotSurface.MenuIconsOffHours => dump.Json(new MenuIconSheet(MenuBarMode.OffHours)),
        SnapshotSurface.ModeBadges => dump.Json(new ModeBadgeSheet()),
        _ => ReferenceJson.Null,
    };

    private static SettingsViewModel? SettingsViewModel(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.Settings => SnapshotFixtures.SettingsViewModel(),
        SnapshotSurface.SettingsHours => SnapshotFixtures.SettingsViewModel(Movez.Core.UI.Settings.SettingsViewModel.Sheet.WorkingHours),
        SnapshotSurface.SettingsLibrary => SnapshotFixtures.SettingsViewModel(Movez.Core.UI.Settings.SettingsViewModel.Sheet.Library, search: "hip"),
        SnapshotSurface.SettingsExceptions => SnapshotFixtures.SettingsViewModel(Movez.Core.UI.Settings.SettingsViewModel.Sheet.Exceptions),
        SnapshotSurface.SettingsCustom => SnapshotFixtures.SettingsViewModel(preset: PresetId.Custom),
        SnapshotSurface.SettingsStrength => SnapshotFixtures.StrengthSettingsViewModel(),
        SnapshotSurface.SettingsStrengthLibrary => SnapshotFixtures.StrengthSettingsViewModel(Movez.Core.UI.Settings.SettingsViewModel.Sheet.ModeLibrary),
        SnapshotSurface.SettingsStrengthSetup => SnapshotFixtures.StrengthSetupViewModel(),
        SnapshotSurface.Debug => SnapshotFixtures.DebugSettingsViewModel(),
        _ => null,
    };

    private static NoticeViewModel? NoticeViewModel(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.Notice => SnapshotFixtures.NoticeViewModel(Movez.Core.UI.Notice.NoticeViewModel.NoticeMode.Accept),
        SnapshotSurface.NoticeEnd => SnapshotFixtures.NoticeViewModel(Movez.Core.UI.Notice.NoticeViewModel.NoticeMode.Accept, reachedEnd: true),
        SnapshotSurface.NoticeRead => SnapshotFixtures.NoticeViewModel(Movez.Core.UI.Notice.NoticeViewModel.NoticeMode.Read),
        _ => null,
    };

    private static Movez.Core.UI.Overlay.OverlayState? OverlayState(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.OverlayFull => SnapshotFixtures.OverlayRunning(),
        SnapshotSurface.OverlayLeadIn => SnapshotFixtures.OverlayLeadIn(),
        SnapshotSurface.OverlayPaused => SnapshotFixtures.OverlayPaused(),
        SnapshotSurface.OverlaySide => SnapshotFixtures.OverlaySide(),
        SnapshotSurface.OverlayLongName => SnapshotFixtures.OverlayLongName(),
        _ => null,
    };

    private static Movez.Core.UI.Overlay.StrengthOverlayState? StrengthOverlayState(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.OverlayStrengthSet => SnapshotFixtures.StrengthSet(),
        SnapshotSurface.OverlayStrengthWarmUp => SnapshotFixtures.StrengthWarmUp(),
        SnapshotSurface.OverlayStrengthLeadIn => SnapshotFixtures.StrengthLeadIn(),
        SnapshotSurface.OverlayStrengthRest => SnapshotFixtures.StrengthRest(),
        SnapshotSurface.OverlayStrengthCoolDown => SnapshotFixtures.StrengthCoolDown(),
        SnapshotSurface.OverlayStrengthSide => SnapshotFixtures.StrengthSide(),
        SnapshotSurface.OverlayStrengthHold => SnapshotFixtures.StrengthHold(),
        SnapshotSurface.OverlayStrengthPaused => SnapshotFixtures.StrengthPaused(),
        SnapshotSurface.OverlayStrengthReducedMotion => SnapshotFixtures.StrengthReducedMotion(),
        SnapshotSurface.OverlayStrengthLongDose => SnapshotFixtures.StrengthLongDose(),
        SnapshotSurface.OverlayStrengthRelaxed => SnapshotFixtures.StrengthRelaxed(),
        SnapshotSurface.OverlayEndRange => SnapshotFixtures.EndRange(),
        SnapshotSurface.OverlayEndRangeLeadIn => SnapshotFixtures.EndRangeLeadIn(),
        SnapshotSurface.OverlayEndRangeSide => SnapshotFixtures.EndRangeSide(),
        SnapshotSurface.OverlayEndRangePaused => SnapshotFixtures.EndRangePaused(),
        _ => null,
    };

    private ReferenceJson PanelInputs(SnapshotSurface surface)
    {
        if (PanelViewModel(surface) is not { } model)
        {
            return ReferenceJson.Null;
        }
        var placement = surface == SnapshotSurface.Toast ? PanelSnapshot.PanelPlacement.TopRight : PanelSnapshot.PanelPlacement.TopCentre;
        return dump.Json(new PanelSnapshot(model, placement));
    }

    private static PanelViewModel? PanelViewModel(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.HeadsUp => SnapshotFixtures.HeadsUp(),
        SnapshotSurface.HeadsUpDeferred => SnapshotFixtures.HeadsUp(deferred: true),
        SnapshotSurface.Toast => SnapshotFixtures.AwayToast(),
        SnapshotSurface.MicroCountIn => SnapshotFixtures.MicroCountIn(),
        SnapshotSurface.MicroFirstLeadIn => SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroFirstLeadInElapsed),
        SnapshotSurface.MicroRunning => SnapshotFixtures.MicroRunning(),
        SnapshotSurface.MicroLeadIn => SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroLeadInElapsed),
        SnapshotSurface.MicroSecond => SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroSecondElapsed),
        SnapshotSurface.MicroSide =>
            SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroSideElapsed, new MicroPanelBreak(SnapshotFixtures.MicroSideBreak())),
        _ => StrengthPanelViewModel(surface),
    };

    private static PanelViewModel? StrengthPanelViewModel(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.HeadsUpStrength => SnapshotFixtures.StrengthHeadsUp(),
        SnapshotSurface.HeadsUpStrengthEndRange => SnapshotFixtures.StrengthHeadsUp(HeadsUpAnnouncement.EndRange),
        SnapshotSurface.HeadsUpStrengthDeferred => SnapshotFixtures.StrengthHeadsUp(deferred: true),
        SnapshotSurface.MicroStrengthCountIn => SnapshotFixtures.StrengthMicroCountIn(),
        SnapshotSurface.MicroStrengthLeadIn => SnapshotFixtures.StrengthMicroRunning(SnapshotFixtures.MicroFirstLeadInElapsed),
        SnapshotSurface.MicroStrengthRunning => SnapshotFixtures.StrengthMicroRunning(),
        SnapshotSurface.MicroStrengthSide => SnapshotFixtures.StrengthMicroRunning(SnapshotFixtures.MicroSideElapsed, perSide: true),
        SnapshotSurface.MicroStrengthSecond => SnapshotFixtures.StrengthMicroRunning(SnapshotFixtures.MicroLeadInElapsed),
        SnapshotSurface.MicroStrengthLongText => SnapshotFixtures.StrengthMicroLongText(),
        _ => null,
    };

    private static ReferenceJson LoadFixture()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FixturePath));
        return ReferenceJson.From(document.RootElement);
    }
}
