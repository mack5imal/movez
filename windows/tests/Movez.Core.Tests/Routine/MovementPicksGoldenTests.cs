using System.Globalization;
using System.Text.Json;
using Movez.Core.Library;
using Movez.Core.Routine;
using Xunit.Abstractions;

namespace Movez.Core.Tests.Routine;

/// <summary>
/// Pins Movement mode's picks to the Mac app's: a fixed list of full-break and micro-break contexts,
/// and the ids the Swift builders served for each of them, read from
/// <c>Tests/movezTests/Fixtures/movement-picks-golden.json</c> where the Mac tests keep it.
/// </summary>
/// <remarks>
/// The fixture is recorded only by the Mac app and never from here: when the two disagree, the port
/// is wrong. Every context is built exactly as Swift's <c>GoldenContexts</c> builds it, from the
/// bundled library, so the comparison is id by id and in order.
/// </remarks>
[Trait("Category", "Fixture")]
public sealed class MovementPicksGoldenTests(ITestOutputHelper output)
{
    public sealed record Entry(string Label, IReadOnlyList<string> Ids);

    public sealed record Golden(IReadOnlyList<Entry> Full, IReadOnlyList<Entry> Micro);

    /// <summary>The Mac app's fixture, found from the repository root rather than copied.</summary>
    public static string FixturePath => Path.Combine(
        RoutineTestSupport.RepoRoot, "Tests", "movezTests", "Fixtures", "movement-picks-golden.json");

    [Fact]
    public void testMovementModePicksMatchTheRecordedFixture()
    {
        CompareWithTheFixture(null);
    }

    /// <summary>
    /// The same comparison with the thread's culture set to one with a non-Gregorian default calendar
    /// (Thai Buddhist) and one with a comma decimal separator and its own collation (German): nothing
    /// in building a routine may depend on the PC's culture.
    /// </summary>
    [Theory]
    [InlineData("th-TH")]
    [InlineData("de-DE")]
    public void testMovementModePicksMatchTheRecordedFixtureUnderOtherCultures(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        var savedUI = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            CompareWithTheFixture(culture);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
            CultureInfo.CurrentUICulture = savedUI;
        }
    }

    /// <summary>
    /// The contexts that are expected to reach a fallback really do: otherwise the fixture would not
    /// be pinning the fallback at all.
    /// </summary>
    [Fact]
    public void testTheFallbackContextsLeaveASlotWithNothingEligible()
    {
        var contexts = new GoldenContexts(RoutineTestSupport.Library);
        var builder = RoutineTestSupport.Builder;
        var fallback = contexts.FullContexts().Where(entry => entry.Label.StartsWith("used-all-but-cir", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(fallback);
        foreach (var (_, context) in fallback)
        {
            var pool = builder.Candidates(context);
            Assert.True(pool.All(movement => movement.Bucket == Bucket.Cir), "only circulation should be left before the fallback");
        }
    }

    private void CompareWithTheFixture(string? culture)
    {
        var current = new GoldenContexts(RoutineTestSupport.Library).Build();
        Assert.True(current.Full.Count >= 300);
        Assert.True(current.Micro.Count >= 300);

        var recorded = ReadFixture();
        var failures = new List<string>();
        Compare(recorded.Full, current.Full, "full", failures);
        Compare(recorded.Micro, current.Micro, "micro", failures);
        Assert.True(failures.Count == 0, $"{failures.Count} mismatches:\n{string.Join("\n", failures.Take(10))}");

        var suffix = culture is null ? "" : $" under {culture}";
        var line = string.Create(CultureInfo.InvariantCulture,
            $"golden: {recorded.Full.Count} full, {recorded.Micro.Count} micro contexts compared{suffix}");
        output.WriteLine(line);
        Console.WriteLine(line);
    }

    /// <summary>Decodes the fixture strictly, as Swift's <c>JSONDecoder</c> decodes <c>Golden</c>.</summary>
    private static Golden ReadFixture()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(FixturePath));
        static List<Entry> Entries(JsonElement array) =>
            array.EnumerateArray()
                .Select(entry => new Entry(
                    entry.GetProperty("label").GetString()!,
                    entry.GetProperty("ids").EnumerateArray().Select(id => id.GetString()!).ToList()))
                .ToList();
        var root = document.RootElement;
        return new Golden(Entries(root.GetProperty("full")), Entries(root.GetProperty("micro")));
    }

    private static void Compare(IReadOnlyList<Entry> recorded, IReadOnlyList<Entry> current, string kind, List<string> failures)
    {
        if (recorded.Count != current.Count)
        {
            failures.Add($"{kind}: the number of contexts changed ({recorded.Count} recorded, {current.Count} now)");
        }
        for (var index = 0; index < Math.Min(recorded.Count, current.Count); index++)
        {
            var (before, now) = (recorded[index], current[index]);
            if (before.Label != now.Label)
            {
                failures.Add($"{kind}[{index}]: the context list changed ({before.Label} recorded, {now.Label} now)");
            }
            if (!before.Ids.SequenceEqual(now.Ids))
            {
                failures.Add($"{kind}[{index}] {before.Label}: Movement mode served different movements "
                    + $"([{string.Join(", ", before.Ids)}] recorded, [{string.Join(", ", now.Ids)}] now)");
            }
        }
    }
}

