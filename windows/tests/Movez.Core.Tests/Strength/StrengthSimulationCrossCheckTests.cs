using System.Text.Json;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Strength;

/// <summary>
/// The C# half of the strength simulation (S10): the real planner and builders, run over 200 fixed
/// seeds in every equipment configuration and at the app's defaults, checked by
/// <see cref="StrengthRuleChecker"/> against the rule list <c>scripts/simulate_strength.py</c> uses,
/// must break no rule.
/// </summary>
/// <remarks>
/// Each seed is one day of six full breaks with a micro-break before each, the strength breaks a
/// day cycling 1–4 and one strength break in ten skipped; seeds run as 5-day weeks from a fresh
/// history, so the letters, the set orders and the no-repeat rules all meet their edge cases. The
/// weeks alternate between no focus and More arms, so every kit meets the arm break at the fourth
/// break and at the third (or, kettlebell-only, never), with the focus weighting in its draws.
/// </remarks>
public sealed class StrengthSimulationCrossCheckTests
{
    private const int Seeds = 200;
    private const int DaysPerWeek = 5;

    /// <summary>The rule list is read from <c>scripts/strength-rules.json</c> where the script keeps it, never copied.</summary>
    [Fact]
    public void testTheRuleListMatchesTheSimulation()
    {
        var path = Path.Combine(RoutineTestSupport.RepoRoot, "scripts", "strength-rules.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var rules = document.RootElement.GetProperty("rules").EnumerateArray().ToList();
        var ids = rules
            .Where(rule => rule.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
            .Select(rule => rule.GetProperty("id").GetString()!)
            .ToList();
        Assert.Equal(rules.Count, ids.Count);
        Assert.True(new HashSet<string>(ids).SetEquals(StrengthRuleChecker.Implemented));
        Assert.Equal(StrengthRuleChecker.Implemented.Count, ids.Count);
    }

    [Fact]
    public void testTwoHundredSeedsBreakNoRuleInAnyConfiguration()
    {
        Assert.Equal(16, StrengthSimulationRun.Configuration.All.Count);
        var configurations = StrengthSimulationRun.Configuration.All
            .Append(StrengthSimulationRun.Configuration.AppDefaults)
            .Append(StrengthSimulationRun.Configuration.AppDefaultsWithDumbbells);
        foreach (var configuration in configurations)
        {
            var outcome = new StrengthSimulationRun.Outcome();
            for (var weekStart = 0; weekStart < Seeds; weekStart += DaysPerWeek)
            {
                var focus = weekStart / DaysPerWeek % 2 == 0 ? StrengthFocus.None : StrengthFocus.MoreArms;
                var run = new StrengthSimulationRun(configuration, focus, outcome);
                run.Week(weekStart, Math.Min(weekStart + DaysPerWeek, Seeds));
                outcome = run.Outcome_;
            }
            Assert.True(outcome.Violations.Count == 0,
                $"{configuration}: {string.Join("; ", outcome.FirstExample.Select(entry => $"{entry.Key} {outcome.Violations[entry.Key]}× e.g. {entry.Value}"))}");
            Assert.True(outcome.StrengthBreaks > Seeds, configuration.ToString());
            Assert.True(outcome.EndRangeBreaks > Seeds, configuration.ToString());
            // Both arm-break positions are reached wherever the kit allows one, and none without.
            if (StrengthDayPlanner.ArmBreakPossible(configuration.Equipment))
            {
                Assert.True(outcome.ArmBreaks.GetValueOrDefault(StrengthFocus.None) > 0, configuration.ToString());
                Assert.True(outcome.ArmBreaks.GetValueOrDefault(StrengthFocus.MoreArms) > 0, configuration.ToString());
            }
            else
            {
                Assert.Empty(outcome.ArmBreaks);
            }
            Assert.Equal(Seeds * StrengthSimulationRun.FullBreaksPerDay, outcome.MicroBreaks);
        }
    }
}

/// <summary>
/// One simulated week from a fresh history, driving the planner and the three builders the way the
/// coordinator will and checking every break they build.
/// </summary>
internal sealed class StrengthSimulationRun
{
    public const int FullBreaksPerDay = 6;

    /// <summary>
    /// One configuration: equipment owned, the wall, the difficulty cap and the patterns whose
    /// difficulty-3 moves are unlocked.
    /// </summary>
    public sealed record Configuration(IReadOnlySet<StrengthEquipment> Equipment, bool Wall, int Cap, IReadOnlySet<StrengthBucket> Unlocked)
    {
        private static readonly int[] Caps = [2, 3];
        private static readonly bool[] Walls = [true, false];

        private static readonly IReadOnlySet<StrengthBucket> Everything = new HashSet<StrengthBucket>(StrengthBucketExtensions.AllCases);

        public override string ToString()
        {
            var kit = string.Join(" + ", SwiftSorted(Equipment.Select(item => item.RawValue())));
            return $"{(kit.Length == 0 ? "bodyweight" : kit)}, {(Wall ? "wall" : "no wall")}, cap {Cap}";
        }

        private static List<string> SwiftSorted(IEnumerable<string> values)
        {
            var list = values.ToList();
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>
        /// The app's defaults: no equipment, a wall, Beginner, nothing unlocked. Its pools are the
        /// smallest, so it is where a long day runs out of moves and the ladders are tested hardest.
        /// </summary>
        public static Configuration AppDefaults { get; } = new(
            new HashSet<StrengthEquipment>(), true, SettingsStore.StrengthDifficultyDefault, new HashSet<StrengthBucket>());

        /// <summary>
        /// The defaults with dumbbells: kit at the Beginner cap, where no squat or lunge is vigorous
        /// and the cap wins over the vigorous rule (DECISIONS 71, LIB-2).
        /// </summary>
        public static Configuration AppDefaultsWithDumbbells { get; } = new(
            new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells }, true, SettingsStore.StrengthDifficultyDefault,
            new HashSet<StrengthBucket>());

        /// <summary>Dumbbells × kettlebell × wall at caps 2 and 3, every difficulty-3 pattern unlocked.</summary>
        public static IReadOnlyList<Configuration> All
        {
            get
            {
                IReadOnlySet<StrengthEquipment>[] kits =
                [
                    new HashSet<StrengthEquipment>(),
                    new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells },
                    new HashSet<StrengthEquipment> { StrengthEquipment.Kettlebell },
                    new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell },
                ];
                return Caps
                    .SelectMany(cap => kits.SelectMany(kit => Walls.Select(wall => new Configuration(kit, wall, cap, Everything))))
                    .ToList();
            }
        }
    }

