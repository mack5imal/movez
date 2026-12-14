using Movez.Core.Library;
using Movez.Core.Settings;
using Rule = Movez.Core.Strength.StrengthRelaxationRule;

namespace Movez.Core.Strength;

/// <summary>Assembles one strength break from the strength library (S6).</summary>
/// <remarks>
/// <see cref="StrengthDayPlanner"/> decides the day's letter and the order of the three working
/// sets; this decides which move fills each. The warm-up is drawn first, from the first set's
/// pattern (an arm break's from the day's push or pull), then each slot's move, then the cool-down
/// from END against the regions the sets worked. A slot that appears twice (X · Y · X, or an arm
/// break's arm · arm) is drawn once and served both times, so the second set repeats the first
/// one's move rather than spending another from a pool that has to last the day; an arm break's
/// alternate slot is a different slot, so it draws a different move from the same arm bucket.
///
/// With any kit selected, every working set must be a vigorous move, so the kit does the work and
/// the light bodyweight moves are left to the warm-ups. Bodyweight-only users have no such rule.
///
/// Within a pattern the draw is weighted by recency and by the user's focus, ×3 for a move in a
/// focus region. When the rules leave a slot with nothing, they are let go of one rung at a time,
/// in a fixed order per slot, and the rung is recorded on the break.
///
/// Pure and deterministic: the same context and plan always build the same break, id included.
/// </remarks>
public sealed class StrengthBreakBuilder(StrengthLibrary library)
{
    public StrengthLibrary Library { get; } = library;

    /// <summary>
    /// The order each slot lets its rules go. The per-break limits are planner judgement, so they go
    /// before anything already served today is allowed back. The vigorous rule goes after that,
    /// because repeating a vigorous move does the user more good than serving a light one.
    /// </summary>
    public static readonly IReadOnlyList<Rule> WorkingLadder =
        [Rule.BreakLimits, Rule.ServedToday, Rule.Vigorous, Rule.Excluded, Rule.Difficulty, Rule.Anything];

    /// <summary>
    /// An arm break's third set may repeat the arm move before the vigorous rule, the exclusions or
    /// the cap go. With kit, a third set of the loaded move beats a light bodyweight one, for the
    /// same reason the working ladder keeps the vigorous rule past "served today"; and the Beginner
    /// bodyweight triceps bucket has one difficulty-1 move, a third set of which beats a move above
    /// the user's cap (DECISIONS 82).
    /// </summary>
    public static readonly IReadOnlyList<Rule> ArmAlternateLadder =
        [Rule.BreakLimits, Rule.ServedToday, Rule.ArmAlternate, Rule.Vigorous, Rule.Excluded, Rule.Difficulty, Rule.Anything];

    public static readonly IReadOnlyList<Rule> WarmUpLadder =
        [Rule.WarmUpShape, Rule.ServedToday, Rule.Excluded, Rule.Difficulty, Rule.Anything];

    public static readonly IReadOnlyList<Rule> CoolDownLadder =
        [Rule.CoolDownRegion, Rule.ServedToday, Rule.Excluded, Rule.Difficulty, Rule.Anything];

    /// <summary>Keeps a strength break's id apart from an end-range or micro-break built from the same seed.</summary>
    private const ulong IdSalt = 0x5354_5245_4E47_5448;

    /// <summary>
    /// One slot to fill: where it sits, which pattern it draws from, how its rules relax and which
    /// moves this break already holds. <c>Repeatable</c> is the moves in <c>Taken</c> that come back
    /// once <see cref="Rule.ArmAlternate"/> is let go: the arm move itself.
    /// </summary>
    private sealed record SlotRequest(
        StrengthRelaxationSlot Slot,
        StrengthBucket Bucket,
        IReadOnlyList<Rule> Ladder,
        IReadOnlySet<string> Taken,
        IReadOnlySet<string> Repeatable);

    /// <summary>
    /// The regions an arm break's cool-down may stretch. No END move stretches the arm itself, so
    /// the cool-down takes the joints around it that the arm sets load.
    /// </summary>
    public static readonly IReadOnlySet<Region> ArmCoolDownRegions =
        new HashSet<Region> { Region.Shoulder, Region.Chest, Region.Arm, Region.WristForearm };

    /// <summary>The bucket a slot draws from; the day's first break carries a core set in its third slot.</summary>
    public static StrengthBucket BucketFor(StrengthSetSlot slot) =>
        slot.Kind == StrengthSetSlot.SlotKind.Core ? StrengthBucket.Cor : slot.Bucket!.Value;

    /// <summary>
    /// The bucket a break's warm-up draws from: the first set's pattern, or for an arm break the
    /// day's push or pull, since the arm buckets keep their moves for the sets.
    /// </summary>
    public static StrengthBucket WarmUpBucket(StrengthDayLetter letter, IReadOnlyList<StrengthSetSlot> setOrder)
    {
        if (setOrder.Count == 0)
        {
            return letter.Patterns().First;
        }
        var first = setOrder[0];
        return first.IsArm ? letter.ArmWarmUpPattern() : BucketFor(first);
    }

