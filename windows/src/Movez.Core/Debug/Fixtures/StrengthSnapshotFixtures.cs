using System.Globalization;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.UI.Overlay;

namespace Movez.Core.Debug.Fixtures;

using Kind = StrengthSessionTimeline.Kind;

/// <summary>The strength and end-range overlay states the snapshots render.</summary>
/// <remarks>
/// Each is produced the way the live overlay produces it: a break built from moves in the bundled
/// strength library, run through <see cref="StrengthOverlayViewModel"/> on a
/// <see cref="ManualClock"/> to the moment the design draws. The moves are picked here, in fixture
/// code, because a snapshot needs the same moves every time; app code never names one.
/// </remarks>
public static partial class SnapshotFixtures
{
    private static readonly Lazy<StrengthLibrary?> BundledStrengthLibrary = new(() =>
    {
        if (BundledLibrary.Value is not { } movements)
        {
            return null;
        }
        try
        {
            return StrengthLibraryLoader.LoadBundled(movements);
        }
        catch (LibraryException)
        {
            return null;
        }
    });

    /// <summary>
    /// The bundled strength library, or null when it cannot be read, in which case the strength
    /// snapshots render an empty card rather than stopping a snapshot run.
    /// </summary>
    public static StrengthLibrary? StrengthLibrary => BundledStrengthLibrary.Value;

