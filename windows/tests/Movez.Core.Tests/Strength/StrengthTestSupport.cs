using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Strength;
using Movez.Core.Tests.Library;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Strength;

/// <summary>The bundled strength library, loaded once for every strength builder test.</summary>
internal static class StrengthTestSupport
{
    public static StrengthLibrary Library => TestLibraries.BundledStrength;

    public static MovementLibrary MovementLibrary => TestLibraries.BundledMovement;

    public static StrengthMovement Movement(string id) =>
        Library.Movement(id) ?? throw new InvalidOperationException($"no strength movement {id}");

    /// <summary>
    /// Everything a user could own, with every difficulty-3 pattern open, so that the rules and not
    /// the settings are what limit the draw.
    /// </summary>
    public static StrengthContext EverythingContext(ulong seed) => new()
    {
        Equipment = new HashSet<StrengthEquipment>(StrengthEquipmentExtensions.AllCases),
        DifficultyCap = 3,
        UnlockedBuckets = new HashSet<StrengthBucket>(StrengthBucketExtensions.AllCases),
        Seed = seed,
    };

    /// <summary>
    /// The set orders a day can produce: the first break, the two later shapes and the arm break
    /// for each letter.
    /// </summary>
    public static IReadOnlyList<(StrengthDayLetter Letter, ValueList<StrengthSetSlot> Order)> Plans =>
        StrengthDayLetterExtensions.AllCases
            .SelectMany(letter => StrengthDayPlanner.Replay(letter, 4, null, 3).Orders.Select(order => (letter, order)))
            .ToList();

    /// <summary>A day's arm break, as the planner orders it.</summary>
    public static ValueList<StrengthSetSlot> ArmOrder(StrengthDayLetter letter) =>
        StrengthDayPlanner.Replay(letter, 4, null, 3).Orders[3];

    /// <summary>
    /// Swift's <c>calendar.date(byAdding: .day, value: offset, to: SchedulerHarness.mondayMorning)</c>:
    /// the same wall-clock time <paramref name="offset"/> calendar days on, in the machine's zone.
    /// </summary>
    public static DateTimeOffset Day(int offset)
    {
        var wall = TimeZoneInfo.ConvertTime(SchedulerHarness.MondayMorning, TimeZoneInfo.Local).DateTime.AddDays(offset);
        return new DateTimeOffset(wall, TimeZoneInfo.Local.GetUtcOffset(wall));
    }

    public static BreakRecord Record(DateTimeOffset at, BreakKind? kind, BreakResult outcome = BreakResult.Done, int blocks = 1) =>
        new(at, BreakRecord.MovementBreakName, outcome, blocks, blocks, kind);

    /// <summary>Swift's <c>"\(ids)"</c>: <c>["A", "B"]</c>.</summary>
    public static string Show(IEnumerable<string> ids) => "[" + string.Join(", ", ids.Select(id => $"\"{id}\"")) + "]";
}
