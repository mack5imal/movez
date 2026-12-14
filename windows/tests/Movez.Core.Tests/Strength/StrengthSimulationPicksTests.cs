using System.Globalization;
using System.Text.Json;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Strength;

/// <summary>
/// Holds <c>scripts/simulate_strength.py</c>, and so the Mac app, to the port: the script writes,
/// for four days of every configuration it simulates, each break's explicit context and the moves
/// it drew, and this rebuilds every one with the C# planner and builders. The plan, the moves in
/// order and the rules let go must all be the same.
/// </summary>
/// <remarks>
/// The fixture is read from <c>Tests/movezTests/Fixtures/strength-simulation-picks.json</c>, where
/// the Mac app keeps it, and never written from here: when the two disagree, the port is wrong.
/// </remarks>
[Trait("Category", "Fixture")]
public sealed class StrengthSimulationPicksTests
{
    private sealed record Configuration(
        string Name, IReadOnlyList<string> Equipment, bool Wall, int Cap, IReadOnlyList<string> Unlocked,
        string Focus, IReadOnlyList<Day> Days);

    private sealed record Day(int Index, int PerDay, IReadOnlyDictionary<string, double> Recency, IReadOnlyList<Event> Events);

    private sealed record Event(
        string Kind, string Seed, IReadOnlyList<string> Used, IReadOnlyList<string> Ids, IReadOnlyList<string> Relaxed,
        IReadOnlyList<string>? LastMicro, IReadOnlyList<string>? NextFull, string? Plan, IReadOnlyList<string>? Avoiding,
        bool? Skipped);

    public static string FixturePath => Path.Combine(
        RoutineTestSupport.RepoRoot, "Tests", "movezTests", "Fixtures", "strength-simulation-picks.json");

    private static StrengthLibrary Library => StrengthTestSupport.Library;

