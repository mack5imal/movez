using Movez.Core.Signals;

namespace Movez.Core.Tests.Signals;

/// <summary>
/// The port of <c>Tests/movezTests/MicrophoneMonitorTests.swift</c>: the process and device
/// selection, without Core Audio. On Windows the processes are capture-endpoint sessions.
/// <c>testTheRealMonitorReads</c> needs Windows and lives in Movez.App.Tests.
/// </summary>
public sealed class MicrophoneMonitorTests
{
    private const int OwnPID = 500;

    private static bool InUse(
        IReadOnlyList<MicrophoneMonitor.AudioProcess>? processes,
        IReadOnlyList<MicrophoneMonitor.AudioDevice>? devices = null) =>
        MicrophoneMonitor.IsInUse(processes, OwnPID, () => devices ?? []);

    // Per process

    [Fact]
    public void testAProcessRecordingIsACall()
    {
        Assert.True(InUse([new(100, false), new(200, true)]));
    }

    /// <summary>
    /// Music through a headset runs the device, but only output: the device-wide property read
    /// that as a call and deferred every break for as long as the music played.
    /// </summary>
    [Fact]
    public void testPlayingSoundIsNotACall()
    {
        Assert.False(
            InUse([new(100, false)], [new(true, true)]),
            "the process list is the answer when there is one; the device list is never consulted");
    }

    [Fact]
    public void testMovezsOwnInputDoesNotCount()
    {
        Assert.False(InUse([new(OwnPID, true)]));
    }

    [Fact]
    public void testNoAudioProcessesIsNoCall()
    {
        Assert.False(InUse([]));
    }

    // Per device

    /// <summary>
    /// A call app set to a USB headset while the default input is the built-in mic ran a device
    /// that was never looked at.
    /// </summary>
    [Fact]
    public void testAnyInputDeviceRunningCountsNotOnlyTheDefault()
    {
        Assert.True(InUse(null, [new(true, false), new(true, true)]));
    }

    [Fact]
    public void testAnOutputOnlyDeviceRunningIsNotACall()
    {
        Assert.False(InUse(null, [new(false, true), new(true, false)]), "speakers playing sound are not a microphone");
    }

    [Fact]
    public void testNoDevicesIsNoCall()
    {
        Assert.False(InUse(null, []));
    }

    // The Windows monitor: the consent store OR'd with the sessions

    [Fact]
    public void testTheConsentStoreAloneIsEnough()
    {
        var store = new InMemoryRegistryNode().Child(ConsentStore.NonPackaged).Child("C:#app.exe", start: 10, stop: 0).Root;
        var monitor = new MicrophoneMonitor(OwnPID, () => [], () => [], () => store);
        Assert.True(monitor.IsInUse(), "Core Audio saw nothing, but the store says a recording is running");
    }

    [Fact]
    public void testTheSessionsAloneAreEnough()
    {
        var monitor = new MicrophoneMonitor(OwnPID, () => [new(200, true)], () => [], () => null);
        Assert.True(monitor.IsInUse(), "no consent store at all, but a capture session is active");
    }

    [Fact]
    public void testNeitherSourceIsNoCall()
    {
        var store = new InMemoryRegistryNode().Child(ConsentStore.NonPackaged).Child("C:#app.exe", start: 10, stop: 20).Root;
        var monitor = new MicrophoneMonitor(OwnPID, () => [new(OwnPID, true)], () => [], () => store);
        Assert.False(monitor.IsInUse());
    }

    [Fact]
    public void testTheConsentStoreRootIsClosedAfterEachRead()
    {
        var store = new InMemoryRegistryNode();
        var monitor = new MicrophoneMonitor(OwnPID, () => [], () => [], () => store);
        Assert.False(monitor.IsInUse());
        Assert.Equal(1, store.Disposals);
    }
}

/// <summary>The consent-store parser over trees built in memory (Windows only; no Swift twin).</summary>
public sealed class ConsentStoreTests
{
    [Fact]
    public void testADesktopAppStillRecordingIsInUse()
    {
        var root = new InMemoryRegistryNode();
        root.Child(ConsentStore.NonPackaged)
            .Child("C:#Program Files#Zoom#Zoom.exe", start: 133_000_000_000_000_000, stop: 133_000_000_000_000_100).Root
            .Child(ConsentStore.NonPackaged)
            .Child("C:#fake#app.exe", start: 133_000_000_000_000_000, stop: 0);
        Assert.True(ConsentStore.IsInUse(root));
        Assert.Equal(["C:#fake#app.exe"], ConsentStore.LiveEntries(root));
    }

