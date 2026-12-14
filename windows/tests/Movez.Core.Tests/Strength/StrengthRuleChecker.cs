using Movez.Core.Library;
using Movez.Core.Settings;
using Movez.Core.Strength;

namespace Movez.Core.Tests.Strength;

/// <summary>
/// Checks built strength breaks, end-range breaks and micro-breaks against the rule list in
/// <c>scripts/strength-rules.json</c>, the same list <c>scripts/simulate_strength.py</c> checks, so
/// the simulation and this cross-check agree on what a violation is.
/// </summary>
/// <remarks>
/// It is written against the rules, not the builders: a hard rule is broken whenever a break breaks
/// it, and a where-possible rule only when another move that keeps it, and keeps every other rule
/// the served move keeps, was available for the same slot. Running short of moves late in a long
/// day is what the builders' relaxation ladders are for, and is not a violation.
/// </remarks>
internal sealed class StrengthRuleChecker(StrengthLibrary library, IReadOnlySet<StrengthEquipment> equipment, bool solidWallNearby)
{
    /// <summary>
    /// Every rule id this checker can report; <see cref="StrengthSimulationCrossCheckTests"/> holds
    /// it to the JSON's list.
    /// </summary>
    public static readonly IReadOnlyList<string> Implemented =
    [
        "s6-shape", "s6-day-patterns", "s6-lead", "s6-same-move-twice", "s6-distinct",
        "s6-warm-up-pattern", "s6-warm-up-shape", "s6-warm-up-timing", "s6-cool-down-end",
        "s6-cool-down-region", "s6-per-side-limit", "s6-floor-limit", "s6-grip-limit", "s6-equipment",
        "s6-wall", "s6-served-today", "s6-excluded", "s6-difficulty", "s6-dose",
        "s6-arm-break", "s6-arm-alternate", "s6-vigorous-sets",
        "s7-end-only", "s7-no-floor", "s7-wall", "s7-distinct", "s7-shape", "s7-same-posture",
        "s7-previous-region", "s7-next-break-region", "s7-served-today", "s7-excluded", "s7-difficulty",
        "s22-letter", "s22-count", "s22-end-range-shape", "s22-end-range-distinct", "s22-end-range-wall",
        "s22-end-range-served-today", "s22-end-range-worked-regions", "s22-end-range-excluded",
        "s22-end-range-difficulty", "s22-arm-break-position",
    ];

    /// <summary>One where-possible rule: its id and whether a move keeps it.</summary>
    public sealed record Rule(string Id, Func<StrengthMovement, bool> Keeps);

    private static readonly IReadOnlySet<StrengthEquipment> NoEquipment = new HashSet<StrengthEquipment>();

    public StrengthLibrary Library { get; } = library;

    public IReadOnlySet<StrengthEquipment> Equipment { get; } = equipment;

    public bool SolidWallNearby { get; } = solidWallNearby;

    /// <summary>
    /// The where-possible rules <paramref name="pick"/> broke needlessly: those some other move in
    /// <paramref name="universe"/> keeps together with every rule <paramref name="pick"/> keeps.
    /// <paramref name="usable"/> narrows which such moves count.
    /// </summary>
    public static List<string> NeedlessBreaks(
        StrengthMovement pick,
        IReadOnlyList<StrengthMovement> universe,
        IReadOnlyList<Rule> rules,
        Func<StrengthMovement, IReadOnlyList<Rule>, bool>? usable = null)
    {
        var kept = rules.Where(rule => rule.Keeps(pick)).ToList();
        var violations = new List<string>();
        foreach (var rule in rules.Where(rule => !rule.Keeps(pick)))
        {
            var need = kept.Append(rule).ToList();
            var found = universe.Any(candidate =>
                candidate.Id != pick.Id && need.All(each => each.Keeps(candidate)) && (usable?.Invoke(candidate, need) ?? true));
            if (found)
            {
                violations.Add(rule.Id);
            }
        }
        return violations;
    }

    private bool IsPossible(StrengthMovement movement, IReadOnlySet<StrengthEquipment>? kit = null) =>
        StrengthEligibility.IsPossible(movement, kit ?? Equipment, SolidWallNearby);

