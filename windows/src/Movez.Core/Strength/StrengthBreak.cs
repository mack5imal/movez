using System.Globalization;
using System.Text.RegularExpressions;
using Movez.Core.Library;
using Movez.Core.Routine;

namespace Movez.Core.Strength;

/// <summary>Every length a strength break is timed with, in one place so that they can be tuned together.</summary>
/// <remarks>
/// These are judgement rather than research findings (<c>research/session-structure.md
/// §Implications</c>): alternating patterns with a short rest keeps a set's muscles fresh for its
/// next set without stretching a desk break past what fits between meetings.
/// </remarks>
public static class StrengthTiming
{
    /// <summary>One rep of the rep meter: 1.5 s up and 1.5 s down (S25).</summary>
    public const int RepPaceSeconds = 3;

    /// <summary>The grace after the meter stops, so the last rep is never cut off by the clock.</summary>
    public const int SetGraceSeconds = 5;

    /// <summary>The switch-sides cue between the two halves of a per-side set.</summary>
    public const int SwitchSidesSeconds = 3;

    /// <summary>
    /// The rest between working sets. Its last five seconds are the next set's lead-in, so the sets
    /// after the first have no lead-in of their own.
    /// </summary>
    public const int RestSeconds = 45;

    public const int WarmUpSeconds = 30;
    public const int CoolDownSeconds = 30;

    /// <summary>The moment to read what is coming before the clock starts, as in movement mode.</summary>
    public const int LeadInSeconds = 5;

    /// <summary>An end-range break block, thirty seconds a side on a per-side move.</summary>
    public const int EndRangeBlockSeconds = 60;

    /// <summary>Half a strength micro-break: one two-sided move, or one side of a per-side move.</summary>
    public const int MicroHalfSeconds = 30;

    /// <summary>
    /// The smallest rep targets the library's working doses use (S4): ten for a two-sided or
    /// alternating dose, eight a side for a per-side one. A rep dose below them is one of the slow
    /// multi-part moves the library kept short on purpose, which run on their own
    /// <c>block_seconds</c> with no meter, because three seconds a rep would rush them.
    /// </summary>
    public const int TwoSidedRepFloor = 10;

    public const int PerSideRepFloor = 8;
}

/// <summary>A strength-library dose, read for its numbers.</summary>
/// <remarks>
/// The library's text is kept as written for display; the numbers are only what the timer and the
/// rep meter need. A dose the meter cannot count (a time, a hold, "5 of each") has no reps.
/// </remarks>
public sealed record StrengthDose
{
    public string Text { get; }

    /// <summary>
    /// Reps the meter counts, a side for a per-side dose, or null when the set has no meter. Whether
    /// a set runs per side is the movement's <c>per_side</c>, not the dose's wording.
    /// </summary>
    public int? Reps { get; }

    /// <summary>The pause at the top of each rep, for doses such as "12 reps, alternating, 2 s hold".</summary>
    public int? HoldSeconds { get; }

    public StrengthDose(string text)
    {
        Text = text;
        // Swift's `split(separator:)` drops empty pieces, and `.whitespaces` trims spaces and tabs
        // but not line breaks.
        var parts = text.Split(',')
            .Where(part => part.Length > 0)
            .Select(part => part.Trim(' ', '\t'))
            .ToList();
        var head = parts.Count > 0 ? parts[0] : "";
        int? hold = null;
        foreach (var part in parts.Skip(1))
        {
            if (Number(part, " s hold") is { } found)
            {
                hold = found;
                break;
            }
        }

        int? reps = null;
        if (Number(head, " reps") is { } count)
        {
            reps = count >= StrengthTiming.TwoSidedRepFloor ? count : null;
        }
        else if (Number(head, "/side") is { } perSide)
        {
            reps = perSide >= StrengthTiming.PerSideRepFloor ? perSide : null;
        }
        Reps = reps;
        HoldSeconds = reps is null ? null : hold;
    }

