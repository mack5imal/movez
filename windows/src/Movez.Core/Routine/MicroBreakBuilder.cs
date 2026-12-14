using Movez.Core.Library;

namespace Movez.Core.Routine;

/// <summary>
/// Assembles the micro-break: one per-side movement for the whole minute, thirty seconds a side, or
/// two one-sided movements of thirty seconds each.
/// </summary>
/// <remarks>
/// Micro-break rules (library §11): micro-eligible movements only, no floor, no equipment, nothing
/// that needs what the user has said they do not have, and nothing above the difficulty cap. Never a
/// repeat of the last micro-break, never a movement the next full break is about to use, and never
/// anything already served today. Each of those is judged by family (<see cref="FamilyIndex"/>), so a
/// near-duplicate counts as the movement itself, and the two halves of a pair are never one family.
///
/// The movement is drawn straight from the whole pool, weighted only by recency. It used to draw a
/// category first, from lists that rotated with an emphasis, which gave the five eye and three
/// breathing movements the same odds as sixteen stretches: they were served three times as often as
/// anything else.
/// </remarks>
public sealed class MicroBreakBuilder
{
    /// <summary>One movement on each side, or one each for two movements.</summary>
    public const int HalfSeconds = 30;

    public MovementLibrary Library { get; }

    public FamilyIndex Families { get; }

    public MicroBreakBuilder(MovementLibrary library)
    {
        Library = library;
        Families = new FamilyIndex(library);
    }

    public MicroBreak Build(MicroContext context)
    {
        var rng = new SplitMix64(context.Seed);
        var pool = RelaxedPool(context);

        var first = Choose(pool, context, ref rng);
        if (first is null)
        {
            return new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>([]));
        }
        if (first.PerSide)
        {
            return new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>([Block(first, HalfSeconds * 2)]));
        }

        // The second half has to be one-sided: a per-side movement does not fit in thirty seconds.
        var rest = pool.Where(movement => !movement.PerSide && movement.FamilyKey != first.FamilyKey).ToList();
        var second = Choose(rest, context, ref rng);
        if (second is null)
        {
            return new MicroBreak(Guid.NewGuid(), new ValueList<RoutineBlock>([Block(first, HalfSeconds * 2)]));
        }
        return new MicroBreak(
            Guid.NewGuid(),
            new ValueList<RoutineBlock>([Block(first, HalfSeconds), Block(second, HalfSeconds)]));
    }

    /// <summary>
    /// The candidates, with the day's rules let go one at a time until something is left. An empty
    /// micro-break would still be put on screen, with no name in its count-in and two chimes around
    /// nothing, so a repeat or an excluded movement beats it.
    /// </summary>
    /// <remarks>
    /// A long day can use up the sixty-odd micro movements, so today goes first. Then the last
    /// micro-break and the next full break, which only a user who has excluded nearly everything can
    /// exhaust. The exclusions go last, as in <see cref="RoutineBuilder.RelaxedCandidates"/>. What
    /// the user lacks and the difficulty cap are never let go: plenty of difficulty-1 micro movements
    /// need nothing at all.
    /// </remarks>
    public IReadOnlyList<Movement> RelaxedPool(MicroContext context)
    {
        var relaxed = context with { };
        var pool = Candidates(relaxed);
        if (pool.Count > 0)
        {
            return pool;
        }

        relaxed.UsedMovementIdsToday = new HashSet<string>();
        pool = Candidates(relaxed);
        if (pool.Count > 0)
        {
            return pool;
        }

        relaxed.LastMicroMovementIds = new HashSet<string>();
        relaxed.NextFullRoutineIds = new HashSet<string>();
        pool = Candidates(relaxed);
        if (pool.Count > 0)
        {
            return pool;
        }

        relaxed.Excluded = new HashSet<string>();
        return Candidates(relaxed);
    }

    /// <summary>Micro-eligible movements the user may be served right now.</summary>
    public IReadOnlyList<Movement> Candidates(MicroContext context)
    {
        var taken = Families.Keys(
            context.LastMicroMovementIds
                .Union(context.NextFullRoutineIds)
                .Union(context.UsedMovementIdsToday));
        return Library.MicroEligible.Where(movement =>
            !movement.NeedsEquipment
            && !movement.RequiresFloor
            && !movement.NeedsAny(context.Unavailable)
            && !context.Excluded.Contains(movement.Id)
            && !taken.Contains(movement.FamilyKey)
            && movement.Difficulty <= context.DifficultyCap
            && (movement.Difficulty < 3 || context.UnlockedDiff3.Contains(movement.Id))).ToList();
    }

    private Movement? Choose(IReadOnlyList<Movement> options, MicroContext context, ref SplitMix64 rng)
    {
        if (options.Count == 0)
        {
            return null;
        }
        // Swift sorts by id with `<`, which for the library's ASCII ids is ordinal; ids are unique,
        // so the sort's stability never matters.
        var sorted = options.OrderBy(movement => movement.Id, StringComparer.Ordinal).ToList();
        var recency = Families.Scores(context.Recency);
        var weights = sorted
            .Select(movement => Recency.Multiplier(recency.GetValueOrDefault(movement.FamilyKey), Recency.MovementPenalty))
            .ToList();
        var index = rng.WeightedIndex(weights);
        return index is { } found ? sorted[found] : sorted[0];
    }

    private static RoutineBlock Block(Movement movement, int seconds) => new(movement, seconds);
}
