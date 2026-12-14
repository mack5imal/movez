using Movez.Core.App;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;

namespace Movez.Core.History;

/// <summary>One movement the user actually did.</summary>
public sealed record MovementCompletion(string MovementId, DateTimeOffset At, int Seconds, Guid? RoutineId = null);

/// <summary>A day the user actually used Movez on, and what it came to.</summary>
public sealed record RecordedDay(string Key, DateTimeOffset Date, DailyStats Stats);

/// <summary>The counters the menu shows for a day.</summary>
public record struct DailyStats(int Done, int Snoozed, int Skipped, int LongestBoutSeconds)
{
    public static DailyStats Empty => default;

    /// <summary>"1 snoozed · 1 skipped".</summary>
    /// <remarks>
    /// <c>Done</c> is deliberately not shown. On days before October 2026 it counts credited
    /// absences as well as routines, and a day spent away from the desk ran the figure up without
    /// the user having done a single movement, which made it the least trustworthy number in the
    /// menu.
    /// </remarks>
    public readonly string Summary => $"{Snoozed} snoozed · {Skipped} skipped";
}

/// <summary>Everything the history keeps, in one blob: Swift's <c>HistoryData</c>.</summary>
public sealed class HistoryData
{
    public List<MovementCompletion> Completions { get; init; } = [];

    public List<BreakRecord> BreakRecords { get; init; } = [];

    /// <summary>
    /// No longer read. The break screen once let an instruction be collapsed for good; the field
    /// stays so a history file still decodes in a build that expects it.
    /// </summary>
    public SortedSet<string> CollapsedInstructions { get; init; } = new(StringComparer.Ordinal);

    public Dictionary<string, DailyStats> Days { get; init; } = new(StringComparer.Ordinal);

    /// <summary>A copy that shares nothing mutable, as assigning Swift's struct makes one.</summary>
    public HistoryData Copy() => new()
    {
        Completions = [.. Completions],
        BreakRecords = [.. BreakRecords],
        CollapsedInstructions = new SortedSet<string>(CollapsedInstructions, StringComparer.Ordinal),
        Days = new Dictionary<string, DailyStats>(Days, StringComparer.Ordinal),
    };
}

/// <summary>
/// What the user has actually done — the input the routine builder needs and the numbers the
/// menu shows.
/// </summary>
/// <remarks>
/// Platform-neutral and saved on every mutation, because a crash five minutes into the afternoon
/// should not cost the morning's record. Swift's store takes a <c>Calendar</c>; here it is a
/// <see cref="SchedulerCalendar"/>, by default the autoupdating current one, as on the Mac.
/// </remarks>
public sealed class HistoryStore
{
    /// <summary>How many times a Diff-2 movement must be completed before its Diff-3 counterpart unlocks.</summary>
    public const int DifficultyUnlockThreshold = 5;

    private readonly IHistoryPersisting? store;
    private readonly SchedulerCalendar calendar;

    public HistoryStore(HistoryData? data = null, IHistoryPersisting? store = null, SchedulerCalendar? calendar = null)
    {
        Data = data ?? new HistoryData();
        this.store = store;
        this.calendar = calendar ?? SchedulerCalendar.AutoupdatingCurrent;
    }

    /// <summary>Loads what <paramref name="store"/> holds and saves every change back to it.</summary>
    public HistoryStore(IHistoryPersisting store, SchedulerCalendar? calendar = null)
        : this(Restore(store), store, calendar)
    {
    }

    public HistoryData Data { get; }

    public IReadOnlyList<MovementCompletion> Completions => Data.Completions;

    /// <summary>Every full break as it happened, in the order recorded: Swift's <c>data.breakRecords</c>.</summary>
    public IReadOnlyList<BreakRecord> BreakRecords => Data.BreakRecords;

    /// <summary>
    /// A history file that will not parse is not worth crashing over: the record starts fresh. The
    /// file is moved aside first rather than saved over, so a downgrade undone, or a one-off read
    /// error, can still bring the record back (APP-4).
    /// </summary>
    public static HistoryData Restore(IHistoryPersisting store)
    {
        try
        {
            return store.Load() ?? new HistoryData();
        }
        catch (Exception error) when (HistoryJson.IsReadFailure(error))
        {
            MovezLog.StoreError($"history could not be read, starting fresh: {error.Message}");
            if (store.SetAsideUnreadable() is { } aside)
            {
                MovezLog.StoreError($"the unreadable history was kept at {aside}");
            }
            return new HistoryData();
        }
    }

    // Recording

    public void Record(MovementCompletion completion)
    {
        Data.Completions.Add(completion);
        Save();
    }

