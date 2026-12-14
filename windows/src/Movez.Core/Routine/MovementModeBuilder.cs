using Movez.Core.Modes;

namespace Movez.Core.Routine;

/// <summary>
/// Movement mode's builds, exactly as the coordinator made them before there were modes: the full
/// break through <see cref="RoutineBuilder"/>, the micro-break through <see cref="MicroBreakBuilder"/>.
/// </summary>
public sealed class MovementModeBuilder : IModeBreakBuilding
{
    /// <summary>The routine reads nothing the coordinator's shared preview key leaves out.</summary>
    public IReadOnlyList<string> PreviewKeyParts(IModeBuildingCoordinator coordinator, DateTimeOffset now) => [];

    public PlannedBreak FullBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now)
    {
        var index = coordinator.BreakIndexToday(now);
        return new PlannedBreak.Movement(coordinator.Builder.Build(coordinator.RoutineContext(now, index)));
    }

    public PlannedMicro MicroBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now, IReadOnlySet<string> nextFullBreakIds)
    {
        var settings = coordinator.Settings;
        var context = new MicroContext
        {
            UsedMovementIdsToday = coordinator.MovementIdsUsedToday(now),
            LastMicroMovementIds = coordinator.LastMicroMovementIds(),
            NextFullRoutineIds = nextFullBreakIds,
            Excluded = settings.ExcludedMovementIds,
            Unavailable = settings.UnavailableRequirements,
            DifficultyCap = settings.DifficultyCap,
            UnlockedDiff3 = coordinator.History.UnlockedDiff3(coordinator.Library),
            Recency = coordinator.History.RecencyScores(now),
            Seed = SplitMix64.Seed(coordinator.SchedulerDayKey, 1_000 + coordinator.SchedulerMicroEmphasisIndex),
        };
        return new PlannedMicro.Movement(coordinator.MicroBuilder.Build(context));
    }

    public ModeDayProgress? DayProgress(IModeBuildingCoordinator coordinator, DateTimeOffset now) => null;
}
