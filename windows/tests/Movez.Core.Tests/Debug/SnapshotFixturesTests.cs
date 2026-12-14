using Movez.Core.Debug.Fixtures;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.Tests.Parity;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.Debug;

/// <summary>
/// The snapshot fixtures are how a UI change is reviewed, so a fixture that quietly draws the wrong
/// thing (an empty card, the wrong moment, another surface's picture) defeats the point. These
/// check what is in them (UI-12, UI-13).
/// </summary>
public sealed class SnapshotFixturesTests
{
    // Every surface has its own fixture

    /// <summary>
    /// The Mac asks its renderer for each surface's fixture view. The Windows renderer is the WPF
    /// app's; what it draws each surface from is the state <see cref="ScreenStateReplayTests.State"/>
    /// builds, so a surface with no fixture is one whose state comes back empty.
    /// </summary>
    [Fact]
    public void testEverySurfaceHasAFixtureOfItsOwn()
    {
        using var zone = SchedulerCalendar.OverrideCurrentTimeZone(TimeZoneInfo.Utc);
        var replay = new ScreenStateReplayTests();
        var missing = SnapshotSurfaceExtensions.AllCases
            .Where(surface => replay.State(surface).Kind == ReferenceJson.JsonKind.Null)
            .Select(surface => surface.RawValue())
            .ToList();
        Assert.Equal(new List<string>(), missing);
    }

    // The strength overlay fixtures

    /// <summary>Each strength overlay fixture shows a move, at the segment it was driven to.</summary>
    [Fact]
    public void testEveryStrengthOverlayFixtureIsFilledInAtItsMoment()
    {
        var expected = new List<OverlayFixture>
        {
            new("set", SnapshotFixtures.StrengthSet(), StrengthSessionTimeline.Kind.Set(1)),
            new("warm-up", SnapshotFixtures.StrengthWarmUp(), StrengthSessionTimeline.Kind.WarmUp),
            new("lead-in", SnapshotFixtures.StrengthLeadIn(), StrengthSessionTimeline.Kind.LeadIn),
            new("rest", SnapshotFixtures.StrengthRest(), StrengthSessionTimeline.Kind.Rest(2)),
            new("cool-down", SnapshotFixtures.StrengthCoolDown(), StrengthSessionTimeline.Kind.CoolDown),
            new("side", SnapshotFixtures.StrengthSide(), StrengthSessionTimeline.Kind.Set(2)),
            new("hold", SnapshotFixtures.StrengthHold(), StrengthSessionTimeline.Kind.Set(1)),
            new("paused", SnapshotFixtures.StrengthPaused(), StrengthSessionTimeline.Kind.Set(1)),
            new("reduced motion", SnapshotFixtures.StrengthReducedMotion(), StrengthSessionTimeline.Kind.Set(1)),
            new("long dose", SnapshotFixtures.StrengthLongDose(), StrengthSessionTimeline.Kind.Set(1)),
            new("relaxed", SnapshotFixtures.StrengthRelaxed(), StrengthSessionTimeline.Kind.Set(1)),
            new("end-range", SnapshotFixtures.EndRange(), StrengthSessionTimeline.Kind.Block(1)),
            new("end-range lead-in", SnapshotFixtures.EndRangeLeadIn(), null),
            new("end-range side", SnapshotFixtures.EndRangeSide(), StrengthSessionTimeline.Kind.Block(2)),
            new("end-range paused", SnapshotFixtures.EndRangePaused(), StrengthSessionTimeline.Kind.Block(1)),
        };
        foreach (var fixture in expected)
        {
            Assert.False(string.IsNullOrEmpty(fixture.State.MovementName), $"{fixture.Name} draws an empty card");
            Assert.True(fixture.State.Segment is not null, $"{fixture.Name} ran past the end of its break");
            if (fixture.Segment is { } segment)
            {
                Assert.Equal(segment, fixture.State.Segment);
            }
        }
    }

    // The strength panel fixtures

    [Fact]
    public void testEveryStrengthMicroFixtureHasAMicroBreak()
    {
        var panels = new List<(string Name, PanelViewModel Model)>
        {
            ("count-in", SnapshotFixtures.StrengthMicroCountIn()),
            ("running", SnapshotFixtures.StrengthMicroRunning()),
            ("side", SnapshotFixtures.StrengthMicroRunning(SnapshotFixtures.MicroSideElapsed, perSide: true)),
            ("long text", SnapshotFixtures.StrengthMicroLongText()),
        };
        foreach (var (name, model) in panels)
        {
            var micro = model.Micro;
            Assert.True(micro is not null, name);
            Assert.False(micro?.Moves.Count is null or 0, $"{name} has no moves");
        }
    }

    /// <summary>
    /// The long-text panel is the tallest a strength micro-break can be: the longest standing END
    /// name over the longest END instruction a micro-break can serve.
    /// </summary>
    [Fact]
    public void testTheLongTextMicroDrawsTheLongestNameOverTheLongestInstruction()
    {
        var library = SnapshotFixtures.StrengthLibrary;
        Assert.NotNull(library);
        // What the micro builder can serve: END, micro-eligible, never on the floor (DECISIONS 67).
        var eligible = library.Movements.Where(movement => movement.Bucket == StrengthBucket.End && movement.MicroEligible && !movement.OnFloor).ToList();
        var longestInstruction = eligible.MaxBy(movement => movement.Instructions.Length);
        Assert.NotNull(longestInstruction);
        var standing = eligible.Where(movement => StrengthPostures.Of(movement) == StrengthPosture.Standing).ToList();
        var longestName = standing.MaxBy(movement => movement.Name.Length);
        Assert.NotNull(longestName);

        var moves = SnapshotFixtures.StrengthMicroLongText().Micro?.Moves;
        var move = moves is { Count: > 0 } ? moves[0] : null;
        Assert.NotNull(move);
        Assert.Equal(longestInstruction.Instructions, move.Instructions);
        Assert.Equal(longestName.Name, move.Name);
        Assert.True(move.PerSide, "per side, so the switch cue is appended too");
    }
}

/// <summary>One strength overlay fixture: its name, its state, and the segment it was driven to (null for the opening lead-in, which has none yet).</summary>
internal sealed record OverlayFixture(string Name, StrengthOverlayState State, StrengthSessionTimeline.Kind? Segment);