    [Fact]
    public void testTheSimulationDrawsWhatTheAppDraws()
    {
        var configurations = ReadFixture();
        Assert.True(configurations.Count >= 20);
        var compared = 0;
        var arms = 0;
        var failures = new List<string>();
        foreach (var configuration in configurations)
        {
            var mismatches = new List<string>();
            compared += Replay(configuration, mismatches, ref arms);
            if (mismatches.Count > 0)
            {
                failures.Add($"{configuration.Name}: {string.Join("\n  ", mismatches.Take(5))}");
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} configurations differ:\n{string.Join("\n", failures)}");
        Assert.True(compared > 500);
        Assert.True(arms > 0, "the fixture reaches the arm break");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"strength: {compared} picks compared"));
    }

    /// <summary>
    /// Replays one configuration's days in order, writing a record for each full break the way the
    /// script counts it, so the planner reads the same history. Returns the breaks compared.
    /// </summary>
    private static int Replay(Configuration configuration, List<string> mismatches, ref int arms)
    {
        var equipment = new HashSet<StrengthEquipment>(configuration.Equipment.Select(raw =>
            RawValues.From<StrengthEquipment>(raw) ?? throw new InvalidOperationException($"unknown equipment {raw}")));
        var unlocked = new HashSet<StrengthBucket>(configuration.Unlocked.Select(raw =>
            RawValues.From<StrengthBucket>(raw) ?? throw new InvalidOperationException($"unknown bucket {raw}")));
        var focus = RawValues.From<StrengthFocus>(configuration.Focus)
            ?? throw new InvalidOperationException($"unknown focus {configuration.Focus}");
        var records = new List<BreakRecord>();
        var compared = 0;
        foreach (var day in configuration.Days)
        {
            var date = StrengthTestSupport.Day(day.Index);
            var slot = 0;
            foreach (var @event in day.Events)
            {
                var seed = ulong.Parse(@event.Seed, NumberStyles.None, CultureInfo.InvariantCulture);
                var label = string.Create(CultureInfo.InvariantCulture, $"day {day.Index} {@event.Kind} {compared}");
                compared += 1;
                if (@event.Kind == "micro")
                {
                    var micro = MicroBreak(@event, seed, day, configuration, unlocked);
                    Compare(label, micro.MovementIds, micro.Relaxed, @event, mismatches);
                    continue;
                }

                var at = date.AddSeconds(slot * 3600.0);
                slot += 1;
                var plan = new StrengthDayPlanner().Next(
                    records, day.PerDay, focus, StrengthDayPlanner.ArmBreakPossible(equipment), at);
                if (Code(plan) != @event.Plan)
                {
                    mismatches.Add($"{label}: plan {Code(plan)} ≠ {@event.Plan ?? ""}");
                }

                var context = new StrengthContext
                {
                    UsedStrengthIdsToday = new HashSet<string>(@event.Used),
                    Equipment = equipment,
                    SolidWallNearby = configuration.Wall,
                    DifficultyCap = configuration.Cap,
                    UnlockedBuckets = unlocked,
                    Focus = focus,
                    Recency = day.Recency,
                    Seed = seed,
                };
                if (plan is NextFullBreak.Strength strength)
                {
                    if (strength.SetOrder.Any(setSlot => setSlot.IsArm))
                    {
                        arms += 1;
                    }
                    var built = new StrengthBreakBuilder(Library).Build(strength.Letter, strength.SetOrder, context);
                    var ids = new[] { built.WarmUp.Movement.Id }
                        .Concat(built.Sets.Select(set => set.Movement.Id))
                        .Append(built.CoolDown.Movement.Id)
                        .ToList();
                    Compare(label, ids, built.Relaxed, @event, mismatches);
                    var outcome = @event.Skipped == true ? BreakResult.Skipped : BreakResult.Done;
                    records.Add(StrengthTestSupport.Record(at, strength.Letter.BreakKind(), outcome));
                }
                else
                {
                    var avoiding = new HashSet<Region>((@event.Avoiding ?? []).Select(raw =>
                        RawValues.From<Region>(raw) ?? throw new InvalidOperationException($"unknown region {raw}")));
                    var built = new EndRangeBreakBuilder(Library).Build(context, avoiding);
                    Compare(label, built.MovementIds, built.Relaxed, @event, mismatches);
                    records.Add(StrengthTestSupport.Record(at, BreakKind.EndRange));
                }
            }
        }
        return compared;
    }

    private static StrengthMicroBreak MicroBreak(
        Event @event, ulong seed, Day day, Configuration configuration, IReadOnlySet<StrengthBucket> unlocked)
    {
        var context = new StrengthMicroContext
        {
            UsedStrengthIdsToday = new HashSet<string>(@event.Used),
            LastMicroMovementIds = new HashSet<string>(@event.LastMicro ?? []),
            NextFullBreakIds = new HashSet<string>(@event.NextFull ?? []),
            SolidWallNearby = configuration.Wall,
            DifficultyCap = configuration.Cap,
            UnlockedBuckets = unlocked,
            Recency = day.Recency,
            Seed = seed,
        };
        return new StrengthMicroBuilder(Library).Build(context);
    }

    private static void Compare(
        string label, IReadOnlyList<string> ids, IEnumerable<StrengthRelaxation> relaxed, Event @event, List<string> mismatches)
    {
        if (!ids.SequenceEqual(@event.Ids))
        {
            mismatches.Add($"{label}: drew {StrengthTestSupport.Show(ids)}, the script {StrengthTestSupport.Show(@event.Ids)}");
        }
        var codes = relaxed.Select(Code).ToList();
        if (!codes.SequenceEqual(@event.Relaxed))
        {
            mismatches.Add($"{label}: let go {StrengthTestSupport.Show(codes)}, the script {StrengthTestSupport.Show(@event.Relaxed)}");
        }
    }

    /// <summary>A plan as the script writes it: "endRange", or the letter and the set order.</summary>
    public static string Code(NextFullBreak plan) => plan is NextFullBreak.Strength strength
        ? string.Join(" ", new[] { strength.Letter.RawValue() }.Concat(strength.SetOrder.Select(slot => slot.Code)))
        : "endRange";

    /// <summary>A relaxation as the script writes it: "set2:breakLimits".</summary>
    public static string Code(StrengthRelaxation relaxation) => relaxation.Code;

    /// <summary>Decodes the fixture strictly, as Swift's <c>JSONDecoder</c> decodes <c>Fixture</c>.</summary>
    private static List<Configuration> ReadFixture()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(FixturePath));
        static List<string> Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString()!).ToList();
        static List<string>? OptionalStrings(JsonElement parent, string key) =>
            parent.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null ? Strings(value) : null;
        static string? OptionalString(JsonElement parent, string key) =>
            parent.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;

        return document.RootElement.GetProperty("configurations").EnumerateArray().Select(configuration => new Configuration(
            configuration.GetProperty("name").GetString()!,
            Strings(configuration.GetProperty("equipment")),
            configuration.GetProperty("wall").GetBoolean(),
            configuration.GetProperty("cap").GetInt32(),
            Strings(configuration.GetProperty("unlocked")),
            configuration.GetProperty("focus").GetString()!,
            configuration.GetProperty("days").EnumerateArray().Select(day => new Day(
                day.GetProperty("day").GetInt32(),
                day.GetProperty("perDay").GetInt32(),
                day.GetProperty("recency").EnumerateObject().ToDictionary(
                    entry => entry.Name, entry => entry.Value.GetDouble(), StringComparer.Ordinal),
                day.GetProperty("events").EnumerateArray().Select(@event => new Event(
                    @event.GetProperty("kind").GetString()!,
                    @event.GetProperty("seed").GetString()!,
                    Strings(@event.GetProperty("used")),
                    Strings(@event.GetProperty("ids")),
                    Strings(@event.GetProperty("relaxed")),
                    OptionalStrings(@event, "lastMicro"),
                    OptionalStrings(@event, "nextFull"),
                    OptionalString(@event, "plan"),
                    OptionalStrings(@event, "avoiding"),
                    @event.TryGetProperty("skipped", out var skipped) && skipped.ValueKind != JsonValueKind.Null
                        ? skipped.GetBoolean()
                        : null)).ToList())).ToList())).ToList();
    }
}
