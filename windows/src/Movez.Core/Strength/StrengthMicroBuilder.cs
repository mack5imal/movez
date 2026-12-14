using Movez.Core.Library;
using Rule = Movez.Core.Strength.StrengthRelaxationRule;

namespace Movez.Core.Strength;

/// <summary>
/// Assembles a strength micro-break from END (S7): one per-side move for the minute, thirty seconds
/// a side, or two two-sided moves of thirty seconds each.
/// </summary>
/// <remarks>
/// Never a floor move, since a micro-break is taken in work clothes at the desk. The second move
/// keeps the first one's posture, standing or seated, so the user is not up and down inside a
/// minute. No region is shared with the previous micro-break, the next full break's regions are
/// avoided when another move will do, and nothing served today comes back while the pool allows.
///
/// When the rules leave nothing they are let go of in a fixed order, recorded on the micro-break;
/// a two-sided move left with no partner runs the minute alone rather than leaving the panel empty.
/// </remarks>
public sealed class StrengthMicroBuilder(StrengthLibrary library)
{
    public StrengthLibrary Library { get; } = library;

    public static readonly IReadOnlyList<Rule> Ladder =
        [Rule.ServedToday, Rule.PreviousMicroRegion, Rule.Excluded, Rule.Difficulty, Rule.Anything];

    private const ulong IdSalt = 0x4D49_4352_4F42_524B;

    private static readonly IReadOnlySet<StrengthEquipment> NoEquipment = new HashSet<StrengthEquipment>();

    public StrengthMicroBreak Build(StrengthMicroContext context)
    {
        var state = new StrengthDrawState(context.Seed);
        var previousRegions = new HashSet<Region>(RegionsOf(context.LastMicroMovementIds));
        previousRegions.UnionWith(context.LastMicroRegions);
        var nextRegions = RegionsOf(context.NextFullBreakIds);
        double Weight(StrengthMovement movement) => StrengthDraw.RecencyWeight(movement, context.Recency);

        var first = StrengthDraw.Pick(StrengthRelaxationSlot.Block(1), Ladder, state, Weight, letGo =>
        {
            var pool = Candidates(context, previousRegions, letGo);
            var openers = pool.Where(movement => movement.PerSide || HasPartner(movement, pool)).ToList();
            return StrengthDraw.Preferring(openers, movement => !nextRegions.Overlaps(movement.Regions));
        });
        // The pool the first move was drawn from, under the rules the draw ended up keeping.
        var finalPool = Candidates(context, previousRegions, state.LetGo);

        first ??= StrengthDraw.Weighted(finalPool, ref state.Rng, Weight);
        if (first is null)
        {
            return new StrengthMicroBreak(Id(context), new ValueList<StrengthBlock>([]), new ValueList<StrengthRelaxation>(state.Relaxed));
        }
        var whole = StrengthTiming.MicroHalfSeconds * 2;
        if (first.PerSide)
        {
            return new StrengthMicroBreak(
                Id(context),
                new ValueList<StrengthBlock>([new StrengthBlock(first, whole)]),
                new ValueList<StrengthRelaxation>(state.Relaxed));
        }

        // The partner keeps every rule the first draw let go of wherever a partner can, the most
        // important first, so a day short of unserved moves does not also repeat one needlessly.
        IReadOnlyList<StrengthMovement> partners = finalPool.Where(movement => IsPartner(movement, first)).ToList();
        var letGo = new HashSet<Rule>(state.LetGo);
        for (var index = Ladder.Count - 1; index >= 0; index--)
        {
            var rule = Ladder[index];
            if (!letGo.Contains(rule))
            {
                continue;
            }
            var kept = new HashSet<Rule>(letGo);
            kept.Remove(rule);
            var stricter = new HashSet<string>(
                Candidates(context, previousRegions, kept).Select(movement => movement.Id), StringComparer.Ordinal);
            var narrower = partners.Where(movement => stricter.Contains(movement.Id)).ToList();
            if (narrower.Count > 0)
            {
                partners = narrower;
                letGo = kept;
            }
        }
        partners = StrengthDraw.Preferring(partners, movement => !nextRegions.Overlaps(movement.Regions));
        var second = StrengthDraw.Weighted(partners, ref state.Rng, Weight);
        if (second is null)
        {
            state.Relaxed.Add(new StrengthRelaxation(StrengthRelaxationSlot.Block(2), Rule.MicroShape));
            return new StrengthMicroBreak(
                Id(context),
                new ValueList<StrengthBlock>([new StrengthBlock(first, whole)]),
                new ValueList<StrengthRelaxation>(state.Relaxed));
        }
        return new StrengthMicroBreak(
            Id(context),
            new ValueList<StrengthBlock>([
                new StrengthBlock(first, StrengthTiming.MicroHalfSeconds),
                new StrengthBlock(second, StrengthTiming.MicroHalfSeconds),
            ]),
            new ValueList<StrengthRelaxation>(state.Relaxed));
    }

    /// <summary>
    /// Non-floor END moves passing the rules not yet let go of. The floor rule and END itself are
    /// never let go of.
    /// </summary>
    public IReadOnlyList<StrengthMovement> Candidates(
        StrengthMicroContext context,
        IReadOnlySet<Region> previousRegions,
        IReadOnlySet<Rule> letGo) =>
        Library.MicroEligible.Where(movement =>
        {
            if (movement.Bucket != StrengthBucket.End || movement.OnFloor)
            {
                return false;
            }
            if (!StrengthEligibility.IsPossible(movement, NoEquipment, context.SolidWallNearby))
            {
                return false;
            }
            if (letGo.Contains(Rule.Anything))
            {
                return true;
            }
            if (!letGo.Contains(Rule.ServedToday) && context.UsedStrengthIdsToday.Contains(movement.Id))
            {
                return false;
            }
            if (!letGo.Contains(Rule.PreviousMicroRegion) && previousRegions.Overlaps(movement.Regions))
            {
                return false;
            }
            if (!letGo.Contains(Rule.Excluded) && context.Excluded.Contains(movement.Id))
            {
                return false;
            }
            if (!letGo.Contains(Rule.Difficulty)
                && !StrengthEligibility.IsWithinDifficulty(movement, context.DifficultyCap, context.UnlockedBuckets))
            {
                return false;
            }
            return true;
        }).ToList();

    /// <summary>A second half for <paramref name="first"/>: another two-sided move done in the same posture.</summary>
    public static bool IsPartner(StrengthMovement candidate, StrengthMovement first) =>
        candidate.Id != first.Id && !candidate.PerSide && StrengthPostures.Of(candidate) == StrengthPostures.Of(first);

    private static bool HasPartner(StrengthMovement movement, IReadOnlyList<StrengthMovement> pool) =>
        pool.Any(candidate => IsPartner(candidate, movement));

    private HashSet<Region> RegionsOf(IEnumerable<string> ids) =>
        new HashSet<Region>(ids
            .Select(id => Library.Movement(id))
            .OfType<StrengthMovement>()
            .SelectMany(movement => movement.Regions));

    private static Guid Id(StrengthMicroContext context) => SeededGuid.Seeded(context.Seed, IdSalt);
}
