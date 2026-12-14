using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Settings;
using Movez.Core.Strength;

namespace Movez.Core.Modes;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// One part of a full break that is done in turn: a movement block, a warm-up, a working set, a
/// cool-down or an end-range block. History records one completion for each part done.
/// </summary>
public readonly record struct BreakPart(string MovementId, int Seconds);

public abstract partial record PlannedBreak
{
    public Guid Id => this switch
    {
        Movement movement => movement.Routine.Id,
        Strength strength => strength.StrengthBreak.Id,
        EndRange endRange => endRange.EndRangeBreak.Id,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };

    /// <summary>
    /// The parts in the order they run. A strength break's repeated pattern is two parts, one per
    /// set, so both sets are recorded when both are done.
    /// </summary>
    public IReadOnlyList<BreakPart> Parts => this switch
    {
        Movement movement => movement.Routine.Blocks.Select(block => new BreakPart(block.Movement.Id, block.Seconds)).ToList(),
        Strength strength => StrengthParts(strength.StrengthBreak),
        EndRange endRange => endRange.EndRangeBreak.Blocks.Select(block => new BreakPart(block.Movement.Id, block.Seconds)).ToList(),
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };

    private static List<BreakPart> StrengthParts(StrengthBreak strengthBreak)
    {
        var parts = new List<BreakPart> { new(strengthBreak.WarmUp.Movement.Id, strengthBreak.WarmUp.Seconds) };
        parts.AddRange(strengthBreak.Sets.Select(set => new BreakPart(set.Movement.Id, set.PlannedSeconds)));
        parts.Add(new BreakPart(strengthBreak.CoolDown.Movement.Id, strengthBreak.CoolDown.Seconds));
        return parts;
    }

    /// <summary>The movement routine, for the surfaces that so far only know how to show one.</summary>
    public Routine? Routine => this is Movement movement ? movement.Routine : null;

    public StrengthBreak? StrengthBreak => this is Strength strength ? strength.StrengthBreak : null;

    public EndRangeBreak? EndRangeBreak => this is EndRange endRange ? endRange.EndRangeBreak : null;
}

/// <summary>A micro-break, whichever mode built it.</summary>
public abstract record PlannedMicro
{
    private PlannedMicro()
    {
    }

    public sealed record Movement(MicroBreak Micro) : PlannedMicro;

    public sealed record Strength(StrengthMicroBreak Micro) : PlannedMicro;

    public Guid Id => this switch
    {
        Movement movement => movement.Micro.Id,
        Strength strength => strength.Micro.Id,
        _ => throw new InvalidOperationException("an unknown kind of micro-break"),
    };

    public IReadOnlyList<string> MovementIds => this switch
    {
        Movement movement => movement.Micro.MovementIds,
        Strength strength => strength.Micro.MovementIds,
        _ => throw new InvalidOperationException("an unknown kind of micro-break"),
    };

    public int TotalSeconds => this switch
    {
        Movement movement => movement.Micro.TotalSeconds,
        Strength strength => strength.Micro.TotalSeconds,
        _ => throw new InvalidOperationException("an unknown kind of micro-break"),
    };

    /// <summary>The movement micro-break, when this is one.</summary>
    public MicroBreak? MovementMicro => this is Movement movement ? movement.Micro : null;

    public StrengthMicroBreak? StrengthMicro => this is Strength strength ? strength.Micro : null;

    /// <summary>
    /// The parts the user got at least halfway through in <paramref name="seconds"/> of running
    /// time, by the <see cref="MicroTimeline"/> the panel ran.
    /// </summary>
    public IReadOnlyList<BreakPart> PartsRun(int seconds) => this switch
    {
        Movement movement => movement.Micro.BlocksRun(seconds).Select(block => new BreakPart(block.Movement.Id, block.Seconds)).ToList(),
        Strength strength => strength.Micro.BlocksRun(seconds).Select(block => new BreakPart(block.Movement.Id, block.Seconds)).ToList(),
        _ => throw new InvalidOperationException("an unknown kind of micro-break"),
    };
}

/// <summary>
/// Where the day stands in a mode that plans its day, for the menu: the day's letter and which of
/// the day's planned breaks comes next.
/// </summary>
/// <param name="BreakNumber">The next break's place among the day's strength breaks, 1-based, or null once they are done.</param>
public readonly record struct ModeDayProgress(StrengthDayLetter DayLetter, int? BreakNumber, int BreaksPerDay);

/// <summary>
/// What a mode's builder reads from the coordinator: Swift hands its builders the
/// <c>AppCoordinator</c> itself, and these are the members they call on it.
/// </summary>
/// <remarks>
/// The coordinator implements this when it is ported; until then a test stands in for it. The
/// members keep Swift's names, so <c>coordinator.scheduler.snapshot.dayKey</c> reads
/// <see cref="SchedulerDayKey"/> and <c>settings.schedulerConfig.calendar</c> reads
/// <see cref="CalendarTimeZone"/>, the only part of the Gregorian calendar that can vary.
/// </remarks>
public interface IModeBuildingCoordinator
{
    SettingsStore Settings { get; }

