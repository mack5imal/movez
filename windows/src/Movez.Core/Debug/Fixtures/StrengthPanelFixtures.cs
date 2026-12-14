using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Strength;
using Movez.Core.UI.Panels;

namespace Movez.Core.Debug.Fixtures;

/// <summary>The strength heads-up and micro-break panel states the snapshots render.</summary>
/// <remarks>
/// They reuse the Movement panels' instant and timings, so a strength PNG sits next to its Movement
/// counterpart at the same moment. The END moves are picked here, in fixture code, because a
/// snapshot needs the same moves every time; app code never names one.
/// </remarks>
public static partial class SnapshotFixtures
{
    /// <summary>The heads-up before a strength break, or an end-range break, or the deferred variant.</summary>
    public static PanelViewModel StrengthHeadsUp(HeadsUpAnnouncement? announced = null, bool deferred = false)
    {
        var model = HeadsUp(deferred);
        model.ModeDefinition = ModeDefinition.Strength;
        model.Announced = announced ?? HeadsUpAnnouncement.Strength(loaded: true);
        return model;
    }

    /// <summary>The count-in before a seated pair, with 0:21 left.</summary>
    public static PanelViewModel StrengthMicroCountIn()
    {
        var model = MicroCountIn();
        model.ModeDefinition = ModeDefinition.Strength;
        model.Micro = StrengthMicroPair();
        return model;
    }

    /// <summary>A running strength micro-break, at the same moments as the Movement micro snapshots.</summary>
    public static PanelViewModel StrengthMicroRunning(double? elapsed = null, bool perSide = false, MicroPanelBreak? micro = null)
    {
        var chosen = micro ?? (perSide ? StrengthMicroSide() : StrengthMicroPair());
        var model = MicroRunning(elapsed, chosen);
        // An unreadable library leaves the panel empty rather than showing Movement's fallback.
        model.Micro = chosen;
        model.ModeDefinition = ModeDefinition.Strength;
        return model;
    }

    /// <summary>
    /// The longest text a strength micro-break can show: the longest standing END name over the
    /// longest END instruction, on a per-side move, on its second side.
    /// </summary>
    public static PanelViewModel StrengthMicroLongText() => StrengthMicroRunning(MicroSideElapsed, micro: StrengthMicroLong());

    // The micro-breaks

    /// <summary>Two two-sided seated moves of thirty seconds each: a timed dose and a rep-and-hold dose.</summary>
    private static readonly string[] PairIds = [FixtureId(StrengthBucket.End, 31), FixtureId(StrengthBucket.End, 37)];

    /// <summary>One per-side standing move for the whole minute.</summary>
    private static readonly string SideId = FixtureId(StrengthBucket.End, 35);

    // The longest standing END name, and the longest END instruction it is drawn over.
    private static readonly string MicroLongNameId = FixtureId(StrengthBucket.End, 6);
    private static readonly string MicroLongTextId = FixtureId(StrengthBucket.End, 32);

    private static MicroPanelBreak? StrengthMicroLong()
    {
        if (StrengthLibrary is not { } library
            || library.Movement(MicroLongNameId) is not { } named
            || library.Movement(MicroLongTextId) is not { } texted)
        {
            return null;
        }
        // Everything but the name is the long-instruction move's. `Renamed` takes the instruction
        // from the named move too, which drew the name's own shorter instruction.
        var movement = texted with { Name = named.Name };
        var block = new StrengthBlock(movement, StrengthTiming.MicroHalfSeconds * 2);
        return new MicroPanelBreak(new StrengthMicroBreak(Guid.NewGuid(), new ValueList<StrengthBlock>([block]), new ValueList<StrengthRelaxation>([])));
    }

    private static MicroPanelBreak? StrengthMicroPair() => StrengthMicro(PairIds, StrengthTiming.MicroHalfSeconds);

    private static MicroPanelBreak? StrengthMicroSide() => StrengthMicro([SideId], StrengthTiming.MicroHalfSeconds * 2);

    private static MicroPanelBreak? StrengthMicro(IReadOnlyList<string> ids, int seconds)
    {
        if (StrengthLibrary is not { } library)
        {
            return null;
        }
        var blocks = ids.Select(library.Movement).OfType<StrengthMovement>().Select(movement => new StrengthBlock(movement, seconds));
        return new MicroPanelBreak(new StrengthMicroBreak(Guid.NewGuid(), new ValueList<StrengthBlock>(blocks), new ValueList<StrengthRelaxation>([])));
    }
}
