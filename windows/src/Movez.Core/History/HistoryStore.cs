using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;

namespace Movez.Core.History;

/// <summary>One movement the user actually did.</summary>
public sealed record MovementCompletion(string MovementId, DateTimeOffset At, int Seconds, Guid? RoutineId);

/// <summary>
/// What the user has actually done — the input the routine builder needs and the numbers the
/// menu bar shows.
/// </summary>
/// <remarks>
/// So far this port holds the completions, the break records and what the builders read from
/// them; the daily numbers and persistence arrive with the rest of history. Swift's store takes a
/// <c>Calendar</c>; the calendar here is always Gregorian, so only its time zone is passed.
/// </remarks>
public sealed class HistoryStore
{
    /// <summary>
    /// Completions of a difficulty-2 peer that unlock a difficulty-3 movement, shared by both modes
    /// so that they ask for the same amount of practice.
    /// </summary>
    public const int DifficultyUnlockThreshold = 5;

    private readonly List<MovementCompletion> completions = [];
    private readonly List<BreakRecord> breakRecords = [];
    private readonly TimeZoneInfo timeZone;

    public HistoryStore(TimeZoneInfo? timeZone = null)
    {
        this.timeZone = timeZone ?? TimeZoneInfo.Local;
    }

    public IReadOnlyList<MovementCompletion> Completions => completions;

    /// <summary>Every full break as it happened, in the order recorded: Swift's <c>data.breakRecords</c>.</summary>
    public IReadOnlyList<BreakRecord> BreakRecords => breakRecords;

    public void Record(MovementCompletion completion)
    {
        completions.Add(completion);
    }

    public void Record(BreakRecord breakRecord)
    {
        breakRecords.Add(breakRecord);
    }

    /// <summary>
    /// Today's breaks, read backwards from the newest and stopped at the first record from another
    /// day. The record grows for as long as the app is used; the answer never depends on anything
    /// before this morning.
    /// </summary>
    public IReadOnlyList<BreakRecord> Breaks(DateTimeOffset date)
    {
        var key = DayKey.Key(date, timeZone);
        var today = new List<BreakRecord>();
        for (var index = breakRecords.Count - 1; index >= 0; index--)
        {
            if (DayKey.Key(breakRecords[index].At, timeZone) != key)
            {
                break;
            }
            today.Add(breakRecords[index]);
        }
        today.Reverse();
        return today;
    }

    /// <summary>The ids completed on <paramref name="date"/>'s calendar day.</summary>
    public IReadOnlySet<string> UsedMovementIds(DateTimeOffset date)
    {
        var key = DayKey.Key(date, timeZone);
        return new HashSet<string>(
            completions.Where(completion => DayKey.Key(completion.At, timeZone) == key).Select(completion => completion.MovementId),
            StringComparer.Ordinal);
    }

    /// <summary>
    /// The difficulty-3 movements opened by five completions of a difficulty-2 peer in the same
    /// bucket that shares a region with them.
    /// </summary>
    public IReadOnlySet<string> UnlockedDiff3(MovementLibrary library)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var completion in completions)
        {
            counts[completion.MovementId] = counts.GetValueOrDefault(completion.MovementId) + 1;
        }

        var unlocked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var movement in library.Movements.Where(movement => movement.Difficulty >= 3))
        {
            var earned = library.Movements.Any(peer =>
                peer.Difficulty == 2
                && peer.Bucket == movement.Bucket
                && peer.SharedRegions(movement).Count > 0
                && counts.GetValueOrDefault(peer.Id) >= DifficultyUnlockThreshold);
            if (earned)
            {
                unlocked.Add(movement.Id);
            }
        }
        return unlocked;
    }

    /// <summary>
    /// How recently and how often each movement was served in the days before <paramref name="date"/>,
    /// as the scores <see cref="Recency"/> turns into selection weights.
    /// </summary>
    /// <remarks>
    /// Today is left out: the builders already refuse to repeat a movement inside one day, and
    /// counting today's servings here would only weight down something that cannot be picked. The
    /// completions are walked in the order they were recorded, as Swift walks them, so each score
    /// is summed in the same order and is the same double.
    /// </remarks>
    public IReadOnlyDictionary<string, double> RecencyScores(DateTimeOffset date)
    {
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var completion in completions)
        {
            var daysAgo = DayKey.DaysBetween(completion.At, date, timeZone);
            var weight = Recency.Weight(daysAgo);
            if (!(weight > 0))
            {
                continue;
            }
            scores[completion.MovementId] = scores.GetValueOrDefault(completion.MovementId) + weight;
        }
        return scores;
    }
}
