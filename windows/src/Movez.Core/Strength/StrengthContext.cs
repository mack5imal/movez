using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Settings;

namespace Movez.Core.Strength;

/// <summary>
/// Everything the strength-break and end-range builders need for one break. Pure data: the same
/// context always builds the same break.
/// </summary>
/// <remarks>
/// Settable, as <see cref="RoutineContext"/> is, so a test configures one the way a Swift closure
/// takes it <c>inout</c>; equality is by the members of each set and map, as Swift's synthesized
/// <c>Hashable</c> compares them.
/// </remarks>
public sealed record StrengthContext
{
    /// <summary>
    /// Strength ids already served today in either mode, widened through <see cref="CrossModeUsage"/>
    /// so that a <c>same</c> overlap served in a Movement break counts here too (S8).
    /// </summary>
    public IReadOnlySet<string> UsedStrengthIdsToday { get; set; } = new HashSet<string>();

    public IReadOnlySet<StrengthEquipment> Equipment { get; set; } = new HashSet<StrengthEquipment>();

    public bool SolidWallNearby { get; set; } = true;

    public int DifficultyCap { get; set; } = SettingsStore.StrengthDifficultyDefault;

    /// <summary>Patterns whose difficulty-3 moves are unlocked (<see cref="StrengthUnlock"/>).</summary>
    public IReadOnlySet<StrengthBucket> UnlockedBuckets { get; set; } = new HashSet<StrengthBucket>();

    public StrengthFocus Focus { get; set; } = StrengthFocus.None;

    /// <summary>How recently each strength move was served, as <see cref="Recency"/> scores it.</summary>
    public IReadOnlyDictionary<string, double> Recency { get; set; } = new Dictionary<string, double>();

    public IReadOnlySet<string> Excluded { get; set; } = new HashSet<string>();

    public ulong Seed { get; set; }

    public bool Equals(StrengthContext? other) =>
        other is not null
        && ContextEquality.Sets(UsedStrengthIdsToday, other.UsedStrengthIdsToday)
        && ContextEquality.Sets(Equipment, other.Equipment)
        && SolidWallNearby == other.SolidWallNearby
        && DifficultyCap == other.DifficultyCap
        && ContextEquality.Sets(UnlockedBuckets, other.UnlockedBuckets)
        && Focus == other.Focus
        && ContextEquality.Maps(Recency, other.Recency)
        && ContextEquality.Sets(Excluded, other.Excluded)
        && Seed == other.Seed;

    public override int GetHashCode() => HashCode.Combine(
        ContextEquality.Hash(UsedStrengthIdsToday), ContextEquality.Hash(Excluded), DifficultyCap, Focus, Seed);
}

/// <summary>Inputs for one strength micro-break.</summary>
public sealed record StrengthMicroContext
{
    /// <summary>Strength ids already served today in either mode, widened through <see cref="CrossModeUsage"/>.</summary>
    public IReadOnlySet<string> UsedStrengthIdsToday { get; set; } = new HashSet<string>();

    /// <summary>The previous micro-break's moves, whose regions this one leaves alone.</summary>
    public IReadOnlySet<string> LastMicroMovementIds { get; set; } = new HashSet<string>();

    /// <summary>
    /// The previous micro-break's regions where its ids are another library's: a Movement
    /// micro-break just before a switch to Strength. Left alone with the strength ids' regions.
    /// </summary>
    public IReadOnlySet<Region> LastMicroRegions { get; set; } = new HashSet<Region>();

    /// <summary>The next full break's moves, whose regions are avoided when an alternative exists.</summary>
    public IReadOnlySet<string> NextFullBreakIds { get; set; } = new HashSet<string>();

    public bool SolidWallNearby { get; set; } = true;

    public int DifficultyCap { get; set; } = SettingsStore.StrengthDifficultyDefault;

    public IReadOnlySet<StrengthBucket> UnlockedBuckets { get; set; } = new HashSet<StrengthBucket>();

