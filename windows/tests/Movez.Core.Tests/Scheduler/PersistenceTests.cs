using System.Text.Json.Nodes;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Scheduler;

using Scheduler = Movez.Core.Scheduler.Scheduler;

public sealed class PersistenceTests : IDisposable
{
    private const double Minute = 60;
    private readonly List<string> directories = [];

    public void Dispose()
    {
        // A folder a test only named, and never created, is skipped.
        foreach (var directory in directories.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private string TemporaryDirectory(bool create = true)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"movez-tests-{Guid.NewGuid():D}");
        if (create)
        {
            Directory.CreateDirectory(directory);
        }
        directories.Add(directory);
        return directory;
    }

    /// <summary>
    /// The on-disk contract. Every Movez install in the world has a <c>state.json</c> with no
    /// <c>savedAt</c> key in it; if that stops decoding, those users silently lose their day.
    /// </summary>
    [Fact]
    public void testAStateFileWrittenBeforeMovezRecordedTheSaveTimeStillDecodes()
    {
        var snapshot = new SchedulerSnapshot(SchedulerHarness.MondayMorning, "2026-09-07")
        {
            DoneToday = 3,
            SavedAt = DateTimeOffset.Now,
        };

        // Round-trip through an object with the key removed, the way an older build wrote it.
        var json = SnapshotJson.Encode(snapshot);
        Assert.True(json.Remove("savedAt"), "the key must be there to remove");
        var older = JsonNode.Parse(json.ToJsonString())!.AsObject();

        var decoded = SnapshotJson.Decode(older);
        Assert.Null(decoded.SavedAt);
        Assert.True(decoded.DoneToday == 3, "and everything else survives");
        Assert.Equal("2026-09-07", decoded.DayKey);
    }

    [Fact]
    public void testSnapshotRoundTripsThroughJSON()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserSnooze());

        var data = SnapshotJson.Encode(harness.Snapshot).ToJsonString();
        var decoded = SnapshotJson.Decode(JsonNode.Parse(data)!.AsObject());
        Assert.Equal(harness.Snapshot, decoded);
        Assert.True(decoded.State.IsSnoozed());
        Assert.Equal(harness.Snapshot.Transitions.Count, decoded.Transitions.Count);
    }

    [Fact]
    public void testRelaunchingFromASnapshotResumesTheSameDueTimes()
    {
        var harness = new SchedulerHarness();
        harness.Run(20 * Minute);
        var saved = harness.Snapshot;

        var resumed = new Scheduler(saved, new SchedulerConfig());
        Assert.Equal(saved.NextFullDueAt, resumed.Snapshot.NextFullDueAt);
        Assert.Equal(saved.NextMicroDueAt, resumed.Snapshot.NextMicroDueAt);
        Assert.Equal(saved.BoutStartedAt, resumed.Snapshot.BoutStartedAt);

        _ = resumed.Handle(new SchedulerEvent.Tick(), harness.Now);
        Assert.Equal(saved.NextFullDueAt, resumed.Snapshot.NextFullDueAt);
        Assert.True(resumed.State.IsSitting());
    }

    [Fact]
    public void testEveryTransitionEmitsPersist()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull());
        harness.Send(new SchedulerEvent.Input(LastEventAgeSeconds: 12));
        harness.Run(state => state.IsFullBreak());
        harness.Clock.Advance(5 * Minute);
        harness.Send(new SchedulerEvent.BreakEnded(CompletedBlocks: 4, TotalBlocks: 4, Elapsed: 300));

        var transitions = harness.Snapshot.Transitions.Count;
        var persists = harness.Effects.Count(effect => effect is SchedulerEffect.Persist);
        Assert.True(persists == transitions, "one persist per transition");
    }

    [Fact]
    public void testFileStoreWritesAtomicallyAndOwnerOnly()
    {
        var directory = TemporaryDirectory();

        var store = new FileSnapshotStore(Path.Combine(directory, "state.json"));
        Assert.True(store.Load() is null, "no state file yet on first launch");

        var harness = new SchedulerHarness();
        harness.Run(5 * Minute);
        store.Save(harness.Snapshot);

        // NTFS keeps %APPDATA% to its user; the Unix mode is checked where there is one.
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(
                File.GetUnixFileMode(store.Path) == (UnixFileMode.UserRead | UnixFileMode.UserWrite),
                "the state file records desk presence; keep it owner-only");
        }

        Assert.Equal(harness.Snapshot, store.Load());

        // A second save replaces the file rather than appending or leaving a temp behind.
        harness.Run(5 * Minute);
        store.Save(harness.Snapshot);
        Assert.Equal(harness.Snapshot, store.Load());
        var leftovers = Directory.GetFileSystemEntries(directory).Select(Path.GetFileName);
        Assert.Equal(["state.json"], leftovers);
    }

    [Fact]
    public void testCorruptStateFileSurfacesAnError()
    {
        var directory = TemporaryDirectory();

        var path = Path.Combine(directory, "state.json");
        File.WriteAllText(path, "{ not json");
        var store = new FileSnapshotStore(path);
        Assert.ThrowsAny<Exception>(() => store.Load());
    }

    /// <remarks>
    /// The folder is <c>Movez</c>, as the spec names <c>%APPDATA%\Movez</c>, where the Mac's is
    /// <c>movez</c> in Application Support (DECISIONS 95).
    /// </remarks>
    [Fact]
    public void testApplicationSupportDirectoryIsCreated()
    {
        var root = TemporaryDirectory(create: false);

        var directory = FileSnapshotStore.ApplicationSupportDirectory(root);
        Assert.True(Directory.Exists(directory));
        Assert.Equal("Movez", Path.GetFileName(directory));
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(
                File.GetUnixFileMode(directory) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute),
                "the folder is owner-only");
        }
    }

    /// <summary>
    /// A state file with the shape a September 2026 build wrote: no <c>lastAbsenceEndedAt</c>,
    /// <c>awayInputAge</c> or <c>remainingMicroAtAwaySeconds</c>, a credit restore without its micro
    /// anchor, a key the app no longer has, and a grace saved with the old <c>applyGap</c> resume.
    /// The key set is taken from a real file of that build; the values are made up.
    /// </summary>
    [Fact]
    public void testAStateFileFromASeptemberBuildStillDecodesAndResumes()
    {
        // Read from the Mac tests' fixture folder, so there is one copy of the file.
        var path = Path.Combine(RoutineTestSupport.RepoRoot, "Tests", "movezTests", "Fixtures", "state-2026-09-build.json");
        var snapshot = new FileSnapshotStore(path).Load()!.Value;

        Assert.Equal(3, snapshot.DoneToday);
        Assert.Equal("2026-09-07", snapshot.DayKey);
        Assert.Null(snapshot.LastAbsenceEndedAt);
        Assert.Null(snapshot.CreditRestore?.MicroAnchorAt);
        Assert.Equal(1, snapshot.Transitions.Count);
        if (snapshot.State is not SchedulerState.PostBreakGrace { ResumeTo: GraceResume.ApplyGap gap } grace)
        {
            Assert.Fail($"expected a grace saved with the old resume, got {snapshot.State}");
            return;
        }
        Assert.Equal(600, gap.Seconds);

        // The grace ends and the old resume is judged as the absence it measured.
        var scheduler = new Scheduler(snapshot, new SchedulerConfig());
        _ = scheduler.Handle(new SchedulerEvent.Tick(), grace.Until.AddSeconds(2));
        Assert.False(
            scheduler.State is SchedulerState.PostBreakGrace,
            $"the old grace resolves rather than sticking, got {scheduler.State}");
    }
}
