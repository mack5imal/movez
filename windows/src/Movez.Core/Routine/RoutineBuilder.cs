using Movez.Core.Library;

namespace Movez.Core.Routine;

/// <summary>Assembles one full break from the library.</summary>
/// <remarks>
/// Every break has the same five blocks: a circulation warm-up, then balance, flexibility and
/// strength in a random order, then a closer drawn from the hand, eye and breathing movements as one
/// pool. Each block runs for a minute. Within a block the draw is weighted only by how recently a
/// movement was served and by the user's region focus.
///
/// Near-duplicates are one movement as far as all of this is concerned: a family
/// (<see cref="FamilyIndex"/>) never has two members in a break or a day, and its members share
/// their recency.
///
/// Pure and deterministic: the same <see cref="RoutineContext"/> always yields the same routine,
/// which is what lets the coordinator regenerate today's break after a relaunch. It is a faithful
/// port of the Swift builder: the library is walked in file order, the filters run in the Swift
/// order, and the weights are summed in the same order, so a seed lands on the same movement in
/// both apps (the golden picks fixture checks it).
/// </remarks>
public sealed class RoutineBuilder
{
    public MovementLibrary Library { get; }

    public FamilyIndex Families { get; }

    public RoutineBuilder(MovementLibrary library)
    {
        Library = library;
        Families = new FamilyIndex(library);
    }

    /// <summary>The three working blocks between the warm-up and the closer, in an order drawn per break.</summary>
    public static readonly IReadOnlyList<Bucket> WorkingBuckets = [Bucket.Bal, Bucket.Flx, Bucket.Str];

    public Routine Build(RoutineContext context)
    {
        var pool = Candidates(context);
        if (pool.Count == 0)
        {
            pool = RelaxedCandidates(context);
        }

        var rng = new SplitMix64(context.Seed);
        var recency = Families.Scores(context.Recency);
        var positions = new List<IReadOnlySet<Bucket>> { new HashSet<Bucket> { Bucket.Cir } };
        positions.AddRange(rng.Shuffled(WorkingBuckets).Select(bucket => (IReadOnlySet<Bucket>)new HashSet<Bucket> { bucket }));
        positions.Add(Routine.Closers);

        var chosen = new List<Movement>();
        IReadOnlyList<Movement>? repeatsToday = null;
        foreach (var allowed in positions)
        {
            var taken = new HashSet<string>(chosen.Select(movement => movement.FamilyKey));
            var options = pool.Where(movement => allowed.Contains(movement.Bucket) && !taken.Contains(movement.FamilyKey)).ToList();
            if (options.Count == 0)
            {
                // A long day can use up a bucket's families, most easily strength with no floor or
                // wall, since its standing movements share families with circulation and balance.
                // Something already served today beats a break one movement short.
                repeatsToday ??= Candidates(ForgettingToday(context));
                options = repeatsToday.Where(movement => allowed.Contains(movement.Bucket) && !taken.Contains(movement.FamilyKey)).ToList();
            }
            if (allowed.Count == 1 && allowed.Contains(Bucket.Str))
            {
                options = AvoidingLastStrength(options, context);
            }
            // A bucket the user has excluded entirely leaves its position out rather than borrowing
            // from another one.
            var pick = Pick(options, context, recency, ref rng);
            if (pick is null)
            {
                continue;
            }
            chosen.Add(pick);
        }

        return new Routine(
            Guid.NewGuid(),
            new ValueList<RoutineBlock>(chosen.Select(movement => new RoutineBlock(movement, Routine.BlockSeconds))));
    }

    // MARK: - Candidate pool