    private static List<Rule> Shared(
        string prefix, IReadOnlySet<string> used, IReadOnlySet<string> excluded, int cap, IReadOnlySet<StrengthBucket> unlocked) =>
    [
        new($"{prefix}-served-today", movement => !used.Contains(movement.Id)),
        new($"{prefix}-excluded", movement => !excluded.Contains(movement.Id)),
        new($"{prefix}-difficulty", movement => IsWithinDifficulty(movement, cap, unlocked)),
    ];

    // The rules' own predicates

    // Written out from the rule text in strength-rules.json, not borrowed from the builders, so a
    // bug in a builder's predicate shows up here as a violation instead of agreeing with itself.

    /// <summary>
    /// s6-difficulty, s7-difficulty, s22-end-range-difficulty: "Difficulty at most the cap, and
    /// difficulty 3 only in an unlocked pattern."
    /// </summary>
    public static bool IsWithinDifficulty(StrengthMovement movement, int cap, IReadOnlySet<StrengthBucket> unlocked) =>
        movement.Difficulty <= cap && (movement.Difficulty < 3 || unlocked.Contains(movement.Bucket));

    /// <summary>s6-warm-up-shape: "The warm-up is bodyweight, not on the floor, difficulty 1 and two-sided."</summary>
    public static bool IsWarmUpShaped(StrengthMovement movement) =>
        movement.Equipment.Count == 0 && !movement.OnFloor && movement.Difficulty == 1 && !movement.PerSide;

    /// <summary>s7-same-posture: a move done from a chair is seated; anything else is standing.</summary>
    public static bool IsSeated(StrengthMovement movement) => movement.Settings.Contains(MovementSetting.Chair);

    /// <summary>A micro-break's second move: a different move, two-sided, in the first one's posture.</summary>
    public static bool IsPartner(StrengthMovement candidate, StrengthMovement first) =>
        candidate.Id != first.Id && !candidate.PerSide && IsSeated(candidate) == IsSeated(first);

    // Strength breaks

    /// <summary>
    /// The regions an arm break's cool-down may stretch, written out from the rule rather than read
    /// from the builder.
    /// </summary>
    public static readonly IReadOnlySet<Region> ArmCoolDownRegions =
        new HashSet<Region> { Region.Shoulder, Region.Chest, Region.Arm, Region.WristForearm };

    /// <summary>
    /// The pattern a break's warm-up must come from: the first set's, or for an arm break the day's
    /// push (A) or pull (B).
    /// </summary>
    private static StrengthBucket? WarmUpBucket(StrengthBreak strengthBreak, bool isArmBreak)
    {
        if (isArmBreak)
        {
            return strengthBreak.Letter == StrengthDayLetter.DayA ? StrengthBucket.Psh : StrengthBucket.Pul;
        }
        return strengthBreak.Sets.Count > 0 ? strengthBreak.Sets[0].Movement.Bucket : null;
    }

    /// <summary><paramref name="setOrder"/> is the plan's slots the break was built from; an arm break is told by them.</summary>
    public List<string> Check(StrengthBreak strengthBreak, IReadOnlyList<StrengthSetSlot> setOrder, StrengthContext context) =>
        [.. HardViolations(strengthBreak, setOrder, context), .. SoftViolations(strengthBreak, setOrder, context)];

    private List<string> HardViolations(StrengthBreak strengthBreak, IReadOnlyList<StrengthSetSlot> setOrder, StrengthContext context)
    {
        var violations = new List<string>();
        var warmUp = strengthBreak.WarmUp;
        var coolDown = strengthBreak.CoolDown;
        var moves = strengthBreak.Sets.Select(set => set.Movement).ToList();
        var isArmBreak = setOrder.Any(slot => slot.IsArm);
        if (moves.Count != 3)
        {
            violations.Add("s6-shape");
        }
        violations.AddRange(SlotViolations(moves, setOrder, context));
        var ids = new[] { warmUp.Movement.Id }.Concat(Distinct(moves).Select(movement => movement.Id)).Append(coolDown.Movement.Id).ToList();
        if (ids.Distinct().Count() != ids.Count)
        {
            violations.Add("s6-distinct");
        }
        if (warmUp.Movement.Bucket != WarmUpBucket(strengthBreak, isArmBreak))
        {
            violations.Add("s6-warm-up-pattern");
        }
        if (warmUp.Seconds != 30)
        {
            violations.Add("s6-warm-up-timing");
        }
        if (coolDown.Movement.Bucket != StrengthBucket.End || coolDown.Seconds != 30)
        {
            violations.Add("s6-cool-down-end");
        }
        foreach (var movement in new[] { warmUp.Movement, coolDown.Movement }.Concat(moves))
        {
            if (!movement.IsBodyweight && !Equipment.Overlaps(movement.Equipment))
            {
                violations.Add("s6-equipment");
            }
            if (!SolidWallNearby && movement.Settings.Contains(MovementSetting.Wall))
            {
                violations.Add("s6-wall");
            }
        }
        // `StrengthSet`'s constructor copies the library's dose, so this holds by construction and
        // is kept as the rule list's record of S4 rather than as a check that could catch a builder.
        if (strengthBreak.Sets.Any(set => set.Dose != Library.Movement(set.Movement.Id)?.Dose))
        {
            violations.Add("s6-dose");
        }
        return violations;
    }

