using System.Diagnostics;
using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Tests.App;

/// <summary>
/// What happens when the state and history cannot be written. Every test works in a temporary
/// folder; none touches the real <c>%APPDATA%</c> (APP-3).
/// </summary>
public sealed class PersistenceFailureTests : IDisposable
{
    private readonly List<Action> teardown = [];

    public void Dispose()
    {
        // Last in, first out, as XCTest runs its teardown blocks: the file is made mutable again
        // before its folder is removed.
        for (var index = teardown.Count - 1; index >= 0; index--)
        {
            teardown[index]();
        }
    }

    private string TemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"movez-persistence-{Guid.NewGuid():D}");
        Directory.CreateDirectory(path);
        teardown.Add(() => Directory.Delete(path, recursive: true));
        return path;
    }

    /// <summary>
    /// A plain file named <c>Movez</c> where the folder should be: nothing can be saved, and the
    /// app says so instead of running a whole session that is lost at quit.
    /// </summary>
    [Fact]
    public void testAStoreFolderThatCannotBeCreatedIsReported()
    {
        var baseDirectory = TemporaryDirectory();
        File.WriteAllText(Path.Combine(baseDirectory, MovezPaths.FolderName), "in the way");

        var stores = Launch.OpenStores(baseDirectory);
        Assert.Null(stores.SnapshotStore);
        Assert.NotNull(stores.Problem);
    }

    [Fact]
    public void testAStoreFolderThatOpensReportsNothing()
    {
        var stores = Launch.OpenStores(TemporaryDirectory());
        Assert.NotNull(stores.SnapshotStore);
        Assert.Null(stores.Problem);
    }

    [Fact]
    public void testTheMenuShowsAStoreProblem()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        harness.Coordinator.StorageProblem = "Movez cannot save.";
        var menu = new MenuBarViewModel(harness.Coordinator);
        Assert.Equal("Movez cannot save.", menu.State.StorageWarning);
    }

    // A failed save leaves nothing behind

    /// <summary>
    /// A file that cannot be replaced: the temp file is written, and the final swap fails. The Mac
    /// sets the immutable flag; macOS here does the same with <c>chflags uchg</c>, and Windows marks
    /// the file read-only, which <c>ReplaceFile</c> refuses to replace.
    /// </summary>
    private (string Directory, string Path) ImmutableFile(string name)
    {
        var directory = TemporaryDirectory();
        var path = System.IO.Path.Combine(directory, name);
        File.WriteAllText(path, "{}");
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
            teardown.Add(() => File.SetAttributes(path, FileAttributes.Normal));
        }
        else
        {
            Chflags("uchg", path);
            teardown.Add(() => Chflags("nouchg", path));
        }
        return (directory, path);
    }

    private static void Chflags(string flag, string path)
    {
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/chflags", [flag, path]) { UseShellExecute = false })
            ?? throw new InvalidOperationException("chflags did not start");
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private static string[] HiddenLeftovers(string directory) =>
        [.. Directory.GetFileSystemEntries(directory).Select(System.IO.Path.GetFileName).OfType<string>().Where(name => name.StartsWith('.'))];

    [Fact]
    public void testAFailedStateSaveLeavesNoTemporaryFile()
    {
        var (directory, path) = ImmutableFile("state.json");

        var store = new FileSnapshotStore(path);
        Assert.ThrowsAny<Exception>(() => store.Save(new SchedulerSnapshot(SchedulerHarness.MondayMorning, "2026-09-07")));
        Assert.Empty(HiddenLeftovers(directory));
    }

    [Fact]
    public void testAFailedHistorySaveLeavesNoTemporaryFile()
    {
        var (directory, path) = ImmutableFile("history.json");

        var store = new FileHistoryStore(path);
        Assert.ThrowsAny<Exception>(() => store.Save(new HistoryData()));
        Assert.Empty(HiddenLeftovers(directory));
    }
}
