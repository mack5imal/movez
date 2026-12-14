using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Settings;

namespace Movez.Core.Strength;

/// <summary>
/// The two strength days. An A day trains squat/lunge and push, a B day hinge and pull, so each
/// pattern gets a day off between sessions.
/// </summary>
public enum StrengthDayLetter
{
    [RawValue("A")] DayA,
    [RawValue("B")] DayB,
}

public static class StrengthDayLetterExtensions
{
    public static IReadOnlyList<StrengthDayLetter> AllCases => RawValues.AllCases<StrengthDayLetter>();

    public static string RawValue(this StrengthDayLetter letter) => RawValues.Of(letter);

    /// <summary>The day's two patterns, in the order the day's first break serves them.</summary>
    public static (StrengthBucket First, StrengthBucket Second) Patterns(this StrengthDayLetter letter) =>
        letter == StrengthDayLetter.DayA ? (StrengthBucket.Sqt, StrengthBucket.Psh) : (StrengthBucket.Hng, StrengthBucket.Pul);

    /// <summary>
    /// The arm the day's arm break trains: triceps on a push day, biceps on a pull day, so the arm
    /// work lands on the day whose pattern already uses it as a helper.
    /// </summary>
    public static StrengthBucket ArmBucket(this StrengthDayLetter letter) =>
        letter == StrengthDayLetter.DayA ? StrengthBucket.Tri : StrengthBucket.Bic;

    /// <summary>
    /// The pattern an arm break's warm-up is drawn from: the day's push or pull, which warms the
    /// joints the arm sets load without spending an arm move on the warm-up.
    /// </summary>
    public static StrengthBucket ArmWarmUpPattern(this StrengthDayLetter letter) => letter.Patterns().Second;

    public static StrengthDayLetter Other(this StrengthDayLetter letter) =>
        letter == StrengthDayLetter.DayA ? StrengthDayLetter.DayB : StrengthDayLetter.DayA;

    /// <summary>How a completed break on this day is recorded in history.</summary>
    public static BreakKind BreakKind(this StrengthDayLetter letter) =>
        letter == StrengthDayLetter.DayA ? History.BreakKind.StrengthA : History.BreakKind.StrengthB;

    /// <summary>
    /// The letter a recorded break was served on, or null when it was not a strength break. Read
    /// through <see cref="BreakKind(StrengthDayLetter)"/> rather than a switch so that this mapping
    /// has one definition.
    /// </summary>
    public static StrengthDayLetter? FromKind(BreakKind kind)
    {
        foreach (var letter in AllCases)
        {
            if (letter.BreakKind() == kind)
            {
                return letter;
            }
        }
        return null;
    }
}

/// <summary>
/// One working set's place in a strength break: one of the day's two patterns, the core set the
/// day's first break carries in place of its third set, or one of an arm break's sets.
/// </summary>
/// <remarks>
/// The builder keys repeats by slot, not by bucket: the same slot twice is the same move twice,
/// which is how an arm break serves one move for two sets and a different one for the third.
/// Swift's enum with associated values becomes a kind and a bucket, the bucket null for core.
/// </remarks>
public readonly record struct StrengthSetSlot
{
    public enum SlotKind
    {
        Pattern,
        Core,

        /// <summary>An arm break's main move, served for its first two sets.</summary>
        Arm,

        /// <summary>An arm break's third set: a different move from the same arm bucket.</summary>
        ArmAlternate,
    }

    public SlotKind Kind { get; }

    public StrengthBucket? Bucket { get; }

    private StrengthSetSlot(SlotKind kind, StrengthBucket? bucket)
    {
        Kind = kind;
        Bucket = bucket;
    }

    public static StrengthSetSlot Pattern(StrengthBucket bucket) => new(SlotKind.Pattern, bucket);

    public static StrengthSetSlot Core => new(SlotKind.Core, null);

    public static StrengthSetSlot Arm(StrengthBucket bucket) => new(SlotKind.Arm, bucket);

    public static StrengthSetSlot ArmAlternate(StrengthBucket bucket) => new(SlotKind.ArmAlternate, bucket);

    /// <summary>Whether this slot belongs to an arm break.</summary>
    public bool IsArm => Kind is SlotKind.Arm or SlotKind.ArmAlternate;

    /// <summary>The slot as the simulation script writes it: "pattern:SQT", "core", "arm:TRI".</summary>
    public string Code => Kind switch
    {
        SlotKind.Pattern => $"pattern:{Bucket!.Value.RawValue()}",
        SlotKind.Core => "core",
        SlotKind.Arm => $"arm:{Bucket!.Value.RawValue()}",
        SlotKind.ArmAlternate => $"armAlternate:{Bucket!.Value.RawValue()}",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
    };

    public override string ToString() => Code;
}