    /// <summary>
    /// The same slot twice is the same move and two different slots are two different moves; an
    /// arm break's third set is from its first two's bucket, and a different move wherever the
    /// bucket has another the user may be served. The arm move's own repeat is judged by that rule
    /// rather than as two slots with one move.
    /// </summary>
    private List<string> SlotViolations(List<StrengthMovement> moves, IReadOnlyList<StrengthSetSlot> setOrder, StrengthContext context)
    {
        var violations = new List<string>();
        var pairs = new List<(int First, int Second)>();
        for (var first = 0; first < moves.Count; first++)
        {
            for (var second = first + 1; second < moves.Count; second++)
            {
                pairs.Add((first, second));
            }
        }
        var isArmBreak = setOrder.Any(slot => slot.IsArm);
        bool Judged((int First, int Second) pair) =>
            !(isArmBreak && setOrder[pair.First] != setOrder[pair.Second] && setOrder[pair.First].IsArm && setOrder[pair.Second].IsArm);
        if (setOrder.Count != moves.Count
            || pairs.Where(Judged).Any(pair =>
                (setOrder[pair.First] == setOrder[pair.Second]) != (moves[pair.First].Id == moves[pair.Second].Id)))
        {
            violations.Add("s6-same-move-twice");
        }
        if (!isArmBreak)
        {
            return violations;
        }
        if (moves.Count != 3 || moves[2].Bucket != moves[0].Bucket)
        {
            violations.Add("s6-arm-alternate");
        }
        else if (moves[2].Id == moves[0].Id)
        {
            // A repeat is let in only after the moves served today and the vigorous rule are let
            // go, and before the exclusions and the difficulty cap, so it is needless when another
            // move keeps those two as well as the repeat does.
            var rules = Shared("s6", context.UsedStrengthIdsToday, context.Excluded, context.DifficultyCap, context.UnlockedBuckets)
                .Where(rule => rule.Id != "s6-served-today")
                .ToList();
            var kept = rules.Where(rule => rule.Keeps(moves[0])).ToList();
            var other = Library.MovementsIn(moves[0].Bucket).Any(candidate =>
                candidate.Id != moves[0].Id && IsPossible(candidate) && kept.All(rule => rule.Keeps(candidate)));
            if (other)
            {
                violations.Add("s6-arm-alternate");
            }
        }
        return violations;
    }