    /// <summary>
    /// Every movement the user may be served right now: excludes applied, anything from a family
    /// already used today removed, difficulty capped, and equipment movements the user does not own
    /// left out.
    /// </summary>
    /// <remarks>
    /// An unowned equipment movement is resolved to its bodyweight peer, but that changes nothing
    /// about what can be drawn: every peer is a bodyweight movement of the library, so it reaches the
    /// pool on its own iteration with the same verdict, and <c>seen</c> drops the duplicate. The only
    /// effect is that the peer can take the earlier position of the movement it stands in for. The
    /// draw's odds do not depend on position, but which movement a given seed lands on does, so the
    /// call is kept only so that seeded picks stay as recorded in the golden fixture.
    /// </remarks>
    public IReadOnlyList<Movement> Candidates(RoutineContext context)
    {
        var usedFamilies = Families.Keys(context.UsedMovementIdsToday);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<Movement>();
        foreach (var movement in Library.Movements)
        {
            var resolved = Substitutions.Resolve(movement, context.Equipment, Library);
            if (!Usable(resolved, context, usedFamilies))
            {
                continue;
            }
            if (!seen.Add(resolved.Id))
            {
                continue;
            }
            result.Add(resolved);
        }
        return result;
    }

    /// <summary>
    /// The last resort, when the filters between them leave nothing at all: a day that has already
    /// served every movement, or a user who has excluded the entire library. A repeat is always
    /// better than a break with nothing in it.
    /// </summary>
    /// <remarks>
    /// Once today and the exclusions are gone, only owned equipment, what the user lacks and the
    /// difficulty cap are left, and 75 movements pass even the strictest of those (cap 1, no
    /// equipment, no floor, wall or stairs), so there is no further rung to reach for.
    /// </remarks>
    public IReadOnlyList<Movement> RelaxedCandidates(RoutineContext context)
    {
        var relaxed = ForgettingToday(context);
        var pool = Candidates(relaxed);
        if (pool.Count > 0)
        {
            return pool;
        }

        relaxed.Excluded = new HashSet<string>();
        return Candidates(relaxed);
    }

    private static bool Usable(Movement movement, RoutineContext context, IReadOnlySet<string> usedFamilies)
    {
        if (movement.NeedsEquipment && !movement.EquipmentOptional.Any(context.Equipment.Contains))
        {
            return false;
        }
        if (movement.NeedsAny(context.Unavailable))
        {
            return false;
        }
        if (context.Excluded.Contains(movement.Id))
        {
            return false;
        }
        if (usedFamilies.Contains(movement.FamilyKey))
        {
            return false;
        }
        if (movement.Difficulty > context.DifficultyCap)
        {
            return false;
        }
        if (movement.Difficulty >= 3 && !context.UnlockedDiff3.Contains(movement.Id))
        {
            return false;
        }
        return true;
    }

    // MARK: - Selection

    /// <summary>
    /// Do not load the same region with strength two breaks running. Balance and stretching are
    /// gentle enough to repeat a region; strength is the one that tires it.
    /// </summary>
    private static List<Movement> AvoidingLastStrength(List<Movement> options, RoutineContext context)
    {
        if (context.UsedStrRegionsLastBreak.Count == 0)
        {
            return options;
        }
        var fresh = options.Where(movement => !movement.Regions.Any(context.UsedStrRegionsLastBreak.Contains)).ToList();
        return fresh.Count == 0 ? options : fresh;
    }

    /// <summary>Draws one movement, weighted by the user's region focus and how recently it was served.</summary>
    private static Movement? Pick(
        List<Movement> options,
        RoutineContext context,
        IReadOnlyDictionary<string, double> recency,
        ref SplitMix64 rng)
    {
        if (options.Count == 0)
        {
            return null;
        }
        var weights = options.Select(movement => Weight(movement, context, recency)).ToList();
        var index = rng.WeightedIndex(weights);
        return index is { } found ? options[found] : options[0];
    }

    /// <summary><c>recency</c> is summed per family, so a sibling served yesterday counts as this one served.</summary>
    private static double Weight(Movement movement, RoutineContext context, IReadOnlyDictionary<string, double> recency)
    {
        var weight = 1.0;
        var boosted = context.Focus.BoostedRegions();
        if (movement.Regions.Any(boosted.Contains))
        {
            weight *= 3;
        }
        return weight * Recency.Multiplier(recency.GetValueOrDefault(movement.FamilyKey), Recency.MovementPenalty);
    }

    /// <summary>The same context with nothing served yet today.</summary>
    private static RoutineContext ForgettingToday(RoutineContext context) =>
        context with { UsedMovementIdsToday = new HashSet<string>() };
}
