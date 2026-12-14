using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;
using Movez.Core.Tests.Settings;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.App;

/// <summary>A coordinator relaunched onto a seeded state file, and the sink it reports to.</summary>
internal sealed record Relaunched(AppCoordinator Coordinator, RecordingEffectSink Sink);

/// <summary>
/// The launch-state tests' helpers, top level so the test class stays the last class in the file.
/// </summary>
internal static class LaunchStateSupport
{
    /// <summary>A folder of the test's own, removed when the returned handle is disposed.</summary>
    public static TemporaryFolder TemporaryDirectory() => new();

    public static SettingsStore Settings() => new(ScratchSettings.Make());

    /// <summary>A coordinator built the way the app builds one, on a seeded state file.</summary>
    public static Relaunched Relaunch(SchedulerSnapshot seed, DateTimeOffset now, WorkingHours? workingHours = null)
    {
        var store = new InMemorySnapshotStore(seed);
        var sink = new RecordingEffectSink();
        var settings = Settings();
        settings.WorkingHours = workingHours ?? WorkingHours.AlwaysOn;
        var coordinator = new AppCoordinator(
            RoutineTestSupport.Library,
            settings,
            new HistoryStore(new InMemoryHistoryStore()),
            new ManualClock(now),
            snapshotStore: store,
            sink: sink);
        // `Start()` applies the gap and then starts the timers, so the first thing the restored
        // state meets is a tick. Without it a due time left in the past would never be tested.
        coordinator.ApplyLaunchGap();
        coordinator.Tick();
        return new Relaunched(coordinator, sink);
    }

    /// <summary>A snapshot mid-bout: sat down at <paramref name="boutStartedAt"/>, break due 55 minutes later.</summary>
    public static SchedulerSnapshot Sitting(DateTimeOffset boutStartedAt, DateTimeOffset? savedAt, int doneToday = 0) =>
        new(boutStartedAt, DayKey.Key(boutStartedAt))
        {
            State = new SchedulerState.Sitting(),
            NextFullDueAt = boutStartedAt.AddSeconds(55 * 60),
            NextMicroDueAt = boutStartedAt.AddSeconds(30 * 60),
            DoneToday = doneToday,
            SavedAt = savedAt,
        };

    public static DateTimeOffset Date(int day, int hour, int minute = 0, int month = 9) =>
        SchedulerHarness.LocalTime(new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Unspecified));
}

/// <summary>A temporary folder that deletes itself.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    public TemporaryFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"movez.tests.{Guid.NewGuid()}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is not worth failing a test over.
        }
    }
}

/// <summary>What movez does when it starts up into a mess: no files, broken files, nothing to serve.</summary>
public sealed class LaunchStateTests
{
    // Relaunching into a running session

    [Fact]
    public void testASnapshotSavedMinutesAgoResumesWithTheTimeItHadLeft()
    {
        var satDown = LaunchStateSupport.Date(day: 7, hour: 23, minute: 30);
        var saved = LaunchStateSupport.Date(day: 7, hour: 23, minute: 50);
        var launch = LaunchStateSupport.Date(day: 7, hour: 23, minute: 52);

        var (coordinator, sink) = LaunchStateSupport.Relaunch(
            LaunchStateSupport.Sitting(satDown, saved, doneToday: 3), launch);

        Assert.Equal("sitting", coordinator.Scheduler.State.Name);
        // Two minutes off, so the break that was due at 00:25 is now due at 00:27.
        DateAssert.Equal(
            satDown.AddSeconds((55 * 60) + 120),
            coordinator.Scheduler.Snapshot.NextFullDueAt,
            accuracy: 2,
            "the countdown moves out by the gap, it does not restart");
        Assert.True(coordinator.Scheduler.Snapshot.DoneToday == 3, "and the day is untouched");
        Assert.DoesNotContain("showToast", sink.Names);
    }