    private List<string> SoftViolations(StrengthBreak strengthBreak, IReadOnlyList<StrengthSetSlot> setOrder, StrengthContext context)
    {
        var shared = Shared("s6", context.UsedStrengthIdsToday, context.Excluded, context.DifficultyCap, context.UnlockedBuckets);
        var warmUp = strengthBreak.WarmUp.Movement;
        var moves = strengthBreak.Sets.Select(set => set.Movement).ToList();
        var isArmBreak = setOrder.Any(slot => slot.IsArm);
        var warmUpBucket = WarmUpBucket(strengthBreak, isArmBreak) ?? warmUp.Bucket;
        var violations = NeedlessBreaks(
            warmUp,
            Library.MovementsIn(warmUpBucket).Where(movement => IsPossible(movement)).ToList(),
            [new Rule("s6-warm-up-shape", IsWarmUpShaped), .. shared]);
        // With any kit selected a working set should be vigorous; bodyweight-only has no such rule.
        List<Rule> vigorous = Equipment.Count == 0 ? [] : [new Rule("s6-vigorous-sets", movement => movement.Vigorous)];
        var earlier = new List<StrengthMovement>();
        foreach (var movement in Distinct(moves))
        {
            var taken = new HashSet<string>(earlier.Select(each => each.Id)) { warmUp.Id };
            var chosen = earlier.ToList();
            List<Rule> limits =
            [
                new("s6-per-side-limit", candidate => !(candidate.PerSide && chosen.Any(each => each.PerSide))),
                new("s6-floor-limit", candidate => !(candidate.OnFloor && chosen.Any(each => each.OnFloor))),
                new("s6-grip-limit", candidate => !(candidate.GripDemand && chosen.Any(each => each.GripDemand))),
            ];
            var universe = Library.MovementsIn(movement.Bucket).Where(each => IsPossible(each) && !taken.Contains(each.Id)).ToList();
            violations.AddRange(NeedlessBreaks(movement, universe, [.. limits, .. vigorous, .. shared]));
            earlier.Add(movement);
        }
        var worked = isArmBreak ? ArmCoolDownRegions : new HashSet<Region>(moves.SelectMany(movement => movement.Regions));
        var coolTaken = new HashSet<string>(moves.Select(movement => movement.Id)) { warmUp.Id };
        var coolUniverse = Library.MovementsIn(StrengthBucket.End).Where(each => IsPossible(each) && !coolTaken.Contains(each.Id)).ToList();
        var region = new Rule("s6-cool-down-region", movement => worked.Overlaps(movement.Regions));
        violations.AddRange(NeedlessBreaks(strengthBreak.CoolDown.Movement, coolUniverse, [region, .. shared]));
        return violations;
    }

    private static List<StrengthMovement> Distinct(IEnumerable<StrengthMovement> moves)
    {
        var seen = new HashSet<string>();
        return moves.Where(movement => seen.Add(movement.Id)).ToList();
    }

    // End-range breaks

    public List<string> Check(EndRangeBreak endRange, StrengthContext context, IReadOnlySet<Region> workedToday)
    {
        var violations = new List<string>();
        var moves = endRange.Blocks.Select(block => block.Movement).ToList();
        if (moves.Count != 4 || endRange.Blocks.Any(block => block.Movement.Bucket != StrengthBucket.End || block.Seconds != 60))
        {
            violations.Add("s22-end-range-shape");
        }
        if (moves.Select(movement => movement.Id).Distinct().Count() != moves.Count)
        {
            violations.Add("s22-end-range-distinct");
        }
        if (!SolidWallNearby && moves.Any(movement => movement.Settings.Contains(MovementSetting.Wall)))
        {
            violations.Add("s22-end-range-wall");
        }
        List<Rule> rules =
        [
            .. Shared("s22-end-range", context.UsedStrengthIdsToday, context.Excluded, context.DifficultyCap, context.UnlockedBuckets),
            new Rule("s22-end-range-worked-regions", movement => !workedToday.Overlaps(movement.Regions)),
        ];
        for (var index = 0; index < moves.Count; index++)
        {
            var taken = new HashSet<string>(moves.Take(index).Select(movement => movement.Id));
            var universe = Library.MovementsIn(StrengthBucket.End).Where(each => IsPossible(each, NoEquipment) && !taken.Contains(each.Id)).ToList();
            violations.AddRange(NeedlessBreaks(moves[index], universe, rules));
        }
        return violations;
    }

    // Micro-breaks

