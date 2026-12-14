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
/// So far this port holds the completions and the recency scores the builders read; the daily
/// numbers, break records and persistence arrive with the rest of history. Swift's store takes a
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
    private readonly TimeZoneInfo timeZone;

    public HistoryStore(TimeZoneInfo? timeZone = null)
    {
        this.timeZone = timeZone ?? TimeZoneInfo.Local;
    }

    public IReadOnlyList<MovementCompletion> Completions => completions;

    public void Record(MovementCompletion completion)
    {
        completions.Add(completion);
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