    /// <summary>What a configuration's runs came to.</summary>
    public sealed class Outcome
    {
        public Dictionary<string, int> Violations { get; } = [];
        public Dictionary<string, string> FirstExample { get; } = [];
        public int StrengthBreaks { get; set; }

        /// <summary>Arm breaks built, by the focus of the week they fell in.</summary>
        public Dictionary<StrengthFocus, int> ArmBreaks { get; } = [];

        public int EndRangeBreaks { get; set; }
        public int MicroBreaks { get; set; }

        public void Add(IReadOnlyList<string> rules, Func<string> example)
        {
            foreach (var rule in rules)
            {
                Violations[rule] = Violations.GetValueOrDefault(rule) + 1;
                FirstExample.TryAdd(rule, example());
            }
        }
    }

    /// <summary>The state a day carries from break to break.</summary>
    private sealed class Day(int index, int perDay, IReadOnlyDictionary<string, double> recency)
    {
        public int Index { get; } = index;
        public int PerDay { get; } = perDay;
        public IReadOnlyDictionary<string, double> Recency { get; } = recency;
        public HashSet<string> Served { get; } = [];
        public HashSet<Region> Worked { get; } = [];
    }

    /// <summary>A full break as built, with the context it was built from.</summary>
    private sealed record Full(StrengthContext Context, StrengthBreak? Strength = null, EndRangeBreak? EndRange = null)
    {
        public IReadOnlyList<string> Ids => Strength?.MovementIds ?? EndRange?.MovementIds ?? [];
    }