    public IReadOnlyDictionary<string, double> Recency { get; set; } = new Dictionary<string, double>();

    public IReadOnlySet<string> Excluded { get; set; } = new HashSet<string>();

    public ulong Seed { get; set; }

    public bool Equals(StrengthMicroContext? other) =>
        other is not null
        && ContextEquality.Sets(UsedStrengthIdsToday, other.UsedStrengthIdsToday)
        && ContextEquality.Sets(LastMicroMovementIds, other.LastMicroMovementIds)
        && ContextEquality.Sets(LastMicroRegions, other.LastMicroRegions)
        && ContextEquality.Sets(NextFullBreakIds, other.NextFullBreakIds)
        && SolidWallNearby == other.SolidWallNearby
        && DifficultyCap == other.DifficultyCap
        && ContextEquality.Sets(UnlockedBuckets, other.UnlockedBuckets)
        && ContextEquality.Maps(Recency, other.Recency)
        && ContextEquality.Sets(Excluded, other.Excluded)
        && Seed == other.Seed;

    public override int GetHashCode() => HashCode.Combine(
        ContextEquality.Hash(UsedStrengthIdsToday), ContextEquality.Hash(LastMicroMovementIds), DifficultyCap, Seed);
}

/// <summary>
/// How a strength move is done, for keeping a micro-break's second move in the first one's
/// position. Floor moves never reach a micro-break, so standing and seated are all there is.
/// </summary>
public enum StrengthPosture
{
    Standing,
    Seated,
}

public static class StrengthPostures
{
    /// <summary>Swift's <c>StrengthPosture.init(_:)</c>.</summary>
    public static StrengthPosture Of(StrengthMovement movement) =>
        movement.Settings.Contains(MovementSetting.Chair) ? StrengthPosture.Seated : StrengthPosture.Standing;
}

/// <summary>The filters every strength builder shares.</summary>
public static class StrengthEligibility
{
    /// <summary>
    /// What the user can physically do: bodyweight, or a move one of whose listed pieces of kit they
    /// own (so the kettlebell only where a move lists it), and nothing set against a wall when they
    /// have said there is none. Never relaxed short of the last rung.
    /// </summary>
    public static bool IsPossible(StrengthMovement movement, IReadOnlySet<StrengthEquipment> equipment, bool solidWallNearby)
    {
        if (!movement.IsBodyweight && !equipment.Overlaps(movement.Equipment))
        {
            return false;
        }
        if (!solidWallNearby && movement.Settings.Contains(MovementSetting.Wall))
        {
            return false;
        }
        return true;
    }

    /// <summary>Difficulty within the cap, and difficulty 3 only in a pattern the user has unlocked.</summary>
    public static bool IsWithinDifficulty(StrengthMovement movement, int cap, IReadOnlySet<StrengthBucket> unlocked)
    {
        if (movement.Difficulty > cap)
        {
            return false;
        }
        if (movement.Difficulty >= 3 && !unlocked.Contains(movement.Bucket))
        {
            return false;
        }
        return true;
    }
}

/// <summary>The seeded generator and the record of relaxed rules, carried through every draw of one break.</summary>
/// <remarks>
/// A class where Swift has a struct: Swift only ever passes it <c>inout</c>, never copies it, so a
/// shared reference behaves the same and the generator inside it can be passed by <c>ref</c>.
/// </remarks>
public sealed class StrengthDrawState
{
    // Internal because it is a field, which `ref` needs, and only the builders draw from it.
    internal SplitMix64 Rng;

    public List<StrengthRelaxation> Relaxed { get; } = [];

    /// <summary>
    /// The rules the last draw left let go of, for a draw that takes a second move from the same
    /// pool (a micro-break's partner).
    /// </summary>
    public HashSet<StrengthRelaxationRule> LetGo { get; set; } = [];

    public StrengthDrawState(ulong seed)
    {
        Rng = new SplitMix64(seed);
    }
}

