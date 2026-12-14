using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;

// Not Movez.Core.Tests.History: other tests spell Movez.Core.History types as History.BreakKind.
namespace Movez.Core.Tests.HistoryTests;

public sealed class HistoryStoreTests : IDisposable
{
    private readonly DateTimeOffset day = SchedulerHarness.MondayMorning;
    private readonly List<string> directories = [];

    public void Dispose()
    {
        foreach (var directory in directories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private string TemporaryDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"movez-history-{Guid.NewGuid():D}");
        Directory.CreateDirectory(directory);
        directories.Add(directory);
        return directory;
    }

    private void Record(HistoryStore store, BreakResult outcome, double offset) =>
        store.Record(new BreakRecord(day.AddSeconds(offset), "Hip reset", outcome, CompletedBlocks: 4, TotalBlocks: 4));

    [Fact]
    public void testASnoozeIsCountedAsASnoozeAndNotAsDone()
    {
        var store = new HistoryStore();
        Record(store, BreakResult.Done, 3600);
        Record(store, BreakResult.Snoozed, 5400);
        Record(store, BreakResult.Done, 7200);
        Assert.Equal(1, store.Stats(day).Snoozed);
        Assert.Equal(2, store.Stats(day).Done);
    }

    /// <summary>Written by an earlier build. It keeps counting, so days already recorded keep their numbers.</summary>
    [Fact]
    public void testACreditedAbsenceFromBeforeStillCountsAsACompletedBreak()
    {
        var store = new HistoryStore();
        Record(store, BreakResult.Done, 3600);
        Record(store, BreakResult.Credited, 7200);
        Assert.Equal(2, store.Stats(day).Done);
    }

    /// <summary>An absence is logged and counts for nothing: not done, not skipped, not snoozed.</summary>
    [Fact]
    public void testAnAbsenceCountsForNothing()
    {
        var store = new HistoryStore();
        Record(store, BreakResult.Done, 3600);
        Record(store, BreakResult.AwayReset, 5400);
        Record(store, BreakResult.Done, 7200);
        Record(store, BreakResult.AwayPaused, 9000);
        var stats = store.Stats(day);
        Assert.Equal<int>([2, 0, 0], [stats.Done, stats.Skipped, stats.Snoozed]);
        Assert.True(store.Data.BreakRecords.Count == 4, "both absences are in the record");

        Assert.True(store.RemoveLastBreakRecord(BreakResult.AwayPaused));
        Assert.True(store.Stats(day).Done == 2, "taking one back moves nothing either");
    }

    [Fact]
    public void testADayOfNothingButAbsencesIsNotTheLastRecordedDay()
    {
        var store = new HistoryStore();
        Record(store, BreakResult.Done, 3600);
        store.Record(new BreakRecord(day.AddSeconds(86_400 + 3600), "Away 7 min", BreakResult.AwayReset, CompletedBlocks: 0, TotalBlocks: 0));
        Assert.Equal(DayKey.Key(day, SchedulerCalendar.AutoupdatingCurrent.TimeZone), store.LastRecordedDay()?.Key);
    }

    [Fact]
    public void testDailyStatsAndLongestBout()
    {
        var store = new HistoryStore();
        Record(store, BreakResult.Done, 3600);
        Record(store, BreakResult.Skipped, 7200);
        Record(store, BreakResult.Snoozed, 10_800);
        store.RecordLongestBout(4_320, day);
        store.RecordLongestBout(1_200, day);

        var stats = store.Stats(day);
        Assert.Equal(1, stats.Done);
        Assert.Equal(1, stats.Skipped);
        Assert.Equal(1, stats.Snoozed);
        Assert.True(stats.LongestBoutSeconds == 4_320, "the longest bout only ever grows");
        Assert.Equal("1 snoozed · 1 skipped", stats.Summary);

        var tomorrow = day.AddSeconds(24 * 3600);
        Assert.Equal(DailyStats.Empty, store.Stats(tomorrow));
    }

    [Fact]
    public void testDifficultyThreeUnlocksAtFiveCompletionsOfAMatchingPeer()
    {
        var library = RoutineTestSupport.Library;
        var store = new HistoryStore();
        Assert.DoesNotContain("STR-29", store.UnlockedDiff3(library));

        // STR-14 is the Diff 2 side plank; it shares L-spine/Core with the Diff 3 Copenhagen.
        for (var index = 0; index < 4; index++)
        {
            store.Record(new MovementCompletion("STR-14", day.AddSeconds(index * 3600), Seconds: 60, RoutineId: null));
        }
        Assert.False(store.UnlockedDiff3(library).Contains("STR-29"), "four is not enough");

        store.Record(new MovementCompletion("STR-14", day, Seconds: 60, RoutineId: null));
        Assert.Contains("STR-29", store.UnlockedDiff3(library));
        Assert.False(store.UnlockedDiff3(library).Contains("BAL-15"), "progress in one bucket does not unlock another");
    }