    private readonly Configuration configuration;
    private readonly StrengthFocus focus;
    private static StrengthLibrary Library => StrengthTestSupport.Library;
    private readonly CrossModeUsage usage;
    private readonly StrengthRuleChecker checker;
    private readonly List<BreakRecord> records = [];
    private readonly StrengthPlanChecker plans;
    private readonly Dictionary<int, Dictionary<string, int>> servedByDay = [];

    /// <summary>The last micro-break's moves. Like the coordinator's <c>lastMicroIds</c> it survives midnight.</summary>
    private IReadOnlySet<string> lastMicro = new HashSet<string>();

    /// <summary>Swift's <c>outcome</c>; the underscore keeps it apart from the nested <see cref="Outcome"/> type.</summary>
    public Outcome Outcome_ { get; }

    public StrengthSimulationRun(Configuration configuration, StrengthFocus focus, Outcome outcome)
    {
        this.configuration = configuration;
        this.focus = focus;
        Outcome_ = outcome;
        plans = new StrengthPlanChecker(focus, configuration.Equipment);
        usage = new CrossModeUsage(StrengthTestSupport.MovementLibrary, Library);
        checker = new StrengthRuleChecker(Library, configuration.Equipment, configuration.Wall);
    }

    /// <summary>Simulates the seeds from <paramref name="start"/> up to, not including, <paramref name="end"/>.</summary>
    public void Week(int start, int end)
    {
        for (var seed = start; seed < end; seed++)
        {
            var offset = seed - start;
            var day = new Day(offset, 1 + seed % 4, RecencyBefore(offset));
            plans.StartDay(offset, day.PerDay);
            for (var slot = 0; slot < FullBreaksPerDay; slot++)
            {
                var breakSeed = unchecked((ulong)seed * 1_000_003 + (ulong)slot * 7_919);
                var at = StrengthTestSupport.Day(offset).AddSeconds(slot * 3600.0);
                FullBreakSlot(breakSeed, at, day);
            }
        }
    }

    /// <summary>A micro-break that avoids a preview of the next full break, then that full break.</summary>
    private void FullBreakSlot(ulong seed, DateTimeOffset at, Day day)
    {
        var plan = new StrengthDayPlanner().Next(
            records, day.PerDay, focus, StrengthDayPlanner.ArmBreakPossible(configuration.Equipment), at);
        var preview = BuildFull(plan, seed, day);
        MicroBreak(unchecked(seed + 1), new HashSet<string>(preview.Ids), day);

        var full = BuildFull(plan, seed, day);
        var sets = full.Strength?.Sets.Select(set => set.Movement.Bucket).ToList() ?? [];
        string Example() => $"{focus.RawValue()}: " + string.Join(" · ", full.Ids);
        Outcome_.Add(plans.Check(plan, sets), Example);
        if (full.Strength is { } strengthBreak && plan is NextFullBreak.Strength strength)
        {
            Outcome_.Add(checker.Check(strengthBreak, strength.SetOrder, full.Context), Example);
            if (strength.SetOrder.Any(slot => slot.IsArm))
            {
                Outcome_.ArmBreaks[focus] = Outcome_.ArmBreaks.GetValueOrDefault(focus) + 1;
            }
            Complete(strengthBreak, strength.SetOrder, skipped: (seed >> 3) % 10 == 0, at, day);
        }
        else if (full.EndRange is { } endRange)
        {
            Outcome_.Add(checker.Check(endRange, full.Context, day.Worked), Example);
            Outcome_.EndRangeBreaks += 1;
            Serve(endRange.MovementIds, day);
            records.Add(StrengthTestSupport.Record(at, BreakKind.EndRange));
        }
    }

