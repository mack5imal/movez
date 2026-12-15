using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Movez.App.Signals;
using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Signals;
using Xunit.Abstractions;

namespace Movez.App.Tests.Signals;

/// <summary>
/// The Windows signal readers against the real registry, the real process table and real window
/// messages, then fed through the real aggregator and coordinator on a manual clock (S7). Only
/// Windows CI runs these; the <c>signals</c> step runs this namespace and prints its narration.
/// </summary>
/// <remarks>
/// Every registry write goes through <see cref="TestRegistry"/>, which refuses any path outside
/// <c>HKCU\Software\Movez.Tests</c>, and the tree is deleted again when each test ends. The fake
/// recorder is a copy of a small system exe renamed to a name only these tests' signature lists.
/// </remarks>
[Collection(TestRegistry.Collection)]
public sealed partial class WindowsSignalsTests : IDisposable
{
    private const string FakeApp = TestRegistry.Microphone + @"\NonPackaged\C:#fake#app.exe";
    private const string RecorderName = "movez-test-recorder.exe";

    private readonly ITestOutputHelper output;
    private readonly List<string> cleanup = [];

    public WindowsSignalsTests(ITestOutputHelper output)
    {
        this.output = output;
        TestRegistry.DeleteAll();
    }

    public void Dispose()
    {
        TestRegistry.DeleteAll();
        foreach (var folder in cleanup)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // A recorder still exiting holds its exe; the temp folder is the runner's to clear.
            }
        }
    }

    // The writer

    [Fact]
    public void testTheWriterRefusesTheRealConsentStore()
    {
        Assert.Throws<InvalidOperationException>(() => TestRegistry.Guard(ConsentStore.MicrophonePath));
        Assert.Throws<InvalidOperationException>(() => TestRegistry.Guard(ConsentStore.MicrophonePath + @"\NonPackaged\C:#fake#app.exe"));
        Assert.Throws<InvalidOperationException>(() => TestRegistry.Guard(@"Software\Movez"));
        Assert.Throws<InvalidOperationException>(() => TestRegistry.Guard(@"Software\Movez.TestsElsewhere\x"));
        Assert.Throws<InvalidOperationException>(() => TestRegistry.Guard(TestRegistry.Root + @"\..\Microsoft\Windows"));
        Assert.Throws<InvalidOperationException>(() => TestRegistry.Guard(TestRegistry.Root + @"\\x"));
        Assert.Throws<InvalidOperationException>(() => TestRegistry.WriteUsage(ConsentStore.MicrophonePath + @"\NonPackaged\C:#fake#app.exe", 1, 0));
        Assert.Equal(FakeApp, TestRegistry.Guard(FakeApp));
        Assert.Equal(@"software\movez.tests\x", TestRegistry.Guard("software/movez.tests/x"));
    }

    // The readers on their own

    [Fact]
    public void testAFakeUsageRecordReadsAsInUseUntilItStops()
    {
        var reader = WindowsSignals.Microphone(TestRegistry.Microphone);
        Assert.False(reader.ConsentStoreInUse(), "nothing written yet");

        TestRegistry.WriteUsage(FakeApp, start: FileTime(DateTimeOffset.UtcNow), stop: 0);
        Assert.True(reader.ConsentStoreInUse());
        Assert.True(reader.IsInUse());
        Say("mic reader: fake record with LastUsedTimeStop=0 reads in use=True");

        TestRegistry.WriteUsage(FakeApp, start: FileTime(DateTimeOffset.UtcNow.AddMinutes(-1)), stop: FileTime(DateTimeOffset.UtcNow));
        Assert.False(reader.ConsentStoreInUse());
        Say("mic reader: fake record with LastUsedTimeStop set reads in use=False");
    }

    [Fact]
    public void testAFakeRecorderProcessReadsAsCapturedUntilItExits()
    {
        var reader = WindowsSignals.Capture(TestSignatures());
        Assert.False(reader.IsCaptured(), "no recorder running yet");

        using var recorder = StartRecorder();
        Assert.True(reader.IsCaptured());
        Assert.Equal("Movez test recorder", reader.MatchedSignature()?.Name);
        Say($"capture reader: {RecorderName} running reads captured=True");

        StopRecorder(recorder);
        Assert.False(reader.IsCaptured());
        Say($"capture reader: {RecorderName} gone reads captured=False");
    }

    // Through the aggregator and the coordinator (S7)

    [Fact]
    public void testABreakDefersThroughAFakeCallAndPlaysWhenItClears()
    {
        var mic = WindowsSignals.Microphone(TestRegistry.Microphone);
        DeferThenPlay(
            "mic",
            mic,
            new QuietCapture(),
            begin: () => TestRegistry.WriteUsage(FakeApp, start: FileTime(DateTimeOffset.UtcNow), stop: 0),
            end: () => TestRegistry.WriteUsage(FakeApp, start: FileTime(DateTimeOffset.UtcNow.AddMinutes(-2)), stop: FileTime(DateTimeOffset.UtcNow)),
            isActive: mic.ConsentStoreInUse);
    }

    [Fact]
    public void testABreakDefersThroughAFakeShareAndPlaysWhenItClears()
    {
        var capture = WindowsSignals.Capture(TestSignatures());
        Process? recorder = null;
        try
        {
            DeferThenPlay(
                "capture",
                new QuietMic(),
                capture,
                begin: () => recorder = StartRecorder(),
                end: () => StopRecorder(recorder!),
                isActive: capture.IsCaptured);
        }
        finally
        {
            if (recorder is not null)
            {
                StopRecorder(recorder);
                recorder.Dispose();
            }
        }
    }

    // Power and session messages

    [Fact]
    public void testPowerAndSessionMessagesReachTheScheduler()
    {
        Wpf.Run(() =>
        {
            var events = new List<SchedulerEvent>();
            var start = DateTimeOffset.UtcNow;
            using var window = new PowerWindow(new PowerMonitor(() => start.AddSeconds(90), () => start, events.Add));
            Say($"power window: registered={window.IsRegistered}");
            Assert.True(window.IsRegistered, "suspend/resume, display state and session notifications all registered");
            // Registering for the display state sends the current state at once; it is not a wake.
            events.Clear();

            SendMessage(window.Handle, PowerMonitor.WmWtsSessionChange, PowerMonitor.WtsSessionLock, IntPtr.Zero);
            SendMessage(window.Handle, PowerMonitor.WmWtsSessionChange, PowerMonitor.WtsSessionUnlock, IntPtr.Zero);
            SendMessage(window.Handle, PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtApmSuspend, IntPtr.Zero);
            SendMessage(window.Handle, PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtApmResumeAutomatic, IntPtr.Zero);
            SendDisplayState(window.Handle, 0);
            SendDisplayState(window.Handle, 1);

            Assert.Equal<SchedulerEvent>(
                [
                    new SchedulerEvent.Lock(),
                    new SchedulerEvent.Unlock(90),
                    new SchedulerEvent.Sleep(),
                    new SchedulerEvent.Wake(90),
                    new SchedulerEvent.Sleep(),
                    new SchedulerEvent.Wake(90),
                ],
                events);
            Say($"power window: {string.Join(", ", events)}");
        });
    }

    [Fact]
    public void testTheRealReadersRunAndTheProbePrintsThem()
    {
        Assert.True(WindowsSignals.Idle().IdleSeconds() >= 0);
        _ = WindowsSignals.Fullscreen().Reading(new HashSet<string>());
        using var probe = new StringWriter();
        Assert.Equal(0, WindowsSignals.Probe(probe));
        var lines = probe.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("probe ok", lines);
        Assert.Equal(SignalProbe.Samples, lines.Count(line => line.StartsWith("idle=", StringComparison.Ordinal)));
        foreach (var line in lines)
        {
            Say($"probe: {line}");
        }
    }

    /// <summary>
    /// Runs the coordinator with one real reader until a full break is a minute and a half away,
    /// starts the fake call or share, and checks the break comes due and waits; then ends it and
    /// checks the break is served.
    /// </summary>
    private void DeferThenPlay(string label, IMicSource mic, ICaptureSource capture, Action begin, Action end, Func<bool> isActive)
    {
        var harness = new SignalsHarness(mic, capture);
        harness.Step();
        var due = harness.Coordinator.Scheduler.Snapshot.NextFullDueAt ?? throw new InvalidOperationException("no full break is scheduled");
        Say($"{label}: start {harness.Clock.Now:HH:mm:ss}, full break due {due:HH:mm:ss}");

        Assert.True(harness.StepUntil(() => harness.Clock.Now >= due.AddSeconds(-90), 4 * 3600));
        Assert.Equal("sitting", harness.State.Name);

        begin();
        Assert.True(isActive(), $"the {label} reader sees the fake");
        Say($"{label}: {harness.Clock.Now:HH:mm:ss} fake started, reader active={isActive()}");

        Assert.True(harness.StepUntil(() => harness.Clock.Now >= due.AddSeconds(60), 600));
        Assert.Equal("suppressed", harness.State.Name);
        Assert.NotNull(harness.Coordinator.Scheduler.Snapshot.DeferredFullDueAt);
        Assert.DoesNotContain(harness.Visited, name => name is "heads_up" or "full_break" or "pending_full");
        Say($"{label}: {harness.Clock.Now:HH:mm:ss} break due at {due:HH:mm:ss} deferred, state={harness.State.Name} deferredFullDue={harness.Coordinator.Scheduler.Snapshot.DeferredFullDueAt:HH:mm:ss}");

        end();
        Assert.False(isActive(), $"the {label} reader sees the fake gone");
        Say($"{label}: {harness.Clock.Now:HH:mm:ss} fake cleared, reader active={isActive()}");

        Assert.True(
            harness.StepUntil(() => harness.State is SchedulerState.HeadsUp or SchedulerState.FullBreak, 900),
            $"the deferred break is served once the {label} clears; ended in {harness.State.Name}");
        Say($"{label}: {harness.Clock.Now:HH:mm:ss} break plays, state={harness.State.Name}");
    }

    private static CaptureSignatures TestSignatures() =>
        new("test only", [new CaptureSignature("Movez test recorder", [], [RecorderName], requireProcessName: false)]);

    /// <summary>
    /// A copy of a system exe that runs for minutes on its own, renamed to the test signature's
    /// name. <c>ping</c> is tried first; <c>cmd</c> running <c>ping</c> stands in if a copied
    /// <c>ping</c> will not run outside System32.
    /// </summary>
    private Process StartRecorder()
    {
        var system = Environment.SystemDirectory;
        (string Exe, string Arguments)[] candidates =
        [
            (Path.Combine(system, "PING.EXE"), "-n 900 127.0.0.1"),
            (Path.Combine(system, "cmd.exe"), "/d /c ping -n 900 127.0.0.1 >nul"),
        ];
        foreach (var (exe, arguments) in candidates)
        {
            var folder = Path.Combine(Path.GetTempPath(), $"movez.tests.{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);
            cleanup.Add(folder);
            var copy = Path.Combine(folder, RecorderName);
            File.Copy(exe, copy);
            var process = Process.Start(new ProcessStartInfo(copy, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            }) ?? throw new InvalidOperationException($"{copy} did not start");
            Thread.Sleep(500);
            if (!process.HasExited)
            {
                Say($"recorder: {Path.GetFileName(exe)} copied to {RecorderName}, pid {process.Id}");
                return process;
            }
            Say($"recorder: a copied {Path.GetFileName(exe)} exited with {process.ExitCode}; trying the next");
            process.Dispose();
        }
        throw new InvalidOperationException("no fake recorder would stay running");
    }

    private static void StopRecorder(Process recorder)
    {
        if (!recorder.HasExited)
        {
            recorder.Kill(entireProcessTree: true);
        }
        recorder.WaitForExit(10_000);

        // A killed process can stay in the system's process list for a moment after it reports
        // exited (CI run 49443977561 read captured=True straight after the kill), so wait until
        // Windows stops listing it; the reader's own answer is still asserted unchanged.
        var name = Path.GetFileNameWithoutExtension(RecorderName);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && Listed(name))
        {
            Thread.Sleep(100);
        }
    }

    private static bool Listed(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var process in processes)
        {
            process.Dispose();
        }
        return processes.Length > 0;
    }

    private static long FileTime(DateTimeOffset at) => at.ToFileTime();

    /// <summary>Narrates to the test output and, when <c>MOVEZ_SIGNALS_LOG</c> names a file, to it, for the CI step log.</summary>
    private void Say(string line)
    {
        output.WriteLine(line);
        if (Environment.GetEnvironmentVariable("MOVEZ_SIGNALS_LOG") is { Length: > 0 } path)
        {
            File.AppendAllText(path, $"{line}{Environment.NewLine}");
        }
    }

    private static void SendDisplayState(IntPtr window, uint state)
    {
        // POWERBROADCAST_SETTING: GUID, DWORD length, DWORD data.
        var setting = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.StructureToPtr(PowerMonitor.ConsoleDisplayState, setting, fDeleteOld: false);
            Marshal.WriteInt32(setting, 16, sizeof(uint));
            Marshal.WriteInt32(setting, 20, unchecked((int)state));
            SendMessage(window, PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtPowerSettingChange, setting);
        }
        finally
        {
            Marshal.FreeHGlobal(setting);
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial IntPtr SendMessage(IntPtr window, int message, nint wParam, IntPtr lParam);

    private sealed class QuietMic : IMicSource
    {
        public bool IsInUse() => false;
    }

    private sealed class QuietCapture : ICaptureSource
    {
        public bool IsCaptured() => false;
    }
}