/// <summary>What the next full break should be.</summary>
public abstract record NextFullBreak
{
    private NextFullBreak()
    {
    }

    /// <summary>The <c>Index</c>-th of the day's <c>Of</c> strength breaks (1-based), with its three working sets.</summary>
    public sealed record Strength(StrengthDayLetter Letter, int Index, int Of, ValueList<StrengthSetSlot> SetOrder) : NextFullBreak;

    /// <summary>Every full break after the day's strength breaks are done.</summary>
    public sealed record EndRange : NextFullBreak;

    public static NextFullBreak EndRangeBreak { get; } = new EndRange();
}

/// <summary>
/// Decides, from history alone, which kind of full break comes next in Strength mode and which
/// patterns its sets train (S22, S6).
/// </summary>
/// <remarks>
/// Pure and deterministic: the coordinator hands it the break records and today's date, and the
/// same history always plans the same break, so the menu, the heads-up and the overlay agree. No
/// set order is stored; it is replayed from the completed breaks, because the order is itself a
/// function of the breaks before it.
///
/// Swift's planner takes a <c>Calendar</c>; the calendar here is always Gregorian
/// (<see cref="DayKey"/>), so only its time zone is passed.
/// </remarks>
public sealed class StrengthDayPlanner
{
    /// <summary>
    /// The time zone the history buckets days in, so the planner and the history agree on what
    /// "today" holds.
    /// </summary>
    public TimeZoneInfo TimeZone { get; }

    public StrengthDayPlanner(TimeZoneInfo? timeZone = null)
    {
        TimeZone = timeZone ?? TimeZoneInfo.Local;
    }

    /// <summary>
    /// Whether the user's kit allows an arm break. The arm buckets have bodyweight and dumbbell
    /// moves but no kettlebell ones, and with any kit selected working sets must be vigorous, so a
    /// kettlebell-only user would have only light arm moves left; their arm break stays a normal
    /// push-pull break.
    /// </summary>
    public static bool ArmBreakPossible(IReadOnlySet<StrengthEquipment> equipment) =>
        equipment.Count == 0 || equipment.Contains(StrengthEquipment.Dumbbells);

    /// <summary>
    /// Where an arm break falls in a day that is long enough to reach it: the fourth break, or the
    /// third under "More arms" (0-based 3 or 2); null when the kit allows none.
    /// </summary>
    public static int? ArmBreakPosition(StrengthFocus focus, bool armBreakPossible)
    {
        if (!armBreakPossible)
        {
            return null;
        }
        return focus == StrengthFocus.MoreArms ? 2 : 3;
    }

    /// <summary>
    /// The 0-based index of today's arm break, or null when the day has none: its position, and
    /// only when the day has more strength breaks than that. One or two a day never get one, since
    /// those breaks are all the day's pattern work.
    /// </summary>
    public static int? ArmBreakIndex(int strengthBreaksPerDay, StrengthFocus focus, bool armBreakPossible)
    {
        if (ArmBreakPosition(focus, armBreakPossible) is not { } position)
        {
            return null;
        }
        return strengthBreaksPerDay > position ? position : null;
    }