    private void MicroBreak(ulong seed, IReadOnlySet<string> nextFullBreakIds, Day day)
    {
        var context = new StrengthMicroContext
        {
            UsedStrengthIdsToday = Widened(day.Served),
            LastMicroMovementIds = lastMicro,
            NextFullBreakIds = nextFullBreakIds,
            SolidWallNearby = configuration.Wall,
            DifficultyCap = configuration.Cap,
            UnlockedBuckets = configuration.Unlocked,
            Recency = day.Recency,
            Seed = seed,
        };
        var micro = new StrengthMicroBuilder(Library).Build(context);
        Outcome_.MicroBreaks += 1;
        Outcome_.Add(checker.Check(micro, context), () => string.Join(" · ", micro.MovementIds));
        Serve(micro.MovementIds, day);
        lastMicro = new HashSet<string>(micro.MovementIds);
    }

    /// <summary>
    /// Records a strength break as skipped, or as completed and served, the way the coordinator does
    /// (TST-28). A break skipped from the overlay was put on screen, so its moves count as served
    /// today though none was done; each part done is a completion, so the repeated set of X · Y · X
    /// counts twice towards recency (TST-2); and the regions the day worked are read from every
    /// completion that is not an END stretch, the warm-up's included.
    /// </summary>
    private void Complete(StrengthBreak strengthBreak, IReadOnlyList<StrengthSetSlot> setOrder, bool skipped, DateTimeOffset at, Day day)
    {
        var kind = strengthBreak.Letter.BreakKind();
        if (skipped)
        {
            records.Add(StrengthTestSupport.Record(at, kind, BreakResult.Skipped));
            day.Served.UnionWith(strengthBreak.MovementIds);
            return;
        }
        Outcome_.StrengthBreaks += 1;
        records.Add(StrengthTestSupport.Record(at, kind));
        plans.RecordCompleted(strengthBreak.Letter, setOrder, strengthBreak.Sets.Select(set => set.Movement.Bucket).ToList());
        day.Worked.UnionWith(strengthBreak.WorkedRegions);
        day.Worked.UnionWith(strengthBreak.WarmUp.Movement.Regions);
        var parts = new[] { strengthBreak.WarmUp.Movement.Id }
            .Concat(strengthBreak.Sets.Select(set => set.Movement.Id))
            .Append(strengthBreak.CoolDown.Movement.Id)
            .ToList();
        Serve(parts, day);
    }

    private Full BuildFull(NextFullBreak plan, ulong seed, Day day)
    {
        var context = new StrengthContext
        {
            UsedStrengthIdsToday = Widened(day.Served),
            Equipment = configuration.Equipment,
            SolidWallNearby = configuration.Wall,
            DifficultyCap = configuration.Cap,
            UnlockedBuckets = configuration.Unlocked,
            Focus = focus,
            Recency = day.Recency,
            Seed = seed,
        };
        if (plan is NextFullBreak.Strength strength)
        {
            return new Full(context, Strength: new StrengthBreakBuilder(Library).Build(strength.Letter, strength.SetOrder, context));
        }
        return new Full(context, EndRange: new EndRangeBreakBuilder(Library).Build(context, new HashSet<Region>(day.Worked)));
    }

    private IReadOnlySet<string> Widened(IEnumerable<string> served) => usage.UsedToday([], served).StrengthIds;

    private void Serve(IEnumerable<string> ids, Day day)
    {
        if (!servedByDay.TryGetValue(day.Index, out var counts))
        {
            counts = new Dictionary<string, int>(StringComparer.Ordinal);
            servedByDay[day.Index] = counts;
        }
        foreach (var id in ids)
        {
            day.Served.Add(id);
            counts[id] = counts.GetValueOrDefault(id) + 1;
        }
    }

    /// <summary>Recency scores as the app keeps them: each serving in the last three days, most for yesterday.</summary>
    private Dictionary<string, double> RecencyBefore(int day)
    {
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        for (var back = 1; back <= Recency.HorizonDays; back++)
        {
            if (!servedByDay.TryGetValue(day - back, out var counts))
            {
                continue;
            }
            foreach (var (id, count) in counts)
            {
                scores[id] = scores.GetValueOrDefault(id) + count * Recency.Weight(back);
            }
        }
        return scores;
    }
}