    public List<string> Check(StrengthMicroBreak micro, StrengthMicroContext context)
    {
        var moves = micro.Blocks.Select(block => block.Movement).ToList();
        var violations = new List<string>();
        if (moves.Any(movement => movement.Bucket != StrengthBucket.End))
        {
            violations.Add("s7-end-only");
        }
        if (moves.Any(movement => movement.OnFloor))
        {
            violations.Add("s7-no-floor");
        }
        if (!SolidWallNearby && moves.Any(movement => movement.Settings.Contains(MovementSetting.Wall)))
        {
            violations.Add("s7-wall");
        }
        if (moves.Select(movement => movement.Id).Distinct().Count() != moves.Count)
        {
            violations.Add("s7-distinct");
        }
        if (moves.Count == 2 && IsSeated(moves[0]) != IsSeated(moves[1]))
        {
            violations.Add("s7-same-posture");
        }
        if (moves.Count == 0)
        {
            violations.Add("s7-shape");
            return violations;
        }
        var first = moves[0];

        var pool = Library.MicroEligible
            .Where(movement => movement.Bucket == StrengthBucket.End && !movement.OnFloor && IsPossible(movement, NoEquipment))
            .ToList();
        var ladder = MicroLadderRules(context);
        var upcoming = RegionsOf(context.NextFullBreakIds);
        List<Rule> rules = [.. ladder, new Rule("s7-next-break-region", movement => !upcoming.Overlaps(movement.Regions))];
        var ladderIds = new HashSet<string>(ladder.Select(rule => rule.Id));
        // A first move is only an alternative when it makes a whole micro-break: per-side, or with a
        // partner keeping the same rules, the next-break preference aside.
        bool Opener(StrengthMovement candidate, IReadOnlyList<Rule> need)
        {
            var kept = need.Where(rule => ladderIds.Contains(rule.Id)).ToList();
            return candidate.PerSide || pool.Any(partner => IsPartner(partner, candidate) && kept.All(rule => rule.Keeps(partner)));
        }
        violations.AddRange(NeedlessBreaks(first, pool, rules, Opener));
        violations.AddRange(ShapeViolations(micro, pool, ladder));
        if (moves.Count == 2)
        {
            var partners = pool.Where(movement => IsPartner(movement, first)).ToList();
            violations.AddRange(NeedlessBreaks(moves[1], partners, rules));
        }
        return violations;
    }

    private List<Rule> MicroLadderRules(StrengthMicroContext context)
    {
        var previous = RegionsOf(context.LastMicroMovementIds);
        previous.UnionWith(context.LastMicroRegions);
        return
        [
            new("s7-served-today", movement => !context.UsedStrengthIdsToday.Contains(movement.Id)),
            new("s7-previous-region", movement => !previous.Overlaps(movement.Regions)),
            new("s7-excluded", movement => !context.Excluded.Contains(movement.Id)),
            new("s7-difficulty", movement => IsWithinDifficulty(movement, context.DifficultyCap, context.UnlockedBuckets)),
        ];
    }

    private static List<string> ShapeViolations(StrengthMicroBreak micro, List<StrengthMovement> pool, List<Rule> ladder)
    {
        var blocks = micro.Blocks;
        if (blocks.Count == 0)
        {
            return [];
        }
        var first = blocks[0].Movement;
        switch (blocks.Count)
        {
            case 1:
                if (blocks[0].Seconds != 60)
                {
                    return ["s7-shape"];
                }
                if (first.PerSide)
                {
                    return [];
                }
                // Alone for the minute only when nothing could have made a proper micro-break.
                var kept = ladder.Where(rule => rule.Keeps(first)).ToList();
                var better = pool.Any(candidate =>
                    (candidate.PerSide || IsPartner(candidate, first)) && kept.All(rule => rule.Keeps(candidate)));
                return better ? ["s7-shape"] : [];
            case 2:
                var twoSided = blocks.All(block => !block.Movement.PerSide && block.Seconds == 30);
                return twoSided ? [] : ["s7-shape"];
            default:
                return ["s7-shape"];
        }
    }

    private HashSet<Region> RegionsOf(IEnumerable<string> ids) =>
        new(ids.Select(id => Library.Movement(id)).OfType<StrengthMovement>().SelectMany(movement => movement.Regions));
}

/// <summary>
/// The planner rules (S22 letters, counts and the arm break's place, S6 set orders), judged from the
/// completed breaks alone rather than by asking the planner again.
/// </summary>
internal sealed class StrengthPlanChecker
{
    /// <summary>
    /// Where an arm break falls, from the rules alone: the fourth break, or the third under More
    /// arms, and none for a kit with equipment but no dumbbells.
    /// </summary>
    public int? ArmPosition { get; }

    private readonly Dictionary<int, StrengthDayLetter> letters = [];

    /// <summary>Each pattern's last lead, as the index of the completed break that led with it.</summary>
    private readonly Dictionary<StrengthBucket, int> lastLed = [];
    private int completed;
    private int day;
    private int perDay;
    private int doneToday;

    /// <summary>Today's completed pattern breaks, and their sets: an arm break counts toward neither.</summary>
    private int patternBreaksToday;
    private Dictionary<StrengthBucket, int> setsToday = [];

    public StrengthPlanChecker(StrengthFocus focus, IReadOnlySet<StrengthEquipment> equipment)
    {
        var possible = equipment.Count == 0 || equipment.Contains(StrengthEquipment.Dumbbells);
        ArmPosition = possible ? (focus == StrengthFocus.MoreArms ? 2 : 3) : null;
    }