    [Fact]
    public void testAQuitWhileWorkingIsNeverCreditedAsABreak()
    {
        var satDown = LaunchStateSupport.Date(day: 7, hour: 14);
        var saved = LaunchStateSupport.Date(day: 7, hour: 14, minute: 20);
        var launch = LaunchStateSupport.Date(day: 7, hour: 14, minute: 30);   // ten minutes gone

        var (coordinator, sink) = LaunchStateSupport.Relaunch(
            LaunchStateSupport.Sitting(satDown, saved, doneToday: 2), launch);

        Assert.True(
            coordinator.Scheduler.Snapshot.DoneToday == 2,
            "movez was not watching, so it does not get to say a break happened");
        Assert.DoesNotContain("showToast", sink.Names);
        DateAssert.Equal(
            satDown.AddSeconds((55 * 60) + 600),
            coordinator.Scheduler.Snapshot.NextFullDueAt,
            accuracy: 2);
    }

    [Fact]
    public void testASnapshotRestoredAfterTheWeekendDoesNotFireABreakAtLaunch()
    {
        var friday = LaunchStateSupport.Date(day: 4, hour: 17);
        var (coordinator, sink) = LaunchStateSupport.Relaunch(
            LaunchStateSupport.Sitting(friday, friday.AddSeconds(30 * 60), doneToday: 5),
            LaunchStateSupport.Date(day: 7, hour: 9));

        Assert.False(sink.Names.Contains("showHeadsUp"), "no break at the moment of launch");
        Assert.DoesNotContain("startFullBreak", sink.Names);
        Assert.Equal("sitting", coordinator.Scheduler.State.Name);
        Assert.True(coordinator.Scheduler.Snapshot.DoneToday == 0, "Monday does not open with Friday's numbers");
        DateAssert.Equal(
            LaunchStateSupport.Date(day: 7, hour: 9).AddSeconds(55 * 60),
            coordinator.Scheduler.Snapshot.NextFullDueAt,
            accuracy: 2);
    }

    /// <summary>
    /// Quit after midnight and relaunched the same evening: the calendar day never changed, so
    /// nothing used to notice that the session had ended hours ago.
    /// </summary>
    [Fact]
    public void testASnapshotRestoredLaterTheSameDayDoesNotFireABreakAtLaunch()
    {
        var earlyHours = LaunchStateSupport.Date(day: 7, hour: 0, minute: 30);
        var (coordinator, sink) = LaunchStateSupport.Relaunch(
            LaunchStateSupport.Sitting(earlyHours, earlyHours.AddSeconds(20 * 60)),
            LaunchStateSupport.Date(day: 7, hour: 23));

        Assert.DoesNotContain("showHeadsUp", sink.Names);
        Assert.DoesNotContain("startFullBreak", sink.Names);
        DateAssert.Equal(
            LaunchStateSupport.Date(day: 7, hour: 23).AddSeconds(55 * 60),
            coordinator.Scheduler.Snapshot.NextFullDueAt,
            accuracy: 2,
            "twenty-two hours is a new session by any reading");
    }

    [Fact]
    public void testAStateFileWithNoSavedTimeStillDoesNotFireABreakAtLaunch()
    {
        var satDown = LaunchStateSupport.Date(day: 7, hour: 6);
        var (coordinator, sink) = LaunchStateSupport.Relaunch(
            LaunchStateSupport.Sitting(satDown, savedAt: null),   // written by an older build
            LaunchStateSupport.Date(day: 7, hour: 9));

        Assert.DoesNotContain("showHeadsUp", sink.Names);
        Assert.DoesNotContain("startFullBreak", sink.Names);
        Assert.Equal("sitting", coordinator.Scheduler.State.Name);
        Assert.True(
            (coordinator.Scheduler.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue) > LaunchStateSupport.Date(day: 7, hour: 9),
            "a file with no saved time is treated as a new session, not as a break three hours overdue");
    }