    [Fact]
    public void testAPackagedAppStillRecordingIsInUse()
    {
        var root = new InMemoryRegistryNode();
        root.Child("MSTeams_8wekyb3d8bbwe", start: 5, stop: 0);
        Assert.True(ConsentStore.IsInUse(root));
        Assert.Equal(["MSTeams_8wekyb3d8bbwe"], ConsentStore.LiveEntries(root));
    }

    [Fact]
    public void testEveryRecordingThatStoppedIsNotInUse()
    {
        var root = new InMemoryRegistryNode();
        root.Child("MSTeams_8wekyb3d8bbwe", start: 5, stop: 6);
        root.Child(ConsentStore.NonPackaged).Child("C:#app.exe", start: 5, stop: 9);
        Assert.False(ConsentStore.IsInUse(root));
    }

    /// <summary>An app that never recorded has zeros for both; that is not a recording that began.</summary>
    [Fact]
    public void testAnEntryThatNeverStartedIsNotInUse()
    {
        var root = new InMemoryRegistryNode();
        root.Child("Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe", start: 0, stop: 0);
        Assert.False(ConsentStore.IsInUse(root));
    }

    /// <summary>A missing stop value is not read as zero: the store must say outright that the recording has not ended.</summary>
    [Fact]
    public void testAMissingOrStrangeValueIsNotInUse()
    {
        var root = new InMemoryRegistryNode();
        var noStop = root.Child("NoStop");
        noStop.Values[ConsentStore.StartValue] = 5L;
        var text = root.Child("Text");
        text.Values[ConsentStore.StartValue] = "5";
        text.Values[ConsentStore.StopValue] = 0L;
        Assert.False(ConsentStore.IsInUse(root));
    }

    [Fact]
    public void testRawEightByteFileTimesAreRead()
    {
        var root = new InMemoryRegistryNode();
        var entry = root.Child("Raw");
        entry.Values[ConsentStore.StartValue] = BitConverter.GetBytes(42L);
        entry.Values[ConsentStore.StopValue] = BitConverter.GetBytes(0L);
        Assert.True(ConsentStore.IsInUse(root));
    }

    /// <summary>Only NonPackaged's children are walked a level deeper; a packaged app's own subkeys are not entries.</summary>
    [Fact]
    public void testOnlyNonPackagedIsWalkedALevelDeeper()
    {
        var root = new InMemoryRegistryNode();
        root.Child("SomePackage").Child("Nested", start: 5, stop: 0);
        Assert.False(ConsentStore.IsInUse(root));
    }

    [Fact]
    public void testNoStoreIsNoCall()
    {
        Assert.False(ConsentStore.IsInUse(null));
        Assert.False(ConsentStore.IsInUse(new InMemoryRegistryNode()));
    }

    [Fact]
    public void testEveryChildOpenedIsClosed()
    {
        var root = new InMemoryRegistryNode();
        var nonPackaged = root.Child(ConsentStore.NonPackaged);
        var app = nonPackaged.Child("C:#app.exe", start: 5, stop: 0);
        var packaged = root.Child("Package", start: 5, stop: 6);
        _ = ConsentStore.LiveEntries(root);
        Assert.Equal(1, nonPackaged.Disposals);
        Assert.Equal(1, app.Disposals);
        Assert.Equal(1, packaged.Disposals);
        Assert.Equal(0, root.Disposals);
    }
}

/// <summary>A registry key in memory, for the parser's tests.</summary>
public sealed class InMemoryRegistryNode : IRegistryNode
{
    private readonly List<(string Name, InMemoryRegistryNode Node)> children = [];

    public InMemoryRegistryNode(InMemoryRegistryNode? parent = null)
    {
        Parent = parent;
    }

    public InMemoryRegistryNode? Parent { get; }

    /// <summary>The top of the tree, so a builder chain can go back up.</summary>
    public InMemoryRegistryNode Root => Parent?.Root ?? this;

    public Dictionary<string, object> Values { get; } = [];

    public int Disposals { get; private set; }

    /// <summary>The named child, made on first use; with times, an entry with those FILETIMEs.</summary>
    public InMemoryRegistryNode Child(string name, long? start = null, long? stop = null)
    {
        var node = children.FirstOrDefault(child => child.Name == name).Node;
        if (node is null)
        {
            node = new InMemoryRegistryNode(this);
            children.Add((name, node));
        }
        if (start is { } started)
        {
            node.Values[ConsentStore.StartValue] = started;
        }
        if (stop is { } stopped)
        {
            node.Values[ConsentStore.StopValue] = stopped;
        }
        return node;
    }

    public IReadOnlyList<string> SubKeyNames() => children.Select(child => child.Name).ToList();

    public IRegistryNode? OpenSubKey(string name) => children.FirstOrDefault(child => child.Name == name).Node;

    public object? GetValue(string name) => Values.TryGetValue(name, out var value) ? value : null;

    public void Dispose() => Disposals += 1;
}
