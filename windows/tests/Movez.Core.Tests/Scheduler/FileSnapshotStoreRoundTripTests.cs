using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// The port's own check on <see cref="FileSnapshotStore"/>, ahead of <c>PersistenceTests</c>: a
/// snapshot written mid-day reads back equal, and the swap leaves no temp file behind. Dates are
/// whole seconds, as the ISO 8601 encoding keeps them.
/// </summary>
public class FileSnapshotStoreRoundTripTests
{
    [Fact]
    public void testASnapshotMidAbsenceReadsBackEqual()
    {
        var harness = new SchedulerHarness();
        harness.Run(10 * 60);
        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        harness.Run(50 * 60);
        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot()));
        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(600);
        harness.Send(new SchedulerEvent.Wake(600));
        var snapshot = harness.Snapshot;
        snapshot.InterruptedBreak = new InterruptedBreak(harness.Now, harness.Now.AddSeconds(300), 60, 1, 4);

        var directory = Path.Combine(Path.GetTempPath(), $"movez-tests-{Guid.NewGuid():N}");
        try
        {
            var store = new FileSnapshotStore(Path.Combine(FileSnapshotStore.ApplicationSupportDirectory(directory), "state.json"));
            store.Save(snapshot);
            store.Save(snapshot);
            Assert.Equal(snapshot, store.Load());
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(store.Path)!));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