/// <summary>
/// A coordinator on a manual clock with the signal readers attached, ticked and polled by hand
/// every two seconds as the real timers would. Micro-breaks are off and the hours always on, so the
/// only thing that can happen is the full break under test.
/// </summary>
internal sealed class SignalsHarness
{
    public SignalsHarness(IMicSource mic, ICaptureSource capture)
    {
        var start = new DateTime(2026, 9, 7, 9, 0, 0, DateTimeKind.Unspecified);
        Clock = new ManualClock(new DateTimeOffset(start, TimeZoneInfo.Local.GetUtcOffset(start)));
        var settings = new SettingsStore(new InMemorySettingsBackend())
        {
            WorkingHours = WorkingHours.AlwaysOn,
            MicroEnabled = false,
        };
        var library = LibraryLoader.LoadBundled();
        Coordinator = new AppCoordinator(
            library,
            settings,
            new HistoryStore(new InMemoryHistoryStore()),
            Clock,
            strengthLibrary: StrengthLibraryLoader.LoadBundled(library),
            snapshotStore: new InMemorySnapshotStore(),
            sink: new RecordingEffectSink(),
            timers: new HeldTimers());
        Coordinator.AttachSignals(new ActiveUser(), mic, capture, new NothingFullscreen());
    }

    public ManualClock Clock { get; }

