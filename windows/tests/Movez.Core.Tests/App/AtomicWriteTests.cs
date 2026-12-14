using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.App;

/// <summary>
/// The port's own check on the atomic-write layer: a process killed after the temp file is written,
/// and before the swap, leaves the previous file whole and readable. The kill is stood in for by
/// tearing the temp file in half and throwing from the moment between the two steps.
/// </summary>
public sealed class AtomicWriteTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"movez-atomic-{Guid.NewGuid():N}");

    public AtomicWriteTests()
    {
        Directory.CreateDirectory(directory);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static void TearAndDie(string temporary)
    {
        var bytes = File.ReadAllBytes(temporary);
        File.WriteAllBytes(temporary, bytes[..(bytes.Length / 2)]);
        throw new SimulatedKillException();
    }

    [Fact]
    public void testAKillDuringAStateWriteLeavesThePreviousStateReadable()
    {
        var path = Path.Combine(directory, "state.json");
        var harness = new SchedulerHarness();
        harness.Run(5 * 60);
        var before = harness.Snapshot;
        new FileSnapshotStore(path).Save(before);

        harness.Run(5 * 60);
        var dying = new FileSnapshotStore(path) { AfterTemporaryWritten = TearAndDie };
        Assert.Throws<SimulatedKillException>(() => dying.Save(harness.Snapshot));

        Assert.Equal(before, new FileSnapshotStore(path).Load());
    }

    [Fact]
    public void testATornTempFileLeftByAKillIsIgnoredAndTheNextSaveWins()
    {
        var path = Path.Combine(directory, "state.json");
        var harness = new SchedulerHarness();
        var store = new FileSnapshotStore(path);
        store.Save(harness.Snapshot);
        // What a kill leaves behind when it lands before the clean-up can run.
        File.WriteAllText(Path.Combine(directory, $".state.json.{Guid.NewGuid():D}"), "{ \"state\": ");

        Assert.Equal(harness.Snapshot, store.Load());
        harness.Run(5 * 60);
        store.Save(harness.Snapshot);
        Assert.Equal(harness.Snapshot, store.Load());
    }

    [Fact]
    public void testAKillDuringAHistoryWriteLeavesThePreviousHistoryReadable()
    {
        var path = Path.Combine(directory, "history.json");
        var history = new HistoryStore(new FileHistoryStore(path));
        history.Record(new MovementCompletion("FLX-01", SchedulerHarness.MondayMorning, 60));

        var dying = new FileHistoryStore(path) { AfterTemporaryWritten = TearAndDie };
        Assert.Throws<SimulatedKillException>(() => dying.Save(new HistoryData()));

        Assert.Equal(1, new HistoryStore(new FileHistoryStore(path)).CompletionCount("FLX-01"));
        Assert.Empty(Directory.GetFiles(directory, ".*"));
    }

    [Fact]
    public void testSettingsSurviveARelaunchThroughTheFile()
    {
        var path = Path.Combine(directory, "settings.json");
        var settings = new SettingsStore(new JsonFileSettingsBackend(path));
        settings.DifficultyCap = 3;
        settings.ExcludedMovementIds = new HashSet<string> { "STR-09", "FLX-01" };

        var reloaded = new SettingsStore(new JsonFileSettingsBackend(path));
        Assert.Equal(3, reloaded.DifficultyCap);
        Assert.True(reloaded.ExcludedMovementIds.SetEquals(["FLX-01", "STR-09"]));
        Assert.Equal(["settings.json"], Directory.GetFiles(directory).Select(Path.GetFileName));
    }

    [Fact]
    public void testAnUnreadableSettingsFileIsMovedAsideAndTheDefaultsStand()
    {
        var path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, "{ not json");

        var settings = new SettingsStore(new JsonFileSettingsBackend(path));
        Assert.Equal(2, settings.DifficultyCap);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(directory, "settings.json.unreadable-*"));
    }

    [Fact]
    public void testASettingsFileWithADuplicateKeyIsMovedAsideAndTheDefaultsStand()
    {
        var path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, "{ \"difficultyCap\": 3, \"difficultyCap\": 1 }");

        var settings = new SettingsStore(new JsonFileSettingsBackend(path));
        Assert.Equal(2, settings.DifficultyCap);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(directory, "settings.json.unreadable-*"));
    }

    [Theory]
    [InlineData("{ \"breakRecords\": [], \"collapsedInstructions\": [], \"completions\": [], \"completions\": [], \"days\": {} }")]
    [InlineData("{ \"breakRecords\": [], \"collapsedInstructions\": [], \"completions\": [], \"days\": { \"2026-09-07\": {}, \"2026-09-07\": {} } }")]
    public void testAHistoryFileWithADuplicateKeyIsMovedAsideAndTheRecordStartsFresh(string contents)
    {
        var path = Path.Combine(directory, "history.json");
        File.WriteAllText(path, contents);

        var history = new HistoryStore(new FileHistoryStore(path));
        Assert.Empty(history.Completions);
        Assert.Empty(history.BreakRecords);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(directory, "history.json.unreadable-*"));
    }
}

/// <summary>Stands in for the process dying between writing the temp file and swapping it in.</summary>
public sealed class SimulatedKillException : Exception
{
    public SimulatedKillException()
        : base("killed between the temp file and the swap")
    {
    }

    public SimulatedKillException(string message)
        : base(message)
    {
    }

    public SimulatedKillException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