    /// <summary>
    /// A library id from its bucket and number, for the moves the snapshots pin. Fixtures are the one
    /// place allowed to name a move; spelling the id out of its parts keeps the "no quoted strength
    /// id in app code" check meaningful.
    /// </summary>
    public static string FixtureId(StrengthBucket bucket, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{bucket.RawValue()}-{number:00}");

    // Strength break

    /// <summary>Set 1 of a two-sided rep set, seven reps in.</summary>
    public static StrengthOverlayState StrengthSet() => StrengthState(drive: (model, clock) =>
    {
        Run(model, clock, Kind.Set(1));
        Settle(model, clock, 19.4);
    });

    public static StrengthOverlayState StrengthWarmUp() => StrengthState(drive: (model, clock) =>
    {
        Run(model, clock, Kind.WarmUp);
        Settle(model, clock, 8);
    });

    /// <summary>The lead-in before set 1: set 1's body with the meter empty at Rep 1.</summary>
    public static StrengthOverlayState StrengthLeadIn() => StrengthState(drive: (model, clock) =>
    {
        Run(model, clock, Kind.WarmUp);
        Run(model, clock, Kind.LeadIn);
        Settle(model, clock, 1);
    });

    public static StrengthOverlayState StrengthRest() => StrengthState(drive: (model, clock) =>
    {
        Run(model, clock, Kind.Rest(2));
        Settle(model, clock, 13);
    });

    public static StrengthOverlayState StrengthCoolDown() => StrengthState(drive: (model, clock) =>
    {
        Run(model, clock, Kind.CoolDown);
        Settle(model, clock, 6);
    });

    /// <summary>Set 2, a per-side rep set, in its switch-sides cue.</summary>
    public static StrengthOverlayState StrengthSide() => StrengthState(drive: (model, clock) =>
    {
        Run(model, clock, Kind.Set(2));
        for (var tick = 0; tick < 31; tick++)
        {
            Tick(model, clock);
        }
    });

    /// <summary>A timed set: no meter, the disc counting the hold.</summary>
    public static StrengthOverlayState StrengthHold() => StrengthState(firstSet: HoldSetId, drive: (model, clock) =>
    {
        Run(model, clock, Kind.Set(1));
        Settle(model, clock, 8);
    });

    public static StrengthOverlayState StrengthPaused() => StrengthState(drive: (model, clock) =>
    {
        Run(model, clock, Kind.Set(1));
        Settle(model, clock, 19.4);
        model.TogglePause();
        Settle(model, clock, 12);
    });

    public static StrengthOverlayState StrengthReducedMotion() => StrengthState(reduceMotion: true, drive: (model, clock) =>
    {
        Run(model, clock, Kind.Set(1));
        Settle(model, clock, 19.4);
    });

    /// <summary>The longest set name the design shows over the longest dose, holding at the top of rep 4.</summary>
    public static StrengthOverlayState StrengthLongDose() => StrengthState(firstSet: null, longDose: true, drive: (model, clock) =>
    {
        Run(model, clock, Kind.Set(1));
        Settle(model, clock, 17);
    });

    /// <summary>
    /// A break from the relaxed fallback: a bodyweight-only day on which every move is already
    /// served and excluded, built by the real builder, at set 1. It shows that a break the builder
    /// had to relax is drawn like any other rather than as an empty card.
    /// </summary>
    public static StrengthOverlayState StrengthRelaxed()
    {
        if (StrengthLibrary is not { } library)
        {
            return new StrengthOverlayState();
        }
        var everything = library.Movements.Select(movement => movement.Id).ToHashSet();
        var context = new StrengthContext
        {
            UsedStrengthIdsToday = everything,
            Excluded = everything,
            Equipment = new HashSet<StrengthEquipment>(),
            SolidWallNearby = false,
            DifficultyCap = 1,
        };
        var setOrder = StrengthDayPlanner.Replay(StrengthDayLetter.DayA, 1, null).Orders[0];
        var strengthBreak = new StrengthBreakBuilder(library).Build(StrengthDayLetter.DayA, setOrder, context);
        var clock = new ManualClock(PanelInstant);
        var model = new StrengthOverlayViewModel(strengthBreak, clock.Now, clock, snoozesLeft: 2, skipsToday: 1);
        Run(model, clock, Kind.Set(1));
        Settle(model, clock, 10.4);
        return model.State;
    }

    // End-range break

    public static StrengthOverlayState EndRange() => EndRangeState((model, clock) =>
    {
        Run(model, clock, Kind.Block(1));
        Settle(model, clock, 19);
    });

    public static StrengthOverlayState EndRangeLeadIn() => EndRangeState((model, clock) => Settle(model, clock, 2));

    /// <summary>Block 2, a per-side move, on its first side.</summary>
    public static StrengthOverlayState EndRangeSide() => EndRangeState((model, clock) =>
    {
        Run(model, clock, Kind.Block(2));
        Settle(model, clock, 11);
    });

    public static StrengthOverlayState EndRangePaused() => EndRangeState((model, clock) =>
    {
        Run(model, clock, Kind.Block(1));
        Settle(model, clock, 19);
        model.TogglePause();
        Settle(model, clock, 12);
    });

    // The breaks

    // A two-sided rep set, a per-side rep set and a set with a hold, between a warm-up and a
    // per-side cool-down.
    private static readonly string WarmUpId = FixtureId(StrengthBucket.Sqt, 2);
    private static readonly string[] SetIds = [FixtureId(StrengthBucket.Psh, 4), FixtureId(StrengthBucket.Sqt, 6), FixtureId(StrengthBucket.Cor, 5)];
    private static readonly string CoolDownId = FixtureId(StrengthBucket.End, 1);

    /// <summary>A timed set with no rep target.</summary>
    private static readonly string HoldSetId = FixtureId(StrengthBucket.Cor, 3);

    // The longest set name in the design, and the dose it pairs with it.
    private static readonly string LongNameId = FixtureId(StrengthBucket.Sqt, 15);
    private static readonly string LongDoseId = FixtureId(StrengthBucket.Cor, 5);

    /// <summary>A timed move, then a per-side one, then two more.</summary>
    private static readonly string[] EndRangeIds =
        [FixtureId(StrengthBucket.End, 7), FixtureId(StrengthBucket.End, 1), FixtureId(StrengthBucket.End, 2), FixtureId(StrengthBucket.End, 13)];

    private static StrengthOverlayState StrengthState(
        Action<StrengthOverlayViewModel, ManualClock> drive,
        string? firstSet = null,
        bool longDose = false,
        bool reduceMotion = false)
    {
        if (StrengthLibrary is not { } library
            || library.Movement(WarmUpId) is not { } warmUp
            || library.Movement(CoolDownId) is not { } coolDown)
        {
            return new StrengthOverlayState();
        }
        var sets = SetIds.Select(library.Movement).OfType<StrengthMovement>().ToList();
        if (sets.Count != SetIds.Length)
        {
            return new StrengthOverlayState();
        }
        if (firstSet is not null && library.Movement(firstSet) is { } movement)
        {
            sets[0] = movement;
        }
        if (longDose && library.Movement(LongNameId) is { } named && library.Movement(LongDoseId) is { } dosed)
        {
            sets[0] = Renamed(dosed, named);
        }
        var strengthBreak = new StrengthBreak(
            Guid.NewGuid(),
            StrengthDayLetter.DayA,
            new StrengthBlock(warmUp, StrengthTiming.WarmUpSeconds),
            new ValueList<StrengthSet>(sets.Select((set, index) => new StrengthSet(set, index + 1))),
            new StrengthBlock(coolDown, StrengthTiming.CoolDownSeconds),
            new ValueList<StrengthRelaxation>([]));
        var clock = new ManualClock(PanelInstant);
        var model = new StrengthOverlayViewModel(strengthBreak, clock.Now, clock, snoozesLeft: 2, skipsToday: 1, reduceMotion: reduceMotion);
        drive(model, clock);
        return model.State;
    }

    private static StrengthOverlayState EndRangeState(Action<StrengthOverlayViewModel, ManualClock> drive)
    {
        if (StrengthLibrary is not { } library)
        {
            return new StrengthOverlayState();
        }
        var blocks = EndRangeIds.Select(library.Movement).OfType<StrengthMovement>()
            .Select(movement => new StrengthBlock(movement, StrengthTiming.EndRangeBlockSeconds))
            .ToList();
        if (blocks.Count != EndRangeIds.Length)
        {
            return new StrengthOverlayState();
        }
        var clock = new ManualClock(PanelInstant);
        var model = new StrengthOverlayViewModel(
            new EndRangeBreak(Guid.NewGuid(), new ValueList<StrengthBlock>(blocks), new ValueList<StrengthRelaxation>([])),
            clock.Now,
            clock,
            snoozesLeft: 2,
            skipsToday: 1);
        drive(model, clock);
        return model.State;
    }

    /// <summary>
    /// <paramref name="dosed"/> under <paramref name="named"/>'s name and instruction, for the
    /// long-dose snapshot: no single move has both the longest name and the longest dose. Only the
    /// dose and the timing are <paramref name="dosed"/>'s.
    /// </summary>
    public static StrengthMovement Renamed(StrengthMovement dosed, StrengthMovement named) => dosed with
    {
        Name = named.Name,
        Equipment = named.Equipment,
        Vigorous = named.Vigorous,
        Load = named.Load,
        Instructions = named.Instructions,
    };

    // Driving the clock

    private static void Tick(StrengthOverlayViewModel model, ManualClock clock)
    {
        clock.Advance(1);
        model.Tick();
    }

    /// <summary>Ticks a second at a time until the overlay shows <paramref name="kind"/>.</summary>
    /// <remarks>
    /// A break that never reaches it (a library edit that changed a pinned move, say) stops at the
    /// cap loudly rather than handing back whatever segment it got to.
    /// </remarks>
    private static void Run(StrengthOverlayViewModel model, ManualClock clock, Kind kind)
    {
        var ticks = 0;
        do
        {
            Tick(model, clock);
            ticks += 1;
        }
        while (model.State.Segment != kind && ticks < 1_000);
        if (model.State.Segment != kind)
        {
            throw new InvalidOperationException($"a strength fixture never reached {kind}");
        }
    }

    /// <summary>
    /// Moves the clock on within the segment on screen and redraws, without a tick that could move
    /// the break on.
    /// </summary>
    private static void Settle(StrengthOverlayViewModel model, ManualClock clock, double seconds)
    {
        clock.Advance(seconds);
        model.Refresh();
    }
}