    HistoryStore History { get; }

    MovementLibrary Library { get; }

    RoutineBuilder Builder { get; }

    MicroBreakBuilder MicroBuilder { get; }

    /// <summary>The scheduler snapshot's day key, which every seed of the day is made from.</summary>
    string SchedulerDayKey { get; }

    /// <summary>The scheduler snapshot's micro-break count, which the micro-break seed adds to 1 000.</summary>
    int SchedulerMicroEmphasisIndex { get; }

    /// <summary>The ids of the last micro-break served, in whichever library built it.</summary>
    IReadOnlySet<string> LastMicroIds { get; }

    /// <summary>The time zone of the scheduler config's calendar.</summary>
    TimeZoneInfo CalendarTimeZone { get; }

    /// <summary>Which of the day's seeds the next full break is built from.</summary>
    int BreakIndexToday(DateTimeOffset now);

    RoutineContext RoutineContext(DateTimeOffset now, int breakIndex);

    IReadOnlySet<string> IdsServedToday(DateTimeOffset now);

    IReadOnlySet<string> MovementIdsUsedToday(DateTimeOffset now);

    IReadOnlySet<string> LastMicroMovementIds();
}

/// <summary>Builds one mode's breaks for the coordinator.</summary>
/// <remarks>
/// The coordinator decides nothing about what a break holds: it asks the active mode's builder,
/// found by mode id in a <see cref="ModeBuilderTable"/>, so a further mode is a further builder in
/// the table and not another branch through the coordinator. A builder is handed the coordinator
/// itself because what it reads (history, settings, the day's served ids) all lives there.
/// </remarks>
public interface IModeBreakBuilding
{
    /// <summary>
    /// What this mode's full break reads beyond what the coordinator keys every preview on, so the
    /// cached preview is rebuilt whenever any of it moves.
    /// </summary>
    IReadOnlyList<string> PreviewKeyParts(IModeBuildingCoordinator coordinator, DateTimeOffset now);

    PlannedBreak FullBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now);

    /// <summary>A micro-break that keeps away from <paramref name="nextFullBreakIds"/> where it can.</summary>
    PlannedMicro MicroBreak(IModeBuildingCoordinator coordinator, DateTimeOffset now, IReadOnlySet<string> nextFullBreakIds);

    /// <summary>The day's progress for the menu, or null for a mode that does not plan its day.</summary>
    ModeDayProgress? DayProgress(IModeBuildingCoordinator coordinator, DateTimeOffset now);
}

/// <summary>Which builder serves each mode, by mode id.</summary>
/// <remarks>
/// The app uses <see cref="Standard"/>; a test adds a builder for a mode of its own to show that a
/// new mode is served by the coordinator's build path through lookup alone. A value, as Swift's
/// struct is: <see cref="Adding"/> returns a new table and leaves this one alone.
/// </remarks>
public sealed class ModeBuilderTable
{
    private readonly Dictionary<string, IModeBreakBuilding> builders;

    public ModeBuilderTable(IReadOnlyDictionary<string, IModeBreakBuilding> builders)
    {
        this.builders = new Dictionary<string, IModeBreakBuilding>(builders, StringComparer.Ordinal);
    }

    /// <summary>Movement always; Strength when its library loaded.</summary>
    public static ModeBuilderTable Standard(StrengthLibrary? strengthLibrary, MovementLibrary movementLibrary)
    {
        var builders = new Dictionary<string, IModeBreakBuilding>(StringComparer.Ordinal)
        {
            [BreakMode.Movement.RawValue()] = new MovementModeBuilder(),
        };
        if (strengthLibrary is not null)
        {
            builders[BreakMode.Strength.RawValue()] = new StrengthModeBuilder(
                strengthLibrary,
                new CrossModeUsage(movementLibrary, strengthLibrary));
        }
        return new ModeBuilderTable(builders);
    }

    public ModeBuilderTable Adding(IModeBreakBuilding builder, string id)
    {
        var table = new ModeBuilderTable(builders);
        table.builders[id] = builder;
        return table;
    }

    /// <summary>
    /// The builder for <paramref name="id"/>, or the fallback mode's when there is none: a mode
    /// whose library did not load still serves breaks rather than none.
    /// </summary>
    public IModeBreakBuilding Builder(string id)
    {
        if (builders.TryGetValue(id, out var builder))
        {
            return builder;
        }
        return builders.GetValueOrDefault(BreakModeExtensions.Fallback.RawValue()) ?? new MovementModeBuilder();
    }
}