    public void Record(BreakRecord breakRecord, int? longestBoutSeconds = null)
    {
        Data.BreakRecords.Add(breakRecord);
        var key = calendar.DayKey(breakRecord.At);
        var stats = Data.Days.GetValueOrDefault(key, DailyStats.Empty);
        switch (breakRecord.Outcome)
        {
            case BreakResult.Done:
            case BreakResult.Credited:
                stats.Done += 1;
                break;
            case BreakResult.Skipped:
                stats.Skipped += 1;
                break;
            case BreakResult.Snoozed:
                stats.Snoozed += 1;
                break;
            case BreakResult.AwayReset:
            case BreakResult.AwayPaused:
                break;
        }
        if (longestBoutSeconds is { } seconds)
        {
            stats.LongestBoutSeconds = Math.Max(stats.LongestBoutSeconds, seconds);
        }
        Data.Days[key] = stats;
        Save();
    }

    public void RecordLongestBout(int seconds, DateTimeOffset date)
    {
        var key = calendar.DayKey(date);
        var stats = Data.Days.GetValueOrDefault(key, DailyStats.Empty);
        if (seconds <= stats.LongestBoutSeconds)
        {
            return;
        }
        stats.LongestBoutSeconds = seconds;
        Data.Days[key] = stats;
        Save();
    }

    /// <summary>Undoes the most recent record of a given kind — the away toast's "I was sitting".</summary>
    public bool RemoveLastBreakRecord(BreakResult outcome)
    {
        var index = Data.BreakRecords.FindLastIndex(record => record.Outcome == outcome);
        if (index < 0)
        {
            return false;
        }
        var record = Data.BreakRecords[index];
        Data.BreakRecords.RemoveAt(index);
        var key = calendar.DayKey(record.At);
        if (Data.Days.TryGetValue(key, out var stats))
        {
            switch (record.Outcome)
            {
                case BreakResult.Done:
                case BreakResult.Credited:
                    stats.Done = Math.Max(0, stats.Done - 1);
                    break;
                case BreakResult.Skipped:
                    stats.Skipped = Math.Max(0, stats.Skipped - 1);
                    break;
                case BreakResult.Snoozed:
                    stats.Snoozed = Math.Max(0, stats.Snoozed - 1);
                    break;
                case BreakResult.AwayReset:
                case BreakResult.AwayPaused:
                    break;
            }
            Data.Days[key] = stats;
        }
        Save();
        return true;
    }

    // Reading

    /// <summary>The ids completed on <paramref name="date"/>'s calendar day.</summary>
    public IReadOnlySet<string> UsedMovementIds(DateTimeOffset date)
    {
        var key = calendar.DayKey(date);
        return new HashSet<string>(
            Data.Completions.Where(completion => calendar.DayKey(completion.At) == key).Select(completion => completion.MovementId),
            StringComparer.Ordinal);
    }

    public int CompletionCount(string movementId) =>
        Data.Completions.Count(completion => completion.MovementId == movementId);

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
        foreach (var completion in Data.Completions)
        {
            var daysAgo = DayKey.DaysBetween(completion.At, date, calendar.TimeZone);
            var weight = Recency.Weight(daysAgo);
            if (!(weight > 0))
            {
                continue;
            }
            scores[completion.MovementId] = scores.GetValueOrDefault(completion.MovementId) + weight;
        }
        return scores;
    }

    public DailyStats Stats(DateTimeOffset date) =>
        Data.Days.GetValueOrDefault(calendar.DayKey(date), DailyStats.Empty);

    /// <summary>
    /// Today's breaks, read backwards from the newest and stopped at the first record from another
    /// day. The record grows for as long as the app is used; the answer never depends on anything
    /// before this morning.
    /// </summary>
    public IReadOnlyList<BreakRecord> Breaks(DateTimeOffset date)
    {
        var key = calendar.DayKey(date);
        var today = new List<BreakRecord>();
        for (var index = Data.BreakRecords.Count - 1; index >= 0; index--)
        {
            if (calendar.DayKey(Data.BreakRecords[index].At) != key)
            {
                break;
            }
            today.Add(Data.BreakRecords[index]);
        }
        today.Reverse();
        return today;
    }

    /// <summary>
    /// The most recent day with any break recorded — what the off-hours menu shows. A day with
    /// nothing but absences on it had no breaks to show.
    /// </summary>
    public RecordedDay? LastRecordedDay()
    {
        var index = Data.BreakRecords.FindLastIndex(record => !record.Outcome.IsAbsence());
        if (index < 0)
        {
            return null;
        }
        var record = Data.BreakRecords[index];
        var key = calendar.DayKey(record.At);
        return new RecordedDay(key, record.At, Data.Days.GetValueOrDefault(key, DailyStats.Empty));
    }

    /// <summary>Which Diff-3 movements the user has earned.</summary>
    /// <remarks>
    /// A Diff-3 movement unlocks once any Diff-2 movement in the same bucket that shares a region
    /// with it has been completed five times — the progression is earned in the same tissue, not
    /// anywhere in the library.
    /// </remarks>
    public IReadOnlySet<string> UnlockedDiff3(MovementLibrary library)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var completion in Data.Completions)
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

    private void Save()
    {
        try
        {
            store?.Save(Data);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MovezLog.StoreError($"history could not be saved: {error.Message}");
        }
    }
}
