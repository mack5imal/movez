using System.Globalization;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Settings;

namespace Movez.Core.Strength;

/// <summary>
/// Strength mode's builds: the day plan from <see cref="StrengthDayPlanner"/>, then a strength or
/// end-range break, and END micro-breaks (S6, S7, S22).
/// </summary>
/// <remarks>
/// Everything it reads is in history or settings, never in what this run of the app happens to
/// remember, apart from the breaks already put on screen today. That is what lets a relaunch
/// rebuild the break the menu was already advertising: the seed's index is the day's recorded
/// breaks, which survive a relaunch, rather than the breaks this process has served.
/// </remarks>
public sealed class StrengthModeBuilder(StrengthLibrary library, CrossModeUsage usage) : IModeBreakBuilding
{
    public StrengthLibrary Library { get; } = library;

    public CrossModeUsage Usage { get; } = usage;

    public static NextFullBreak Plan(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var settings = coordinator.Settings;
        return new StrengthDayPlanner(coordinator.CalendarTimeZone).Next(
            coordinator.History.BreakRecords,
            settings.StrengthBreaksPerDay,
            settings.StrengthFocus,
            StrengthDayPlanner.ArmBreakPossible(settings.StrengthEquipment),
            now);
    }

    public IReadOnlyList<string> PreviewKeyParts(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var settings = coordinator.Settings;
        return
        [
            Describe(Plan(coordinator, now)),
            SeedIndex(coordinator, now).ToString(CultureInfo.InvariantCulture),
            string.Join("+", settings.StrengthEquipment.Select(item => item.RawValue()).Order(StringComparer.Ordinal)),
            settings.StrengthSolidWallNearby ? "true" : "false",
            settings.StrengthBreaksPerDay.ToString(CultureInfo.InvariantCulture),
            settings.StrengthDifficultyCap.ToString(CultureInfo.InvariantCulture),
            settings.StrengthFocus.RawValue(),
            string.Join("+", settings.StrengthExcludedIds.Order(StringComparer.Ordinal)),
        ];
    }

    /// <summary>
    /// The plan as a key part. Swift uses the plan's <c>String(describing:)</c>; the key is only
    /// ever compared with keys this same app made, so what matters is that every part of the plan
    /// is in it, set order included.
    /// </summary>
    private static string Describe(NextFullBreak plan) => plan switch
    {
        NextFullBreak.Strength strength => string.Create(CultureInfo.InvariantCulture,
            $"strength({strength.Letter.RawValue()}, {strength.Index}, {strength.Of}, [{string.Join(", ", strength.SetOrder.Select(slot => slot.Code))}])"),
        _ => "endRange",
    };