    public void StartDay(int day, int perDay)
    {
        this.day = day;
        this.perDay = perDay;
        doneToday = 0;
        patternBreaksToday = 0;
        setsToday = [];
    }

    public StrengthDayLetter ExpectedLetter()
    {
        if (letters.TryGetValue(day, out var letter))
        {
            return letter;
        }
        var earlier = letters.Keys.Where(key => key < day).ToList();
        if (earlier.Count == 0)
        {
            return StrengthDayLetter.DayA;
        }
        return letters[earlier.Max()].Other();
    }

    /// <summary>Today's arm break index: the position, only when the day has more breaks than it.</summary>
    private int? ArmIndex => ArmPosition is { } position && perDay > position ? position : null;

    /// <summary>The planner rules <paramref name="plan"/> breaks, <paramref name="sets"/> being the patterns of the break built from it.</summary>
    public List<string> Check(NextFullBreak plan, IReadOnlyList<StrengthBucket> sets)
    {
        if (plan is not NextFullBreak.Strength strength)
        {
            return doneToday < perDay ? ["s22-count"] : [];
        }
        var violations = new List<string>();
        if (doneToday >= perDay)
        {
            violations.Add("s22-count");
        }
        var expected = ExpectedLetter();
        if (strength.Letter != expected)
        {
            violations.Add("s22-letter");
        }
        var setOrder = strength.SetOrder;
        var isArmBreak = setOrder.Any(slot => slot.IsArm);
        if (isArmBreak != (doneToday == ArmIndex))
        {
            violations.Add("s22-arm-break-position");
        }
        if (isArmBreak)
        {
            var arm = expected == StrengthDayLetter.DayA ? StrengthBucket.Tri : StrengthBucket.Bic;
            var shaped = setOrder.SequenceEqual([StrengthSetSlot.Arm(arm), StrengthSetSlot.Arm(arm), StrengthSetSlot.ArmAlternate(arm)])
                && sets.SequenceEqual([arm, arm, arm]);
            if (!shaped)
            {
                violations.Add("s6-arm-break");
            }
            return violations;
        }
        var (first, second) = expected.Patterns();
        if (patternBreaksToday == 0)
        {
            if (!sets.SequenceEqual([first, second, StrengthBucket.Cor]))
            {
                violations.Add("s6-day-patterns");
            }
            return violations;
        }
        if (sets.Count != 3 || sets[0] != sets[2] || !new HashSet<StrengthBucket>(sets.Take(2)).SetEquals([first, second]))
        {
            violations.Add("s6-day-patterns");
            return violations;
        }
        violations.AddRange(LeadViolations(sets[0], sets[1], first));
        return violations;
    }

    /// <summary>
    /// A later break leads with the pattern that has fewer sets so far today; a tie goes to the one
    /// that led less recently, and to the day's first pattern when neither has ever led.
    /// </summary>
    private List<string> LeadViolations(StrengthBucket lead, StrengthBucket other, StrengthBucket first)
    {
        var leadSets = setsToday.GetValueOrDefault(lead);
        var otherSets = setsToday.GetValueOrDefault(other);
        if (leadSets != otherSets)
        {
            return leadSets > otherSets ? ["s6-lead"] : [];
        }
        var led = lastLed.TryGetValue(lead, out var a) ? a : -1;
        var otherLed = lastLed.TryGetValue(other, out var b) ? b : -1;
        return led > otherLed || (led == otherLed && lead != first) ? ["s6-lead"] : [];
    }

    /// <summary>
    /// Records a completed break. An arm break leads with nothing and its sets count toward neither
    /// pattern, so only the pattern breaks move the leads and the set counts.
    /// </summary>
    public void RecordCompleted(StrengthDayLetter letter, IReadOnlyList<StrengthSetSlot> setOrder, IReadOnlyList<StrengthBucket> sets)
    {
        letters.TryAdd(day, letter);
        completed += 1;
        doneToday += 1;
        if (setOrder.Any(slot => slot.IsArm))
        {
            return;
        }
        if (patternBreaksToday > 0 && sets.Count > 0)
        {
            lastLed[sets[0]] = completed - 1;
        }
        patternBreaksToday += 1;
        foreach (var bucket in sets)
        {
            setsToday[bucket] = setsToday.GetValueOrDefault(bucket) + 1;
        }
    }
}