    public StrengthBreak Build(StrengthDayLetter letter, IReadOnlyList<StrengthSetSlot> setOrder, StrengthContext context)
    {
        var state = new StrengthDrawState(context.Seed);
        var isArmBreak = setOrder.Any(slot => slot.IsArm);
        var warmUp = DrawWarmUp(WarmUpBucket(letter, setOrder), context, state);

        // Keyed by slot, in draw order, so the moves already in the break are a stable list.
        var drawn = new List<(StrengthSetSlot Slot, StrengthMovement Movement)>();
        var working = new List<StrengthMovement>();
        for (var index = 0; index < setOrder.Count; index++)
        {
            var setSlot = setOrder[index];
            var repeated = drawn.FindIndex(entry => entry.Slot == setSlot);
            if (repeated >= 0)
            {
                working.Add(drawn[repeated].Movement);
                continue;
            }
            var distinct = drawn.Select(entry => entry.Movement).ToList();
            var taken = new HashSet<string>(distinct.Select(movement => movement.Id), StringComparer.Ordinal) { warmUp.Id };
            var request = setSlot.Kind == StrengthSetSlot.SlotKind.ArmAlternate
                ? new SlotRequest(
                    StrengthRelaxationSlot.Set(index + 1), BucketFor(setSlot), ArmAlternateLadder, taken,
                    new HashSet<string>(drawn.Where(entry => entry.Slot.IsArm).Select(entry => entry.Movement.Id), StringComparer.Ordinal))
                : new SlotRequest(
                    StrengthRelaxationSlot.Set(index + 1), BucketFor(setSlot), WorkingLadder, taken,
                    new HashSet<string>(StringComparer.Ordinal));
            var pick = Draw(
                request, context, state,
                narrow: (pool, letGo) =>
                {
                    // Let go of as a group, the limits are still kept one by one wherever the pool
                    // allows, so a break short of a move that keeps all three keeps as many as it can.
                    if (!letGo.Contains(Rule.BreakLimits))
                    {
                        return pool;
                    }
                    return BreakLimits.Aggregate(pool, (kept, limit) =>
                        StrengthDraw.Preferring(kept, movement => Allows(limit, movement, distinct)));
                },
                slotRule: (movement, letGo) =>
                    (letGo.Contains(Rule.BreakLimits) || FitsBreakLimits(movement, distinct))
                    && (letGo.Contains(Rule.Vigorous) || IsVigorousEnough(movement, context.Equipment)));
            drawn.Add((setSlot, pick));
            working.Add(pick);
        }

        var worked = isArmBreak ? ArmCoolDownRegions : StrengthBreak.WorkedRegionsOf(working);
        var coolDownTaken = new HashSet<string>(working.Select(movement => movement.Id), StringComparer.Ordinal) { warmUp.Id };
        var coolDownRequest = new SlotRequest(
            StrengthRelaxationSlot.CoolDown, StrengthBucket.End, CoolDownLadder, coolDownTaken,
            new HashSet<string>(StringComparer.Ordinal));
        var coolDown = Draw(
            coolDownRequest, context, state, narrow: null,
            slotRule: (movement, letGo) => letGo.Contains(Rule.CoolDownRegion) || worked.Overlaps(movement.Regions));

        return new StrengthBreak(
            SeededGuid.Seeded(context.Seed, IdSalt),
            letter,
            new StrengthBlock(warmUp, StrengthTiming.WarmUpSeconds),
            new ValueList<StrengthSet>(working.Select((movement, index) => new StrengthSet(movement, index + 1))),
            new StrengthBlock(coolDown, StrengthTiming.CoolDownSeconds),
            new ValueList<StrengthRelaxation>(state.Relaxed));
    }

