using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Settings;

namespace Movez.Core.Tests.Modes;

/// <summary>
/// A stand-in for the coordinator, holding the members a mode builder reads, until the coordinator
/// is ported and <c>CoordinatorHarness</c> with it.
/// </summary>
/// <remarks>
/// Its members do what <c>AppCoordinator+Effects.swift</c> does for a coordinator that has served
/// nothing yet this run: the break index is today's recorded breaks less absences, the routine
/// context is assembled from settings and history as <c>routineContext(at:breakIndex:)</c> does,
/// and what was served today is history's completions plus <see cref="ServedToday"/>. A test may
/// hand it a <see cref="ContextOverride"/> to build a given golden context through the table.
/// </remarks>
internal sealed class FakeModeCoordinator(MovementLibrary library) : IModeBuildingCoordinator
{
    public SettingsStore Settings { get; } = new();

    public HistoryStore History { get; } = new();

    public MovementLibrary Library { get; } = library;

    public RoutineBuilder Builder { get; } = new(library);

    public MicroBreakBuilder MicroBuilder { get; } = new(library);

    public string SchedulerDayKey { get; set; } = "2026-09-07";

    public int SchedulerMicroEmphasisIndex { get; set; }

    public IReadOnlySet<string> LastMicroIds { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    public TimeZoneInfo CalendarTimeZone => TimeZoneInfo.Local;

    /// <summary>Ids put on screen today that history has no completion for yet.</summary>
    public IReadOnlySet<string> ServedToday { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>When set, <see cref="RoutineContext"/> returns it instead of assembling one.</summary>
    public RoutineContext? ContextOverride { get; set; }

    public int BreakIndexToday(DateTimeOffset now) =>
        History.Breaks(now).Count(record => !record.Outcome.IsAbsence());

    public RoutineContext RoutineContext(DateTimeOffset now, int breakIndex) =>
        ContextOverride ?? new RoutineContext
        {
            UsedMovementIdsToday = MovementIdsUsedToday(now),
            Equipment = Settings.Equipment,
            Unavailable = Settings.UnavailableRequirements,
            Excluded = Settings.ExcludedMovementIds,
            Focus = Settings.Focus,
            DifficultyCap = Settings.DifficultyCap,
            UnlockedDiff3 = History.UnlockedDiff3(Library),
            Recency = History.RecencyScores(now),
            Seed = SplitMix64.Seed(SchedulerDayKey, breakIndex),
        };

    public IReadOnlySet<string> IdsServedToday(DateTimeOffset now)
    {
        var served = new HashSet<string>(History.UsedMovementIds(now), StringComparer.Ordinal);
        served.UnionWith(ServedToday);
        return served;
    }

    /// <summary>No strength move is served in these tests, so nothing widens the served ids.</summary>
    public IReadOnlySet<string> MovementIdsUsedToday(DateTimeOffset now) => IdsServedToday(now);

    public IReadOnlySet<string> LastMicroMovementIds() => LastMicroIds;
}
