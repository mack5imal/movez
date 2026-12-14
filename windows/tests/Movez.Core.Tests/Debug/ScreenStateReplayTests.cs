using System.Globalization;
using System.Text.Json;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Parity;
using Movez.Core.Tests.Routine;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.Debug;

/// <summary>
/// Rebuilds the state behind every snapshot surface the Windows app can draw so far and compares it
/// with what the Mac app recorded in <c>Tests/movezTests/Fixtures/screen-states.json</c>
/// (<c>WindowsReferenceScreenStates</c>, DECISIONS 91), value for value.
/// </summary>
/// <remarks>
/// The fixture holds wall-clock strings the Mac built in UTC, so the fixtures are built in UTC too,
/// whatever this machine's zone. It is read from where the Mac app keeps it and never written from
/// here: when the two disagree, the port is wrong. Surfaces whose view models are not ported yet
/// (the menu, the mode sheets, Settings, the notice and the gallery) are compared by name, family
/// and size only, until the phase that ports them adds them to <see cref="State"/>.
/// </remarks>
[Trait("Category", "Fixture")]
public sealed class ScreenStateReplayTests
{
    public static string FixturePath => Path.Combine(
        RoutineTestSupport.RepoRoot, "Tests", "movezTests", "Fixtures", "screen-states.json");

    /// <summary>The families whose state this port rebuilds: the overlays and the floating panels.</summary>
    private static readonly HashSet<SnapshotFamily> PortedFamilies =
    [
        SnapshotFamily.Overlay, SnapshotFamily.StrengthOverlay, SnapshotFamily.Panel, SnapshotFamily.Micro, SnapshotFamily.StrengthPanel,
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
        foreach (var surface in SnapshotSurfaceExtensions.AllCases.Where(surface => PortedFamilies.Contains(surface.Family())))
        {
            var key = surface.RawValue();
            var expected = recorded[key];
            Assert.True(expected is not null, $"{key} is not in the fixture");
            var difference = ReferenceJson.FirstDifference(expected!["state"]!, State(surface), key);
            Assert.True(difference is null, difference);
            compared.Add(key);
        }
        Assert.Equal(38, compared.Count);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"screen states: {compared.Count} surfaces compared"));
        Console.WriteLine($"screen states surfaces: {string.Join(", ", compared)}");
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
    /// Nothing a ported surface draws from is written as opaque except closures, and no state holds
    /// a machine path.
    /// </summary>
    [Fact]
    public void testNoSurfaceStateHidesBehindAnOpaqueValue()
    {
        using var zone = SchedulerCalendar.OverrideCurrentTimeZone(TimeZoneInfo.Utc);
        foreach (var surface in SnapshotSurfaceExtensions.AllCases.Where(surface => PortedFamilies.Contains(surface.Family())))
        {
            var text = State(surface).CompactText;
            var opaque = text.Split("\"<opaque:").Skip(1).Select(rest => rest[..rest.IndexOf(">\"", StringComparison.Ordinal)]);
            Assert.All(opaque, type => Assert.Contains("->", type, StringComparison.Ordinal));
            Assert.DoesNotContain("\"/Users/", text, StringComparison.Ordinal);
            Assert.DoesNotContain(":\\\\", text, StringComparison.Ordinal);
        }
    }

    // What each surface is drawn from

    /// <summary>
    /// The state the surface's renderer draws: the overlay state for an overlay, and the panel
    /// snapshot's inputs (the view model and its placement) for a panel.
    /// </summary>
    public ReferenceJson State(SnapshotSurface surface) => surface.Family() switch
    {
        SnapshotFamily.Overlay => dump.Json(OverlayState(surface)),
        SnapshotFamily.StrengthOverlay => dump.Json(StrengthOverlayState(surface)),
        SnapshotFamily.Panel or SnapshotFamily.Micro or SnapshotFamily.StrengthPanel => PanelInputs(surface),
        _ => throw new InvalidOperationException($"{surface.RawValue()}'s state is not ported yet"),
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