    [Fact]
    public void testABreakRestoredWithNothingOnScreenIsResolvedAtLaunch()
    {
        var satDown = LaunchStateSupport.Date(day: 7, hour: 10);
        var seed = LaunchStateSupport.Sitting(satDown, LaunchStateSupport.Date(day: 7, hour: 10, minute: 55));
        seed.State = new SchedulerState.FullBreak(LaunchStateSupport.Date(day: 7, hour: 10, minute: 55));

        var (coordinator, _) = LaunchStateSupport.Relaunch(seed, LaunchStateSupport.Date(day: 7, hour: 11, minute: 15));

        Assert.True(
            coordinator.Scheduler.State.Name == "sitting",
            "the overlay died with the process; movez must not sit in `full_break` forever");
    }

    /// <summary>A crash and a relaunch within seconds still lose whatever was on screen.</summary>
    [Fact]
    public void testABreakRestoredSecondsLaterIsAlsoResolvedAtLaunch()
    {
        var seed = LaunchStateSupport.Sitting(
            LaunchStateSupport.Date(day: 7, hour: 10), LaunchStateSupport.Date(day: 7, hour: 10, minute: 56));
        seed.State = new SchedulerState.FullBreak(LaunchStateSupport.Date(day: 7, hour: 10, minute: 55));

        var (coordinator, _) = LaunchStateSupport.Relaunch(
            seed, LaunchStateSupport.Date(day: 7, hour: 10, minute: 56).AddSeconds(5));

        Assert.Equal("sitting", coordinator.Scheduler.State.Name);
    }

    /// <summary>A snooze with four minutes left when the app quit has four minutes left when it comes back.</summary>
    [Fact]
    public void testASnoozeKeepsWhatWasLeftOfItAcrossARelaunch()
    {
        var quitAt = LaunchStateSupport.Date(day: 7, hour: 10, minute: 1);
        var seed = LaunchStateSupport.Sitting(LaunchStateSupport.Date(day: 7, hour: 9), quitAt);
        seed.State = new SchedulerState.Snoozed(LaunchStateSupport.Date(day: 7, hour: 10, minute: 5));
        var relaunchAt = LaunchStateSupport.Date(day: 7, hour: 10, minute: 21);

        var (coordinator, sink) = LaunchStateSupport.Relaunch(seed, relaunchAt);

        Assert.False(sink.Names.Contains("showHeadsUp"), "the heads-up is not back the moment the app starts");
        var snoozed = Assert.IsType<SchedulerState.Snoozed>(coordinator.Scheduler.State);
        DateAssert.Equal(relaunchAt.AddSeconds(4 * 60), snoozed.Until, accuracy: 2);
    }

    /// <summary>
    /// A Movement break skipped before any block was done leaves nothing in the completions, so
    /// the index into the day's seeds is all that tells the next break from it. Kept in memory,
    /// that index went back to 0 at a relaunch and the next break was the very routine the user
    /// had just turned down (LIB-8). Read from history, it survives the relaunch.
    /// </summary>
    [Fact]
    public void testABreakSkippedBeforeARelaunchIsNotServedAgainAfterIt()
    {
        var harness = new CoordinatorHarness(WorkingHours.AlwaysOn, configure: settings => settings.MicroEnabled = false);
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        Assert.Equal(0, harness.Coordinator.BreakIndexToday(harness.Now));
        harness.Coordinator.StartNow();
        var current = harness.Coordinator.CurrentBreak;
        Assert.NotNull(current);
        var skipped = current.Planned.MovementIds;
        harness.Clock.Advance(10);
        harness.Coordinator.Skip();
        Assert.Null(harness.Coordinator.CurrentBreak);
        Assert.True(harness.Coordinator.History.Data.Completions.Count == 0, "nothing was done");

        harness.Relaunch();

        Assert.Equal(1, harness.Coordinator.BreakIndexToday(harness.Now));
        var afterRelaunch = harness.Coordinator.PreviewNextBreak(harness.Now).MovementIds;
        Assert.False(afterRelaunch.SequenceEqual(skipped), "the skipped break came back after the relaunch");
    }