    /// <summary>
    /// The next full break, given every break record so far, the strength breaks a day setting,
    /// the focus and whether the user's kit allows an arm break (<see cref="ArmBreakPossible"/>).
    /// </summary>
    public NextFullBreak Next(
        IReadOnlyList<BreakRecord> records,
        int strengthBreaksPerDay,
        StrengthFocus focus,
        bool armBreakPossible,
        DateTimeOffset today)
    {
        var days = StrengthDaysIn(records);
        var todayKey = DayKey.Key(today, TimeZone);
        var letter = Letter(todayKey, days);
        var completedToday = days.TryGetValue(todayKey, out var breaks) ? breaks.Count : 0;
        if (completedToday >= strengthBreaksPerDay)
        {
            return NextFullBreak.EndRangeBreak;
        }

        var armIndex = ArmBreakIndex(strengthBreaksPerDay, focus, armBreakPossible);
        var priorLead = LastLead(todayKey, letter, ArmBreakPosition(focus, armBreakPossible), days);
        var orders = Replay(letter, completedToday + 1, priorLead, armIndex).Orders;
        return new NextFullBreak.Strength(letter, completedToday + 1, strengthBreaksPerDay, orders[completedToday]);
    }

    /// <summary>
    /// Today's letter: whatever the day's first completed strength break was served as; before
    /// that, the other letter from the most recent earlier day with a completed strength break,
    /// however many days of Movement mode lie between; A when there has never been one.
    /// </summary>
    public StrengthDayLetter Letter(IReadOnlyList<BreakRecord> records, DateTimeOffset today) =>
        Letter(DayKey.Key(today, TimeZone), StrengthDaysIn(records));

    // Replay

    /// <summary>The set orders of a day's first <paramref name="breaks"/> strength breaks.</summary>
    /// <remarks>
    /// The first break is fixed as first pattern · second pattern · core. Each later break leads
    /// with the pattern that has fewer sets so far today and is served lead · other · lead. A tie
    /// goes to the pattern that led less recently today; when neither has led today, to the one
    /// that did not lead last on an earlier day with this letter (<paramref name="priorLead"/>),
    /// else the first pattern. The first break does not count as a lead: its shape is fixed, not
    /// chosen.
    ///
    /// The break at <paramref name="armIndex"/>, when there is one, is the day's arm break, arm ·
    /// arm · alternate from the letter's arm bucket. The pattern breaks step over it: its sets count
    /// toward neither pattern and it leads with neither, so the pattern breaks after it are exactly
    /// the ones the day would have had in its place, and the arm break moves no lead across days.
    /// </remarks>
    public static (List<ValueList<StrengthSetSlot>> Orders, StrengthBucket? LastLead) Replay(
        StrengthDayLetter letter,
        int breaks,
        StrengthBucket? priorLead,
        int? armIndex = null)
    {
        var (first, second) = letter.Patterns();
        var arm = letter.ArmBucket();
        var sets = new Dictionary<StrengthBucket, int> { [first] = 0, [second] = 0 };
        var ledAt = new Dictionary<StrengthBucket, int>();
        StrengthBucket? lastLead = null;
        var orders = new List<ValueList<StrengthSetSlot>>();
        // Counts pattern breaks only, so an arm break leaves the lead's recency where it was.
        var patternBreak = 0;

        for (var index = 0; index < Math.Max(0, breaks); index++)
        {
            if (index == armIndex)
            {
                orders.Add(new[] { StrengthSetSlot.Arm(arm), StrengthSetSlot.Arm(arm), StrengthSetSlot.ArmAlternate(arm) });
                continue;
            }
            if (patternBreak == 0)
            {
                orders.Add(new[] { StrengthSetSlot.Pattern(first), StrengthSetSlot.Pattern(second), StrengthSetSlot.Core });
                sets[first] = sets.GetValueOrDefault(first) + 1;
                sets[second] = sets.GetValueOrDefault(second) + 1;
                patternBreak += 1;
                continue;
            }
            var lead = ChooseLead(first, second, sets, ledAt, priorLead);
            var other = lead == first ? second : first;
            orders.Add(new[] { StrengthSetSlot.Pattern(lead), StrengthSetSlot.Pattern(other), StrengthSetSlot.Pattern(lead) });
            sets[lead] = sets.GetValueOrDefault(lead) + 2;
            sets[other] = sets.GetValueOrDefault(other) + 1;
            ledAt[lead] = patternBreak;
            lastLead = lead;
            patternBreak += 1;
        }
        return (orders, lastLead);
    }