    [Fact]
    public void testUsedMovementIdsAreScopedToTheDay()
    {
        var store = new HistoryStore();
        store.Record(new MovementCompletion("FLX-01", day, Seconds: 60, RoutineId: null));
        store.Record(new MovementCompletion("CIR-01", day.AddSeconds(24 * 3600), Seconds: 60, RoutineId: null));
        Assert.True(store.UsedMovementIds(day).SetEquals(["FLX-01"]));
        Assert.Equal(1, store.CompletionCount("FLX-01"));
    }

    [Fact]
    public void testTheHistoryFileSurvivesARelaunchAndIsPrivate()
    {
        var directory = TemporaryDirectory();

        var file = new FileHistoryStore(Path.Combine(directory, "history.json"));
        var store = new HistoryStore(file);
        store.Record(new MovementCompletion("STR-11", day, Seconds: 60, RoutineId: null));

        var reloaded = new HistoryStore(new FileHistoryStore(file.Path));
        Assert.Equal(1, reloaded.CompletionCount("STR-11"));
        Assert.Equal(0, reloaded.CompletionCount("STR-12"));

        // NTFS keeps %APPDATA% to its user; the Unix mode is checked where there is one.
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file.Path));
        }
    }

    /// <summary>Files written while the break screen could collapse an instruction still load.</summary>
    [Fact]
    public void testAFileWithCollapsedInstructionsStillLoads()
    {
        var directory = TemporaryDirectory();

        var path = Path.Combine(directory, "history.json");
        const string legacy = """
            {"completions":[],"breakRecords":[],"collapsedInstructions":["STR-11"],
             "days":{"2026-09-07":{"done":3,"skipped":0,"snoozed":1,"longestBoutSeconds":600}}}
            """;
        File.WriteAllText(path, legacy);

        var store = new HistoryStore(new FileHistoryStore(path));
        Assert.True(store.Data.Days.GetValueOrDefault("2026-09-07").Done == 3, "the file loaded rather than starting fresh");
    }

    /// <summary>
    /// A history file written before breaks carried a kind still loads, and its breaks read as
    /// Movement breaks, which is all they could have been.
    /// </summary>
    [Fact]
    public void testAFileWrittenBeforeBreakKindsReadsItsBreaksAsMovement()
    {
        var directory = TemporaryDirectory();

        var path = Path.Combine(directory, "history.json");
        const string legacy = """
            {"completions":[{"movementId":"FLX-01","at":"2026-09-07T09:00:00Z","seconds":60}],
             "breakRecords":[
               {"at":"2026-09-07T09:00:00Z","routineName":"Movement break","outcome":"done",
                "completedBlocks":5,"totalBlocks":5},
               {"at":"2026-09-07T10:00:00Z","routineName":"Movement break","outcome":"skipped",
                "completedBlocks":0,"totalBlocks":5}],
             "collapsedInstructions":[],
             "days":{"2026-09-07":{"done":1,"skipped":1,"snoozed":0,"longestBoutSeconds":0}}}
            """;
        File.WriteAllText(path, legacy);

        var store = new HistoryStore(new FileHistoryStore(path));
        Assert.True(store.Data.BreakRecords.Count == 2, "the file loaded rather than starting fresh");
        Assert.Equal([null, null], store.Data.BreakRecords.Select(record => record.Kind));
        Assert.Equal([BreakKind.Movement, BreakKind.Movement], store.Data.BreakRecords.Select(record => record.BreakKind));
    }

    [Fact]
    public void testABreakKindSurvivesARelaunch()
    {
        var file = new InMemoryHistoryStore();
        new HistoryStore(file).Record(new BreakRecord(
            day, BreakRecord.MovementBreakName, BreakResult.Done, CompletedBlocks: 5, TotalBlocks: 5, Kind: BreakKind.StrengthB));
        Assert.Equal(BreakKind.StrengthB, new HistoryStore(file).Data.BreakRecords[0].BreakKind);
    }

    [Fact]
    public void testEveryMutationWritesToDisk()
    {
        var file = new InMemoryHistoryStore();
        var store = new HistoryStore(file);
        store.Record(new MovementCompletion("FLX-01", day, Seconds: 60, RoutineId: null));
        Record(store, BreakResult.Done, 60);
        store.RecordLongestBout(600, day);
        Assert.Equal(3, file.SaveCount);
    }

    [Fact]
    public void testReversingACreditedBreakUndoesTheCount()
    {
        var store = new HistoryStore();
        Record(store, BreakResult.Done, 3600);
        Record(store, BreakResult.Credited, 7200);
        Assert.Equal(2, store.Stats(day).Done);

        Assert.True(store.RemoveLastBreakRecord(BreakResult.Credited));
        Assert.Equal(1, store.Stats(day).Done);
        Assert.False(store.RemoveLastBreakRecord(BreakResult.Credited));
    }

    [Fact]
    public void testLastRecordedDay()
    {
        var store = new HistoryStore();
        Assert.Null(store.LastRecordedDay());
        Record(store, BreakResult.Done, 3600);
        Assert.Equal(1, store.LastRecordedDay()?.Stats.Done);
    }
}