    [Fact]
    public void testTheStateFileIsRefreshedWhileTheAppIsQuiet()
    {
        var harness = new CoordinatorHarness(WorkingHours.AlwaysOn);
        var before = harness.SnapshotStore.SaveCount;

        harness.Run(3 * 60);   // no transitions in three quiet minutes

        Assert.True(
            harness.SnapshotStore.SaveCount - before >= 5,
            "the state file is the app's proof of life and has to be kept warm");
        DateAssert.Equal(harness.Now, harness.SnapshotStore.Saved?.SavedAt, accuracy: 31);
    }

    // First launch

    [Fact]
    public void testAFirstLaunchWithNoFilesStartsAFreshDay()
    {
        using var directory = LaunchStateSupport.TemporaryDirectory();
        var snapshots = new FileSnapshotStore(directory.File("state.json"));
        var history = new FileHistoryStore(directory.File("history.json"));

        Assert.Null(snapshots.Load());
        Assert.Null(history.Load());

        var coordinator = new AppCoordinator(
            RoutineTestSupport.Library,
            LaunchStateSupport.Settings(),
            new HistoryStore(history),
            new ManualClock(SchedulerHarness.MondayMorning),
            snapshotStore: snapshots);
        Assert.Equal("sitting", coordinator.Scheduler.State.Name);
        Assert.Equal(DailyStats.Empty, coordinator.TodayStats);
    }

    // Corrupt files

    [Fact]
    public void testACorruptStateFileStartsFreshInsteadOfCrashing()
    {
        using var directory = LaunchStateSupport.TemporaryDirectory();
        var path = directory.File("state.json");
        File.WriteAllText(path, "{ this is not json");
        var store = new FileSnapshotStore(path);

        // The store itself is honest about it.
        Assert.ThrowsAny<Exception>(() => store.Load());
        Assert.True(AppCoordinator.Restore(store) is null, "and the coordinator starts fresh");

        var coordinator = new AppCoordinator(
            RoutineTestSupport.Library,
            LaunchStateSupport.Settings(),
            new HistoryStore(),
            new ManualClock(SchedulerHarness.MondayMorning),
            snapshotStore: store);
        Assert.Equal("sitting", coordinator.Scheduler.State.Name);
    }

    /// <summary>
    /// A Windows-only addition with no Swift twin. Valid JSON of the wrong shape makes
    /// System.Text.Json.Nodes throw InvalidOperationException rather than JsonException, and Swift's
    /// restore catches every error, so a file like that must start the day fresh too.
    /// </summary>
    [Fact]
    public void testAWronglyShapedStateFileStartsFreshInsteadOfCrashing()
    {
        foreach (var contents in new[] { "[]", "{ \"state\": \"sitting\" }" })
        {
            using var directory = LaunchStateSupport.TemporaryDirectory();
            var path = directory.File("state.json");
            File.WriteAllText(path, contents);
            var store = new FileSnapshotStore(path);

            Assert.True(AppCoordinator.Restore(store) is null, $"a state file of {contents} starts fresh");

            var coordinator = new AppCoordinator(
                RoutineTestSupport.Library,
                LaunchStateSupport.Settings(),
                new HistoryStore(),
                new ManualClock(SchedulerHarness.MondayMorning),
                snapshotStore: store);
            Assert.Equal("sitting", coordinator.Scheduler.State.Name);
        }
    }

    [Fact]
    public void testACorruptHistoryFileCostsTheRecordAndNothingElse()
    {
        using var directory = LaunchStateSupport.TemporaryDirectory();
        var path = directory.File("history.json");
        File.WriteAllText(path, "]]not json[[");

        var store = new HistoryStore(new FileHistoryStore(path));
        // HistoryData is a class with no value equality, so the two are compared as the JSON they save.
        Assert.Equal(
            HistoryJson.Encode(new HistoryData()).ToJsonString(),
            HistoryJson.Encode(store.Data).ToJsonString());
        Assert.Equal(DailyStats.Empty, store.Stats(SchedulerHarness.MondayMorning));
    }