    private static StrengthBucket ChooseLead(
        StrengthBucket first,
        StrengthBucket second,
        Dictionary<StrengthBucket, int> sets,
        Dictionary<StrengthBucket, int> ledAt,
        StrengthBucket? priorLead)
    {
        var firstSets = sets.GetValueOrDefault(first);
        var secondSets = sets.GetValueOrDefault(second);
        if (firstSets != secondSets)
        {
            return firstSets < secondSets ? first : second;
        }
        if (ledAt.Count > 0)
        {
            // A pattern that has not led today led less recently than one that has.
            var firstLed = ledAt.TryGetValue(first, out var a) ? a : -1;
            var secondLed = ledAt.TryGetValue(second, out var b) ? b : -1;
            return firstLed <= secondLed ? first : second;
        }
        if (priorLead is { } prior)
        {
            return prior == first ? second : first;
        }
        return first;
    }

    // History

    /// <summary>
    /// Each day's completed strength breaks, as the letters they were served on, in order. Only
    /// completed strength breaks shape the plan: a skipped or snoozed one did not happen, and
    /// Movement and end-range breaks train neither pattern.
    /// </summary>
    private Dictionary<string, List<StrengthDayLetter>> StrengthDaysIn(IReadOnlyList<BreakRecord> records)
    {
        var days = new Dictionary<string, List<StrengthDayLetter>>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            if (!record.Outcome.CountsAsCompleted())
            {
                continue;
            }
            if (StrengthDayLetterExtensions.FromKind(record.BreakKind) is not { } letter)
            {
                continue;
            }
            var key = DayKey.Key(record.At, TimeZone);
            if (!days.TryGetValue(key, out var list))
            {
                list = [];
                days[key] = list;
            }
            list.Add(letter);
        }
        return days;
    }

    /// <summary>The day keys, oldest first. "yyyy-MM-dd" keys sort chronologically.</summary>
    private static List<string> SortedKeys(Dictionary<string, List<StrengthDayLetter>> days)
    {
        var keys = days.Keys.ToList();
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    private static StrengthDayLetter Letter(string key, Dictionary<string, List<StrengthDayLetter>> days)
    {
        if (days.TryGetValue(key, out var today) && today.Count > 0)
        {
            return today[0];
        }
        var previous = SortedKeys(days).LastOrDefault(dayKey => string.CompareOrdinal(dayKey, key) < 0);
        if (previous is null || days[previous].Count == 0)
        {
            return StrengthDayLetter.DayA;
        }
        return days[previous][0].Other();
    }

    /// <summary>
    /// The pattern that led most recently on an earlier day with <paramref name="letter"/>, found by
    /// replaying every such day in order, since each day's ties depend on the day before it.
    /// </summary>
    /// <remarks>
    /// History records an arm break as an ordinary strength break, so an earlier day is replayed
    /// with the arm break at today's <paramref name="armPosition"/>, whatever that day's
    /// breaks-a-day setting was: a day with a break at that position had more breaks than it, so it
    /// had its arm break there, and a shorter day never reaches it. Only a change of focus or kit
    /// since can misplace it, which moves at most one lead, and a lead only decides a tie.
    /// </remarks>
    private static StrengthBucket? LastLead(
        string key,
        StrengthDayLetter letter,
        int? armPosition,
        Dictionary<string, List<StrengthDayLetter>> days)
    {
        StrengthBucket? lead = null;
        foreach (var dayKey in SortedKeys(days))
        {
            if (string.CompareOrdinal(dayKey, key) >= 0)
            {
                continue;
            }
            var breaks = days[dayKey];
            if (breaks.Count == 0 || breaks[0] != letter)
            {
                continue;
            }
            var replay = Replay(letter, breaks.Count, lead, armPosition);
            if (replay.LastLead is { } dayLead)
            {
                lead = dayLead;
            }
        }
        return lead;
    }
}