    /// <summary>
    /// The whole number in front of <paramref name="suffix"/>, or null when the text is anything
    /// else ("25 s/side" is a time, not a rep count). Parsed as Swift's <c>Int(_:)</c> parses: an
    /// optional sign and ASCII digits, nothing else.
    /// </summary>
    private static int? Number(string text, string suffix)
    {
        if (!text.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }
        var digits = text[..^suffix.Length];
        return int.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}

/// <summary>
/// One strength move with the seconds it is given: a warm-up, a cool-down, an end-range block or
/// half a micro-break.
/// </summary>
public sealed partial record StrengthBlock(StrengthMovement Movement, int Seconds)
{
    public string Id => Movement.Id;

    public bool PerSide => Movement.PerSide;

    /// <summary>Seconds given to each side of a per-side move.</summary>
    public int SecondsPerSide => PerSide ? Seconds / 2 : Seconds;

    /// <summary>
    /// The dose a block shows. A block's length is set by its builder (the 30 s cool-down, the
    /// minute of an end-range block or a lone micro-break move), not by the library, so a dose that
    /// is only a time ("25 s/side", "30 s") is shown as the time the block runs; otherwise the card
    /// would read "25 s each side" over a disc that switches sides at 15 s. A rep dose, or a time
    /// with reps in it ("6 × 4 s"), is shown as the library writes it.
    /// </summary>
    public string ShownDose
    {
        get
        {
            if (!IsTimeOnly(Movement.Dose))
            {
                return Movement.Dose;
            }
            return PerSide
                ? string.Create(CultureInfo.InvariantCulture, $"{SecondsPerSide} s/side")
                : string.Create(CultureInfo.InvariantCulture, $"{Seconds} s");
        }
    }

    /// <summary>"30 s" or "25 s/side", and nothing else.</summary>
    private static bool IsTimeOnly(string dose) => TimeOnlyDose().IsMatch(dose);

    [GeneratedRegex(@"^\d+ s(/side)?$", RegexOptions.CultureInvariant)]
    private static partial Regex TimeOnlyDose();
}

/// <summary>One working set of a strength break.</summary>
public sealed record StrengthSet
{
    public StrengthMovement Movement { get; }

    /// <summary>The set's place in the break, 1 to 3: "Set 2 of 3".</summary>
    public int SetNumber { get; }

    /// <summary>The library's dose text, unchanged.</summary>
    public string Dose { get; }

    /// <summary>Reps the meter counts (a side, on a per-side set), or null for a set with no meter.</summary>
    public int? Reps { get; }

    public bool PerSide { get; }

    public int? HoldSeconds { get; }

    public int PlannedSeconds { get; }

    public StrengthSet(StrengthMovement movement, int setNumber)
    {
        var parsed = new StrengthDose(movement.Dose);
        Movement = movement;
        SetNumber = setNumber;
        Dose = movement.Dose;
        Reps = parsed.Reps;
        PerSide = movement.PerSide;
        HoldSeconds = parsed.HoldSeconds;
        PlannedSeconds = PlannedSecondsFor(parsed, movement);
    }

    /// <summary>True when the set is counted rep by rep rather than run on the movement's own length.</summary>
    public bool HasMeter => Reps is not null;