    /// <summary>
    /// The unreadable file is moved aside before anything is saved over it, so a downgrade
    /// undone, or a one-off read error, can still get the record back (APP-4).
    /// </summary>
    [Fact]
    public void testAnUnreadableHistoryFileIsMovedAsideNotOverwritten()
    {
        using var directory = LaunchStateSupport.TemporaryDirectory();
        var path = directory.File("history.json");
        const string unreadable = "]]not json[[";
        File.WriteAllText(path, unreadable);

        var store = new HistoryStore(new FileHistoryStore(path));
        store.RecordLongestBout(600, SchedulerHarness.MondayMorning);

        var names = Directory.GetFiles(directory.Path).Select(Path.GetFileName).ToList();
        var aside = names.FirstOrDefault(name => name!.StartsWith("history.json.unreadable-", StringComparison.Ordinal));
        Assert.True(aside is not null, string.Join(", ", names));
        Assert.Equal(unreadable, File.ReadAllText(directory.File(aside)));
        Assert.True(new FileHistoryStore(path).Load() is not null, "the new history is readable");
    }

    // A library that will not load

    [Fact]
    public void testAMissingLibraryIsFatalAndSaysSo()
    {
        var presenter = new RecordingFatalPresenter();
        var library = Launch.LoadLibrary(
            presenter,
            () => throw new LibraryException(LibraryError.ResourceMissing("movement-library-v4.json")));

        Assert.Null(library);
        Assert.Single(presenter.Errors);
        Assert.Equal(
            LibraryError.ResourceMissing("movement-library-v4.json"),
            (presenter.Errors[0] as LibraryException)?.Error);
    }

    [Fact]
    public void testTheBundledLibraryLoadsAndIsTheOneTheFooterAdvertises()
    {
        var presenter = new RecordingFatalPresenter();
        var library = Launch.LoadLibrary(presenter);

        Assert.NotNull(library);
        Assert.Empty(presenter.Errors);
        Assert.Equal("4.3", library?.Version);
        Assert.Equal(174, library?.Movements.Count);
    }

    // Nothing left to choose from

    [Fact]
    public void testABucketWithEveryMovementExcludedStillBuildsARoutine()
    {
        var library = RoutineTestSupport.Library;
        var context = new RoutineContext
        {
            Excluded = library.MovementsIn(Bucket.Cir).Select(movement => movement.Id).ToHashSet(),
        };

        var routine = RoutineTestSupport.Builder.Build(context);

        Assert.True(routine.Blocks.Count > 0, "a break with no movements is worse than a repeat");
        Assert.True(
            routine.MovementIds.All(id => !context.Excluded.Contains(id)),
            "and it still never serves something the user has switched off");
    }

    [Fact]
    public void testEveryEquipmentOffStillBuildsARoutine()
    {
        var context = new RoutineContext { Equipment = new HashSet<Equipment>() };
        var routine = RoutineTestSupport.Builder.Build(context);
        Assert.True(routine.Blocks.Count >= 3);
    }

    [Fact]
    public void testEveryMovementExcludedFallsBackRatherThanServingNothing()
    {
        var library = RoutineTestSupport.Library;
        var context = new RoutineContext
        {
            Excluded = library.Movements.Select(movement => movement.Id).ToHashSet(),
        };

        var routine = RoutineTestSupport.Builder.Build(context);
        Assert.True(routine.Blocks.Count > 0, "the last resort is a repeat, never an empty break");
    }

    // The font

    [Fact(Skip = "The Manrope font is registered by the WPF app (Movez.App), which Movez.Core.Tests cannot load; the UI phase that ports font registration ports this test.")]
    public void testTheFontRegistersAndResolvesToManrope()
    {
    }

    // Long calls

    [Fact]
    public void testAMicrophoneHeldForThreeHoursReadsInHours()
    {
        var deferred = new PanelViewModel.DeferredInfo(3 * 3600 + 12 * 60, SuppressionReason.Microphone);
        var model = new PanelViewModel(
            PanelPhase.HeadsUp,
            new ManualClock(SchedulerHarness.MondayMorning),
            SchedulerHarness.MondayMorning,
            60)
        {
            Deferred = deferred,
        };
        Assert.Equal("Sitting for 3 h 12 m · break waited for your call", model.DeferredBadge);
    }
}