    public AppCoordinator Coordinator { get; }

    public SchedulerState State => Coordinator.Scheduler.State;

    /// <summary>Every state name seen, in order of first sight.</summary>
    public List<string> Visited { get; } = [];

    public void Step()
    {
        Clock.Advance(2);
        Coordinator.Tick();
        if (Coordinator.Aggregator is { IsRunning: true } aggregator)
        {
            aggregator.Poll();
        }
        if (!Visited.Contains(State.Name))
        {
            Visited.Add(State.Name);
        }
    }

    public bool StepUntil(Func<bool> done, double limitSeconds)
    {
        double elapsed = 0;
        while (!done())
        {
            if (elapsed >= limitSeconds)
            {
                return false;
            }
            Step();
            elapsed += 2;
        }
        return true;
    }

    /// <summary>Timers that never fire: the harness polls by hand.</summary>
    private sealed class HeldTimers : Movez.Core.Signals.IRepeatingTimers
    {
        public IDisposable Start(TimeSpan interval, Action tick) => new Held();

        private sealed class Held : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    /// <summary>A user at the keyboard, so the countdown runs and nobody is ever away.</summary>
    private sealed class ActiveUser : IIdleSource
    {
        public double IdleSeconds() => 0;
    }

    private sealed class NothingFullscreen : IFullscreenSource
    {
        public FullscreenReading Reading(IReadOnlySet<string> exceptions) => FullscreenReading.None;
    }
}