    /// <summary>
    /// Reps × (3 s + any hold) + the 5 s grace, both sides and the switch cue for a per-side set;
    /// a set with no meter runs for the movement's own <c>block_seconds</c>.
    /// </summary>
    public static int PlannedSecondsFor(StrengthDose dose, StrengthMovement movement)
    {
        if (dose.Reps is not { } reps)
        {
            return movement.BlockSeconds;
        }
        var perRep = StrengthTiming.RepPaceSeconds + (dose.HoldSeconds ?? 0);
        var sides = movement.PerSide ? 2 : 1;
        var switchCue = movement.PerSide ? StrengthTiming.SwitchSidesSeconds : 0;
        return reps * perRep * sides + switchCue + StrengthTiming.SetGraceSeconds;
    }
}

/// <summary>Swift's <c>StrengthRelaxation.Slot</c>: where in a break a rule was let go.</summary>
/// <remarks>
/// A top-level type because C# cannot nest a type named <c>Slot</c> beside the property of that
/// name. A Swift enum with associated values, so a kind and the set or block number, which is 0
/// for the warm-up and the cool-down.
/// </remarks>
public readonly record struct StrengthRelaxationSlot
{
    public enum SlotKind
    {
        WarmUp,
        Set,
        CoolDown,
        Block,
    }

    public SlotKind Kind { get; }

    public int Number { get; }

    private StrengthRelaxationSlot(SlotKind kind, int number)
    {
        Kind = kind;
        Number = number;
    }

    public static StrengthRelaxationSlot WarmUp => new(SlotKind.WarmUp, 0);

    public static StrengthRelaxationSlot CoolDown => new(SlotKind.CoolDown, 0);

    public static StrengthRelaxationSlot Set(int number) => new(SlotKind.Set, number);

    public static StrengthRelaxationSlot Block(int number) => new(SlotKind.Block, number);

    /// <summary>The slot as the simulation script writes it: "warmUp", "set2", "coolDown", "block1".</summary>
    public string Code => Kind switch
    {
        SlotKind.WarmUp => "warmUp",
        SlotKind.Set => string.Create(CultureInfo.InvariantCulture, $"set{Number}"),
        SlotKind.CoolDown => "coolDown",
        SlotKind.Block => string.Create(CultureInfo.InvariantCulture, $"block{Number}"),
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
    };

    public override string ToString() => Code;
}

/// <summary>Swift's <c>StrengthRelaxation.Rule</c>: the rungs, in the order each builder lets them go.</summary>
public enum StrengthRelaxationRule
{
    /// <summary>At most one per-side, one floor and one grip working move.</summary>
    [RawValue("breakLimits")] BreakLimits,

    /// <summary>Bodyweight, non-floor, difficulty 1, two-sided.</summary>
    [RawValue("warmUpShape")] WarmUpShape,

    /// <summary>A cool-down that stretches a region the sets worked.</summary>
    [RawValue("coolDownRegion")] CoolDownRegion,

    /// <summary>Nothing served today in either mode.</summary>
    [RawValue("servedToday")] ServedToday,

    /// <summary>With any kit selected, a working set is a vigorous move.</summary>
    [RawValue("vigorous")] Vigorous,

    /// <summary>An arm break's third set is a different move from its first two.</summary>
    [RawValue("armAlternate")] ArmAlternate,

    /// <summary>No region shared with the previous micro-break.</summary>
    [RawValue("previousMicroRegion")] PreviousMicroRegion,

    [RawValue("excluded")] Excluded,

    /// <summary>The difficulty cap and the difficulty-3 unlock.</summary>
    [RawValue("difficulty")] Difficulty,

    /// <summary>Anything in the slot's pattern the user can physically do.</summary>
    [RawValue("anything")] Anything,

    /// <summary>A two-sided micro move with no same-posture partner runs the whole minute alone.</summary>
    [RawValue("microShape")] MicroShape,
}

public static class StrengthRelaxationRuleExtensions
{
    public static string RawValue(this StrengthRelaxationRule rule) => RawValues.Of(rule);
}

/// <summary>
/// Which rule a builder had to let go of to fill a slot, recorded so that the simulation can report
/// how often a context runs a pool dry rather than hiding it.
/// </summary>
public readonly record struct StrengthRelaxation(StrengthRelaxationSlot Slot, StrengthRelaxationRule Rule)
{
    /// <summary>A relaxation as the simulation script writes it: "set2:breakLimits".</summary>
    public string Code => $"{Slot.Code}:{Rule.RawValue()}";

    public override string ToString() => Code;
}

/// <summary>One strength break: a warm-up, three working sets and a cool-down (S6).</summary>
public sealed record StrengthBreak(
    Guid Id,
    StrengthDayLetter Letter,
    StrengthBlock WarmUp,
    ValueList<StrengthSet> Sets,
    StrengthBlock CoolDown,
    ValueList<StrengthRelaxation> Relaxed)
{
    /// <summary>
    /// A lead-in before the warm-up and before the first set, the warm-up, the sets, a rest between
    /// each pair of sets and the cool-down. Later sets and the cool-down take their lead-in out of
    /// the rest or run straight on, so they add nothing of their own.
    /// </summary>
    public int PlannedSeconds =>
        StrengthTiming.LeadInSeconds + WarmUp.Seconds
        + StrengthTiming.LeadInSeconds + Sets.Aggregate(0, (total, set) => total + set.PlannedSeconds)
        + StrengthTiming.RestSeconds * Math.Max(0, Sets.Count - 1)
        + CoolDown.Seconds;

    /// <summary>Each move once, in the order served; the repeated pattern's move appears once.</summary>
    public IReadOnlyList<string> MovementIds
    {
        get
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ids = new[] { WarmUp.Movement.Id }
                .Concat(Sets.Select(set => set.Movement.Id))
                .Append(CoolDown.Movement.Id);
            return ids.Where(seen.Add).ToList();
        }
    }