    public PlannedBreak FullBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var seed = SplitMix64.Seed(coordinator.SchedulerDayKey, SeedIndex(coordinator, now));
        var context = Context(coordinator, now, seed);
        if (Plan(coordinator, now) is NextFullBreak.Strength strength)
        {
            return new PlannedBreak.Strength(new StrengthBreakBuilder(Library).Build(strength.Letter, strength.SetOrder, context));
        }
        var worked = WorkedRegionsToday(coordinator, now);
        return new PlannedBreak.EndRange(new EndRangeBreakBuilder(Library).Build(context, worked));
    }

    public PlannedMicro MicroBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now, IReadOnlySet<string> nextFullBreakIds) =>
        new PlannedMicro.Strength(new StrengthMicroBuilder(Library).Build(MicroContext(coordinator, now, nextFullBreakIds)));

    public StrengthMicroContext MicroContext(IModeBuildingCoordinator coordinator, DateTimeOffset now, IReadOnlySet<string> nextFullBreakIds)
    {
        var settings = coordinator.Settings;
        // The last micro-break may have been a Movement one, before a switch, whose ids the
        // strength library does not know; its regions still count (S7).
        var movementMicro = coordinator.LastMicroIds
            .Select(id => coordinator.Library.Movement(id))
            .OfType<Movement>();
        return new StrengthMicroContext
        {
            UsedStrengthIdsToday = UsedStrengthIds(coordinator, now),
            LastMicroMovementIds = coordinator.LastMicroIds,
            LastMicroRegions = new HashSet<Region>(movementMicro.SelectMany(movement => movement.Regions)),
            NextFullBreakIds = nextFullBreakIds,
            SolidWallNearby = settings.StrengthSolidWallNearby,
            DifficultyCap = settings.StrengthDifficultyCap,
            UnlockedBuckets = UnlockedBuckets(coordinator),
            Recency = coordinator.History.RecencyScores(now),
            Excluded = settings.StrengthExcludedIds,
            Seed = SplitMix64.Seed(coordinator.SchedulerDayKey, 1_000 + coordinator.SchedulerMicroEmphasisIndex),
        };
    }

    public ModeDayProgress? DayProgress(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var perDay = coordinator.Settings.StrengthBreaksPerDay;
        if (Plan(coordinator, now) is NextFullBreak.Strength strength)
        {
            return new ModeDayProgress(strength.Letter, strength.Index, strength.Of);
        }
        var letter = new StrengthDayPlanner(coordinator.CalendarTimeZone).Letter(coordinator.History.BreakRecords, now);
        return new ModeDayProgress(letter, null, perDay);
    }

    // Inputs

    public StrengthContext Context(IModeBuildingCoordinator coordinator, DateTimeOffset now, ulong seed)
    {
        var settings = coordinator.Settings;
        return new StrengthContext
        {
            UsedStrengthIdsToday = UsedStrengthIds(coordinator, now),
            Equipment = settings.StrengthEquipment,
            SolidWallNearby = settings.StrengthSolidWallNearby,
            DifficultyCap = settings.StrengthDifficultyCap,
            UnlockedBuckets = UnlockedBuckets(coordinator),
            Focus = settings.StrengthFocus,
            Recency = coordinator.History.RecencyScores(now),
            Excluded = settings.StrengthExcludedIds,
            Seed = seed,
        };
    }

    /// <summary>
    /// Today's served ids from both libraries, widened so that a <c>same</c> overlap served in a
    /// Movement break, or any member of its family, rules its strength counterpart out (S8).
    /// </summary>
    public IReadOnlySet<string> UsedStrengthIds(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var served = coordinator.IdsServedToday(now);
        var strength = served.Where(id => Library.Movement(id) is not null).ToHashSet(StringComparer.Ordinal);
        return Usage.UsedToday(served.Where(id => !strength.Contains(id)), strength).StrengthIds;
    }

    /// <summary>
    /// The breaks recorded today, absences aside, which Movement mode's index reads as well. It is
    /// read from history so that it is the same after a relaunch.
    /// </summary>
    public static int SeedIndex(IModeBuildingCoordinator coordinator, DateTimeOffset now) => coordinator.BreakIndexToday(now);

    private IReadOnlySet<StrengthBucket> UnlockedBuckets(IModeBuildingCoordinator coordinator) =>
        StrengthUnlock.UnlockedBuckets(Library, coordinator.History.Completions);

    /// <summary>
    /// The regions today's completed strength work loaded, which an end-range break leaves alone
    /// where it can. Read from history's completions rather than from the breaks served, so a
    /// skipped strength break, which loaded nothing, adds nothing; the warm-ups are counted with
    /// the sets, which is harmless because each warm-up is drawn from a pattern the day trains.
    /// </summary>
    private HashSet<Region> WorkedRegionsToday(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var regions = new HashSet<Region>();
        foreach (var id in coordinator.History.UsedMovementIds(now))
        {
            if (Library.Movement(id) is not { } movement || movement.Bucket == StrengthBucket.End)
            {
                continue;
            }
            regions.UnionWith(movement.Regions);
        }
        return regions;
    }
}