/// <summary>
/// The fixed list of contexts, Swift's <c>GoldenContexts</c>. Each configuration is replayed across
/// the same seeds, so a change to one rule shows up across many draws rather than in a single lucky
/// one.
/// </summary>
internal sealed class GoldenContexts
{
    public const int FullSeedCount = 20;
    public const int MicroSeedCount = 24;
    public const string Day = "2026-09-07";

    private readonly MovementLibrary library;
    private readonly List<string> sortedIds;

    public GoldenContexts(MovementLibrary library)
    {
        this.library = library;
        // Swift sorts strings by their Unicode scalars, which for these ASCII ids is ordinal order,
        // never the culture's collation.
        sortedIds = library.Movements.Select(movement => movement.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
    }

    public MovementPicksGoldenTests.Golden Build()
    {
        var builder = RoutineTestSupport.Builder;
        var microBuilder = RoutineTestSupport.MicroBuilder;
        return new MovementPicksGoldenTests.Golden(
            FullContexts().Select(entry => new MovementPicksGoldenTests.Entry(entry.Label, builder.Build(entry.Context).MovementIds)).ToList(),
            MicroContexts().Select(entry => new MovementPicksGoldenTests.Entry(entry.Label, microBuilder.Build(entry.Context).MovementIds)).ToList());
    }

    // MARK: - Derived from the library

    private HashSet<string> Diff3Ids => new(library.Movements.Where(movement => movement.Difficulty >= 3).Select(movement => movement.Id));

    /// <summary>Every fifth movement, a spread across every bucket.</summary>
    private HashSet<string> EveryFifth => new(sortedIds.Where((_, offset) => offset % 5 == 0));

    /// <summary>One member of each of the first few families, so its siblings are ruled out for the day.</summary>
    private HashSet<string> FamilyMembers
    {
        get
        {
            var grouped = library.Movements.Where(movement => movement.Family is not null)
                .GroupBy(movement => movement.FamilyKey, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
            var keys = grouped.Keys.OrderBy(key => key, StringComparer.Ordinal).Take(4);
            return new HashSet<string>(keys.Select(key =>
                grouped[key].Select(movement => movement.Id).OrderBy(id => id, StringComparer.Ordinal).First()));
        }
    }

    /// <summary>
    /// Everything but circulation: the working blocks and the closer have no family left today, so
    /// each has to take a repeat.
    /// </summary>
    private HashSet<string> AllButCirculation => new(library.Movements.Where(movement => movement.Bucket != Bucket.Cir).Select(movement => movement.Id));

    private HashSet<string> AllIds => new(sortedIds);

    /// <summary>A spread of recency scores over the first forty ids, so the weighting has something to do.</summary>
    private Dictionary<string, double> RecencyMap
    {
        get
        {
            var map = new Dictionary<string, double>();
            foreach (var (id, offset) in sortedIds.Take(40).Select((id, offset) => (id, offset)))
            {
                map[id] = (double)(offset % 7 + 1) * 0.5;
            }
            return map;
        }
    }

    // MARK: - Full breaks

    public List<(string Label, RoutineContext Context)> FullContexts()
    {
        var configs = new List<(string, Action<RoutineContext>)> { ("base", _ => { }) };
        foreach (var item in EquipmentExtensions.AllCases)
        {
            configs.Add(($"equipment-{item.RawValue()}", context => context.Equipment = new HashSet<Equipment> { item }));
        }
        configs.Add(("equipment-all", context => context.Equipment = new HashSet<Equipment>(EquipmentExtensions.AllCases)));
        foreach (var requirement in RequirementExtensions.AllCases)
        {
            configs.Add(($"unavailable-{requirement.RawValue()}", context => context.Unavailable = new HashSet<Requirement> { requirement }));
        }
        configs.Add(("unavailable-all", context => context.Unavailable = new HashSet<Requirement>(RequirementExtensions.AllCases)));
        foreach (var focus in FocusExtensions.AllCases.Where(focus => focus != Focus.None))
        {
            configs.Add(($"focus-{focus.RawValue()}", context => context.Focus = focus));
        }
        var diff3 = Diff3Ids;
        configs.AddRange([
            ("cap-1", context => context.DifficultyCap = 1),
            ("cap-3-locked", context => context.DifficultyCap = 3),
            ("cap-3-unlocked", context =>
            {
                context.DifficultyCap = 3;
                context.UnlockedDiff3 = diff3;
            }),
        ]);
        var (fifth, members, allButCir, all, recency) = (EveryFifth, FamilyMembers, AllButCirculation, AllIds, RecencyMap);
        configs.AddRange([
            ("excluded-every-fifth", context => context.Excluded = fifth),
            ("used-family-member", context => context.UsedMovementIdsToday = members),
            ("used-all-but-cir", context => context.UsedMovementIdsToday = allButCir),
            ("used-all", context => context.UsedMovementIdsToday = all),
            ("used-all-excluded-all", context =>
            {
                context.UsedMovementIdsToday = all;
                context.Excluded = all;
            }),
            ("recency", context => context.Recency = recency),
            ("last-strength-regions", context => context.UsedStrRegionsLastBreak = new HashSet<Region> { Region.Glute, Region.Hip, Region.Quad }),
            ("mixed", context =>
            {
                context.Focus = Focus.MoreHips;
                context.DifficultyCap = 3;
                context.UnlockedDiff3 = diff3;
                context.Equipment = new HashSet<Equipment> { Equipment.Band };
                context.Unavailable = new HashSet<Requirement> { Requirement.Floor };
                context.Excluded = fifth;
                context.UsedMovementIdsToday = members;
                context.Recency = recency;
            }),
        ]);

        var result = new List<(string Label, RoutineContext Context)>();
        foreach (var (name, configure) in configs)
        {
            for (var index = 0; index < FullSeedCount; index++)
            {
                var context = new RoutineContext { Seed = SplitMix64.Seed(Day, index) };
                configure(context);
                result.Add((string.Create(CultureInfo.InvariantCulture, $"{name}#{index}"), context));
            }
        }
        return result;
    }

    // MARK: - Micro-breaks

    public List<(string Label, MicroContext Context)> MicroContexts()
    {
        var configs = new List<(string, Action<MicroContext>)> { ("base", _ => { }) };
        foreach (var requirement in RequirementExtensions.AllCases)
        {
            configs.Add(($"unavailable-{requirement.RawValue()}", context => context.Unavailable = new HashSet<Requirement> { requirement }));
        }
        configs.Add(("unavailable-all", context => context.Unavailable = new HashSet<Requirement>(RequirementExtensions.AllCases)));
        // A micro-break takes no equipment whatever the user owns, so the context has no equipment
        // to set and this draws what "base" draws. The label stays: the fixture is never re-recorded.
        configs.Add(("equipment-all", _ => { }));
        var (fifth, members, all, recency) = (EveryFifth, FamilyMembers, AllIds, RecencyMap);
        var micro = library.MicroEligible.Select(movement => movement.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
        var almostAll = new HashSet<string>(micro.Take(micro.Count - 2));
        var lastMicro = new HashSet<string>(micro.Take(2));
        var nextFull = new HashSet<string>(micro.Skip(2).Take(5));
        configs.AddRange([
            ("excluded-every-fifth", context => context.Excluded = fifth),
            ("used-family-member", context => context.UsedMovementIdsToday = members),
            ("used-almost-all", context => context.UsedMovementIdsToday = almostAll),
            ("used-all", context => context.UsedMovementIdsToday = all),
            ("last-micro", context => context.LastMicroMovementIds = lastMicro),
            ("next-full", context => context.NextFullRoutineIds = nextFull),
            ("recency", context => context.Recency = recency),
            ("mixed", context =>
            {
                context.Unavailable = new HashSet<Requirement> { Requirement.Wall };
                context.Excluded = fifth;
                context.UsedMovementIdsToday = members;
                context.LastMicroMovementIds = lastMicro;
                context.NextFullRoutineIds = nextFull;
                context.Recency = recency;
            }),
        ]);

        var result = new List<(string Label, MicroContext Context)>();
        foreach (var (name, configure) in configs)
        {
            for (var index = 0; index < MicroSeedCount; index++)
            {
                var context = new MicroContext { Seed = SplitMix64.Seed(Day, 1_000 + index) };
                configure(context);
                result.Add((string.Create(CultureInfo.InvariantCulture, $"{name}#{index}"), context));
            }
        }
        return result;
    }
}