    /// <summary>
    /// The regions the working sets loaded, which the cool-down stretches and the day's end-range
    /// breaks leave alone.
    /// </summary>
    public IReadOnlySet<Region> WorkedRegions => WorkedRegionsOf(Sets.Select(set => set.Movement));

    /// <summary>
    /// The regions these working moves load: the one definition the builder draws the cool-down by
    /// and a built break reports.
    /// </summary>
    public static IReadOnlySet<Region> WorkedRegionsOf(IEnumerable<StrengthMovement> working) =>
        new HashSet<Region>(working.SelectMany(movement => movement.Regions));
}

/// <summary>
/// The break served once the day's strength breaks are done: four END moves of a minute each (S22).
/// </summary>
public sealed record EndRangeBreak(Guid Id, ValueList<StrengthBlock> Blocks, ValueList<StrengthRelaxation> Relaxed)
{
    /// <summary>Every block after its lead-in: 4 × 65 s.</summary>
    public int PlannedSeconds => Blocks.Aggregate(0, (total, block) => total + StrengthTiming.LeadInSeconds + block.Seconds);

    public IReadOnlyList<string> MovementIds => Blocks.Select(block => block.Movement.Id).ToList();
}

/// <summary>
/// A strength micro-break: one per-side END move for the minute, thirty seconds a side, or two
/// two-sided END moves of thirty seconds each, each after its lead-in (S7).
/// </summary>
/// <remarks>
/// A sibling of <see cref="MicroBreak"/> rather than a reuse, because <see cref="MicroBreak"/>'s
/// blocks hold movement-library movements; the timing is the same.
/// </remarks>
public sealed record StrengthMicroBreak(Guid Id, ValueList<StrengthBlock> Blocks, ValueList<StrengthRelaxation> Relaxed)
{
    /// <summary>Each move after a strength lead-in, laid out as a movement micro-break is.</summary>
    public MicroTimeline Timeline =>
        new(new ValueList<int>(Blocks.Select(block => block.Seconds)), StrengthTiming.LeadInSeconds);

    /// <summary>65 s for one move, 70 s for two, as in movement mode.</summary>
    public int TotalSeconds => Timeline.TotalSeconds;

    public IReadOnlyList<string> MovementIds => Blocks.Select(block => block.Movement.Id).ToList();

    /// <summary>The blocks the user got at least halfway through in <paramref name="seconds"/> of running time.</summary>
    public IReadOnlyList<StrengthBlock> BlocksRun(int seconds) =>
        Timeline.IndicesRun(seconds).Select(index => Blocks[index]).ToList();
}

/// <summary>Swift's <c>UUID.seeded(_:salt:)</c>.</summary>
public static class SeededGuid
{
    /// <summary>
    /// A UUID fixed by a builder's seed, so the same context builds an identical break, id
    /// included, and a relaunch regenerates the break the menu already advertised.
    /// </summary>
    /// <remarks>
    /// The sixteen bytes are laid out as Swift lays them out, the two draws little-endian one after
    /// the other, and read big-endian into the <see cref="Guid"/>, so its string is the same as the
    /// Mac's <c>uuidString</c>.
    /// </remarks>
    public static Guid Seeded(ulong seed, ulong salt)
    {
        var rng = new SplitMix64(seed ^ salt);
        var high = rng.Next();
        var low = rng.Next();
        Span<byte> bytes = stackalloc byte[16];
        for (var index = 0; index < 8; index++)
        {
            bytes[index] = unchecked((byte)(high >> (index * 8)));
            bytes[index + 8] = unchecked((byte)(low >> (index * 8)));
        }
        return new Guid(bytes, bigEndian: true);
    }
}