    /// <summary>
    /// The warm-up, from <paramref name="bucket"/>. Let go of as a whole, the shape is still kept
    /// part by part wherever the pool allows, so a pattern with no shaped move left serves the
    /// nearest one rather than a floor, per-side, difficulty-2 move as readily as a floor one
    /// (DECISIONS 58).
    /// </summary>
    private StrengthMovement DrawWarmUp(StrengthBucket bucket, StrengthContext context, StrengthDrawState state)
    {
        var request = new SlotRequest(
            StrengthRelaxationSlot.WarmUp, bucket, WarmUpLadder,
            new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
        return Draw(
            request, context, state,
            narrow: (pool, letGo) =>
            {
                if (!letGo.Contains(Rule.WarmUpShape))
                {
                    return pool;
                }
                return WarmUpShapeParts.Aggregate(pool, (kept, part) => StrengthDraw.Preferring(kept, part));
            },
            slotRule: (movement, letGo) =>
                letGo.Contains(Rule.WarmUpShape) ? movement.IsBodyweight : IsWarmUpShaped(movement));
    }

    // Rules

    /// <summary>
    /// The parts of the warm-up shape after bodyweight, in the order a short pool keeps them:
    /// difficulty 1 first, since a warm-up is started cold, then two-sided, which keeps it to its
    /// 30 s, then off the floor.
    /// </summary>
    public static readonly IReadOnlyList<Func<StrengthMovement, bool>> WarmUpShapeParts =
    [
        movement => movement.Difficulty == 1,
        movement => !movement.PerSide,
        movement => !movement.OnFloor,
    ];

    /// <summary>One bodyweight, non-floor, difficulty-1, two-sided move: something anyone can start cold.</summary>
    public static bool IsWarmUpShaped(StrengthMovement movement) =>
        movement.IsBodyweight && !movement.OnFloor && movement.Difficulty == 1 && !movement.PerSide;

    /// <summary>
    /// Whether a move may be a working set for a user with this kit: with any kit selected only a
    /// vigorous move may, so the light bodyweight moves don't take sets the kit could load.
    /// </summary>
    public static bool IsVigorousEnough(StrengthMovement movement, IReadOnlySet<StrengthEquipment> equipment) =>
        equipment.Count == 0 || movement.Vigorous;

    /// <summary>
    /// At most one per-side, one floor and one grip move among a break's distinct working moves:
    /// one get-down is plenty in office clothes, two per-side moves would stretch the break, and
    /// two grip-heavy moves tire the forearms before the pattern does.
    /// </summary>
    public static bool FitsBreakLimits(StrengthMovement movement, IReadOnlyList<StrengthMovement> chosen) =>
        BreakLimits.All(limit => Allows(limit, movement, chosen));

    /// <summary>The three per-break limits, in the order a short pool keeps them.</summary>
    public enum BreakLimit
    {
        PerSide,
        Floor,
        Grip,
    }

    public static readonly IReadOnlyList<BreakLimit> BreakLimits = [BreakLimit.PerSide, BreakLimit.Floor, BreakLimit.Grip];

    public static bool Allows(BreakLimit limit, StrengthMovement movement, IReadOnlyList<StrengthMovement> chosen) => limit switch
    {
        BreakLimit.PerSide => !(movement.PerSide && chosen.Any(other => other.PerSide)),
        BreakLimit.Floor => !(movement.OnFloor && chosen.Any(other => other.OnFloor)),
        BreakLimit.Grip => !(movement.GripDemand && chosen.Any(other => other.GripDemand)),
        _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, null),
    };

    /// <summary>
    /// The filters every slot shares: what the user can do, nothing served today, nothing excluded,
    /// and the difficulty cap and unlock.
    /// </summary>
    public static bool PassesShared(StrengthMovement movement, StrengthContext context, IReadOnlySet<Rule> letGo)
    {
        if (!StrengthEligibility.IsPossible(movement, context.Equipment, context.SolidWallNearby))
        {
            return false;
        }
        if (!letGo.Contains(Rule.ServedToday) && context.UsedStrengthIdsToday.Contains(movement.Id))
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
    }

    // Drawing

    /// <summary>
    /// Draws one move for <paramref name="request"/> that passes <paramref name="slotRule"/> and the
    /// shared filters, letting go of rules in the request's ladder order until something is left.
    /// <paramref name="narrow"/> may then prefer part of each pool.
    /// </summary>
    private StrengthMovement Draw(
        SlotRequest request,
        StrengthContext context,
        StrengthDrawState state,
        Func<IReadOnlyList<StrengthMovement>, IReadOnlySet<Rule>, IReadOnlyList<StrengthMovement>>? narrow,
        Func<StrengthMovement, IReadOnlySet<Rule>, bool> slotRule)
    {
        var inBucket = Library.MovementsIn(request.Bucket);
        var boosted = context.Focus.BoostedRegions();
        var pick = StrengthDraw.Pick(
            request.Slot, request.Ladder, state,
            weight: movement =>
            {
                var focus = boosted.Overlaps(movement.Regions) ? 3.0 : 1.0;
                return focus * StrengthDraw.RecencyWeight(movement, context.Recency);
            },
            candidates: letGo =>
            {
                var pool = inBucket.Where(movement =>
                {
                    var comesBack = letGo.Contains(Rule.ArmAlternate) && request.Repeatable.Contains(movement.Id);
                    if (request.Taken.Contains(movement.Id) && !comesBack)
                    {
                        return false;
                    }
                    if (letGo.Contains(Rule.Anything))
                    {
                        return StrengthEligibility.IsPossible(movement, context.Equipment, context.SolidWallNearby);
                    }
                    return PassesShared(movement, context, letGo) && slotRule(movement, letGo);
                }).ToList();
                return narrow is null ? pool : narrow(pool, letGo);
            });
        // Only a pattern with nothing the user can do gets here, since the last rung keeps every
        // move they can; any move is still better than a hole in the break.
        return pick ?? (inBucket.Count > 0 ? inBucket[0] : Library.Movements[0]);
    }
}
