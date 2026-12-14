using Movez.Core.Library;

namespace Movez.Core.History;

/// <summary>How one break ended.</summary>
public enum BreakResult
{
    [RawValue("done")] Done,
    [RawValue("skipped")] Skipped,
    [RawValue("snoozed")] Snoozed,

    /// <summary>
    /// A five-minute absence an earlier build credited as a break. No longer written, but it still
    /// counts as done, so the days it was recorded on keep their numbers.
    /// </summary>
    [RawValue("credited")] Credited,

    /// <summary>An absence that reset the countdowns. Logged, and worth nothing: not done, not skipped.</summary>
    [RawValue("awayReset")] AwayReset,

    /// <summary>An absence that paused the countdowns. Logged the same way.</summary>
    [RawValue("awayPaused")] AwayPaused,
}

public static class BreakResultExtensions
{
    public static IReadOnlyList<BreakResult> AllCases => RawValues.AllCases<BreakResult>();

    public static string RawValue(this BreakResult result) => RawValues.Of(result);

    public static bool CountsAsCompleted(this BreakResult result) =>
        result == BreakResult.Done || result == BreakResult.Credited;

    public static bool IsAbsence(this BreakResult result) =>
        result == BreakResult.AwayReset || result == BreakResult.AwayPaused;
}

/// <summary>
/// What kind of full break a record was, which the strength day planner reads back to decide the
/// day's letter and whether the next break is a strength or an end-range one. The raw values are
/// what the history file stores, so a case is never renamed.
/// </summary>
public enum BreakKind
{
    [RawValue("movement")] Movement,
    [RawValue("strengthA")] StrengthA,
    [RawValue("strengthB")] StrengthB,
    [RawValue("endRange")] EndRange,
}

public static class BreakKindExtensions
{
    public static IReadOnlyList<BreakKind> AllCases => RawValues.AllCases<BreakKind>();

    public static string RawValue(this BreakKind kind) => RawValues.Of(kind);
}

/// <summary>One break, as it happened.</summary>
/// <param name="Kind">
/// Optional so that every record written before strength mode existed still decodes; such a record
/// was always a movement break, which is what <see cref="BreakKind"/> reads it as.
/// </param>
public sealed record BreakRecord(
    DateTimeOffset At,
    string RoutineName,
    BreakResult Outcome,
    int CompletedBlocks,
    int TotalBlocks,
    BreakKind? Kind = null)
{
    /// <summary>
    /// What every full break is recorded as, now that routines have no names. The field keeps its
    /// name and its type so that history written before still decodes.
    /// </summary>
    public const string MovementBreakName = "Movement break";

    public BreakKind BreakKind => Kind ?? BreakKind.Movement;
}