/// <summary>
/// A weighted draw whose rules are let go of one rung at a time, in a fixed order, until the pool
/// has something in it, so a break is never short of a move.
/// </summary>
public static class StrengthDraw
{
    /// <summary>
    /// Draws one move for <paramref name="slot"/>. <paramref name="candidates"/> returns the pool
    /// with the given rules relaxed; <paramref name="ladder"/> is the order they are relaxed in.
    /// Each rung still let go of when the draw is made is recorded in the state.
    /// </summary>
    /// <remarks>
    /// Letting a rule go only makes room; it is no licence to break it. So once the pool has
    /// something in it, each rule let go of before the last is taken back, the most important
    /// first, wherever the pool still has a move that keeps it. Without this a long day that runs
    /// out of unserved moves would also stop keeping the warm-up's shape or the break's one floor
    /// move, rules that moves already served today could still have kept
    /// (<c>docs/strength-simulation.md</c>).
    /// </remarks>
    public static StrengthMovement? Pick(
        StrengthRelaxationSlot slot,
        IReadOnlyList<StrengthRelaxationRule> ladder,
        StrengthDrawState state,
        Func<StrengthMovement, double> weight,
        Func<IReadOnlySet<StrengthRelaxationRule>, IReadOnlyList<StrengthMovement>> candidates)
    {
        var letGo = new HashSet<StrengthRelaxationRule>();
        var order = new List<StrengthRelaxationRule>();
        var pool = candidates(letGo);
        foreach (var rule in ladder)
        {
            if (pool.Count > 0)
            {
                continue;
            }
            letGo.Add(rule);
            order.Add(rule);
            pool = candidates(letGo);
        }
        for (var index = order.Count - 2; index >= 0; index--)
        {
            var kept = new HashSet<StrengthRelaxationRule>(letGo);
            kept.Remove(order[index]);
            var narrower = candidates(kept);
            if (narrower.Count > 0)
            {
                letGo = kept;
                pool = narrower;
            }
        }
        foreach (var rule in order)
        {
            if (letGo.Contains(rule))
            {
                state.Relaxed.Add(new StrengthRelaxation(slot, rule));
            }
        }
        state.LetGo = letGo;
        return Weighted(pool, ref state.Rng, weight);
    }

    /// <summary>
    /// One move in proportion to <paramref name="weight"/>, from a pool sorted by id so that the
    /// draw depends on the seed alone and not on how the pool was assembled.
    /// </summary>
    public static StrengthMovement? Weighted(
        IReadOnlyList<StrengthMovement> pool,
        ref SplitMix64 rng,
        Func<StrengthMovement, double> weight)
    {
        if (pool.Count == 0)
        {
            return null;
        }
        // Swift sorts with `<` on the ids, which for the library's ASCII ids is ordinal; ids are
        // unique, so the sort's stability never matters.
        var sorted = pool.OrderBy(movement => movement.Id, StringComparer.Ordinal).ToList();
        var index = rng.WeightedIndex(sorted.Select(weight).ToList());
        return index is { } found ? sorted[found] : sorted[0];
    }

    /// <summary>
    /// <paramref name="preferred"/> when it leaves anything, else <paramref name="options"/>: how a
    /// rule that only applies "where possible" is applied.
    /// </summary>
    public static IReadOnlyList<StrengthMovement> Preferring(
        IReadOnlyList<StrengthMovement> options, Func<StrengthMovement, bool> preferred)
    {
        var fresh = options.Where(preferred).ToList();
        return fresh.Count == 0 ? options : fresh;
    }

    /// <summary>The recency multiplier, one serving yesterday leaving a third of the weight.</summary>
    public static double RecencyWeight(StrengthMovement movement, IReadOnlyDictionary<string, double> recency) =>
        Routine.Recency.Multiplier(recency.GetValueOrDefault(movement.Id), Routine.Recency.StrengthModePenalty);
}
