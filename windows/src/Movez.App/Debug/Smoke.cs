using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Signals;
using Movez.Core.UI.Settings;

namespace Movez.App.Debug;

/// <summary>
/// The scripted end-to-end session Windows CI runs against a scratch data folder (DECISIONS 120), in two halves,
/// because a process may not start another (<c>SecurityAndCopyTests</c>) and the CI step does the
/// relaunching:
/// <list type="number">
/// <item><c>--smoke --data-dir &lt;folder&gt;</c> launches the real shell on a fast clock, accepts
/// the notice, forces a full break through the debug injector, lets the overlay run it to the end,
/// and quits once the state is saved.</item>
/// <item><c>--smoke-relaunch --data-dir &lt;folder&gt;</c> launches again in the same folder,
/// checks the break's history record and the resumed scheduler state, then waits as the running app
/// until a second, ordinary launch asks it to open its flyout, and quits.</item>
/// </list>
/// Each step is one line on standard output and, with <c>--out</c>, in that file; the exit code is
/// 0 when every step passed and 1 at the first that did not.
/// </summary>
internal sealed class Smoke
{
    /// <summary>How much faster than real time the session's clock runs, so a five-minute break takes seconds.</summary>
    public const double TimeScale = 30;

    /// <summary>The line the relaunch prints when the CI step may start the second instance.</summary>
    public const string WaitingLine = "smoke: waiting for a second instance";

    private static readonly TimeSpan BreakTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan SecondInstanceTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private readonly LaunchArguments arguments;
    private readonly string dataDirectory;
    private readonly TextWriter? file;
    private Application? application;
    private AppShell? shell;
    private int exitCode;

    private Smoke(LaunchArguments arguments, string dataDirectory, TextWriter? file)
    {
        this.arguments = arguments;
        this.dataDirectory = dataDirectory;
        this.file = file;
    }

    /// <summary>Runs whichever half <paramref name="arguments"/> asks for.</summary>
    public static int Run(LaunchArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.DataDir is not { Length: > 0 } dataDir)
        {
            Console.Out.WriteLine("smoke: FAIL --data-dir is required for the scripted session");
            return 1;
        }
        var directory = MovezPaths.DataDirectory(dataDir);
        // Shared, because the CI step reads the log while the relaunch is still writing it.
        using var file = arguments.Out is { Length: > 0 } path
            ? new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true }
            : null;
        var smoke = new Smoke(arguments, directory, file);
        return arguments.SmokeRelaunch ? smoke.RunRelaunch() : smoke.RunSession();
    }

    // The first half

    private int RunSession()
    {
        Log($"session in {dataDirectory} at {TimeScale.ToString(CultureInfo.InvariantCulture)}x");
        using var instance = SingleInstance.Acquire(arguments.DataDir);
        if (instance is null)
        {
            return Fail("another Movez already holds this data folder");
        }
        var origin = DateTimeOffset.Now;
        return RunApplication(new AppShellOptions
        {
            Clock = () => new ScaledClock(origin, TimeScale),
            AttachSignals = false,
            LaunchAtLogin = new FakeLaunchAtLogin(),
            FatalPresenter = new LoggingFatalPresenter(this),
            Log = Log,
        }, SessionSteps);
    }

    private void SessionSteps(AppShell app)
    {
        if (!app.Launch())
        {
            Finish(Fail("the shell did not launch"));
            return;
        }
        Log($"tray icon added: {Yes(app.Tray?.IsAdded == true)}");
        if (!app.AwaitingNotice || app.NoticeWindow.ViewModel is not { } notice)
        {
            Finish(Fail("a fresh data folder did not ask for the notice"));
            return;
        }
        Log($"notice window open: {Yes(app.NoticeWindow.IsOpen)}");
        notice.EndReached();
        notice.Agree();
        if (app.Coordinator is not { } coordinator || app.Settings?.AcceptedNoticeVersion is not { } version)
        {
            Finish(Fail("accepting the notice did not start the coordinator"));
            return;
        }
        Log($"notice accepted (version {version})");

        // The debug path: the injector the Settings window's debug section fires.
        var debug = new DebugViewModel(coordinator);
        debug.Fire(SignalInjector.FireFullBreak);
        debug.Stop();
        if (coordinator.CurrentBreak is not { } session)
        {
            Finish(Fail("firing a full break did not start one"));
            return;
        }
        var overlay = app.OverlaySink?.Controller;
        Log($"break forced: {session.TotalBlocks} blocks, overlay on {overlay?.WindowCount ?? 0} screen(s)");

        var deadline = DateTimeOffset.Now + BreakTimeout;
        Poll(() =>
        {
            if (coordinator.CurrentBreak is not null)
            {
                if (DateTimeOffset.Now > deadline)
                {
                    Finish(Fail($"the break did not finish within {BreakTimeout.TotalMinutes} minutes"));
                    return true;
                }
                return false;
            }
            var records = coordinator.History.BreakRecords;
            var record = records.Count > 0 ? records[^1] : null;
            if (record is null || record.Outcome != BreakResult.Done)
            {
                Finish(Fail($"the break ended without a done record ({record?.Outcome.RawValue() ?? "none"})"));
                return true;
            }
            Log($"break completed: {record.Outcome.RawValue()}, {record.CompletedBlocks}/{record.TotalBlocks} blocks");
            QuitWhenSaved(coordinator);
            return true;
        });
    }

    /// <summary>Quits once the state file holds the finished break, so the relaunch has something to resume.</summary>
    private void QuitWhenSaved(AppCoordinator coordinator)
    {
        coordinator.Deliver([new SchedulerEffect.Persist()]);
        var saved = AppCoordinator.Restore(new FileSnapshotStore(Path.Combine(dataDirectory, MovezPaths.StateFileName)));
        if (saved is not { } snapshot)
        {
            Finish(Fail("no state was saved"));
            return;
        }
        Log($"quit: state saved with {snapshot.Transitions.Transitions.Count} transitions, history has {coordinator.History.BreakRecords.Count} break record(s)");
        Finish(0);
    }

    // The second half

    private int RunRelaunch()
    {
        Log($"relaunch in {dataDirectory}");
        var saved = AppCoordinator.Restore(new FileSnapshotStore(Path.Combine(dataDirectory, MovezPaths.StateFileName)));
        if (saved is not { } snapshot)
        {
            return Fail("the first half left no state to resume");
        }
        using var instance = SingleInstance.Acquire(arguments.DataDir);
        if (instance is null)
        {
            return Fail("another Movez already holds this data folder");
        }
        // The first half's clock ran fast, so its state was saved ahead of the wall. The relaunch
        // carries on from there at real speed, as a relaunch moments after quitting would.
        var savedAt = snapshot.SavedAt ?? snapshot.BoutStartedAt;
        var origin = savedAt.AddSeconds(1) > DateTimeOffset.Now ? savedAt.AddSeconds(1) : DateTimeOffset.Now;
        var savedTransitions = snapshot.Transitions.Transitions;
        return RunApplication(new AppShellOptions
        {
            Clock = () => new ScaledClock(origin, 1),
            AttachSignals = false,
            LaunchAtLogin = new FakeLaunchAtLogin(),
            FatalPresenter = new LoggingFatalPresenter(this),
            Log = Log,
        }, app => RelaunchSteps(app, instance, savedTransitions));
    }

    private void RelaunchSteps(AppShell app, SingleInstance instance, Movez.Core.Library.ValueList<Transition> savedTransitions)
    {
        if (!app.Launch())
        {
            Finish(Fail("the shell did not launch"));
            return;
        }
        if (app.AwaitingNotice || app.Coordinator is not { } coordinator)
        {
            Finish(Fail("the relaunch asked for the notice again"));
            return;
        }
        Log("relaunch: notice already accepted, coordinator started");
        var record = coordinator.History.BreakRecords.LastOrDefault(each => each.Outcome == BreakResult.Done);
        if (record is null)
        {
            Finish(Fail("the relaunch found no done break in the history"));
            return;
        }
        Log($"relaunch found the history record: {record.Outcome.RawValue()} {record.BreakKind.RawValue()} break, {record.CompletedBlocks}/{record.TotalBlocks} blocks");
        var resumed = coordinator.Scheduler.Snapshot.Transitions.Transitions;
        var kept = savedTransitions.Count > 0 && resumed.Any(each => each.Id == savedTransitions[^1].Id);
        if (!kept)
        {
            Finish(Fail("the relaunch did not resume the saved scheduler state"));
            return;
        }
        Log($"relaunch resumed the snapshot: {resumed.Count} transitions, last saved \"{savedTransitions[^1].Reason}\" kept; state {coordinator.Scheduler.State.Name}");
        if (app.Tray is not { } tray)
        {
            Finish(Fail("the relaunch has no tray icon"));
            return;
        }
        // Whether the shell took the icon depends on the desktop having a taskbar; what this run
        // proves is that there is never a second one.
        Log($"tray icon added: {Yes(tray.IsAdded)} ({tray.AddCount} add)");

        var asked = false;
        instance.Listen(() => _ = app.Flyout?.Dispatcher.BeginInvoke(() =>
        {
            if (asked)
            {
                return;
            }
            asked = true;
            app.OpenFlyout();
            var flyoutOpen = app.Flyout?.OpenCount > 0;
            Log($"second instance asked this one to open its flyout: flyout opened {Yes(flyoutOpen)}; tray icons added by this app {tray.AddCount}");
            Finish(flyoutOpen && tray.AddCount <= 1 ? 0 : Fail("the flyout did not open or a second icon was added"));
        }));
        Log(WaitingLine["smoke: ".Length..]);
        var deadline = DateTimeOffset.Now + SecondInstanceTimeout;
        Poll(() =>
        {
            if (asked)
            {
                return true;
            }
            if (DateTimeOffset.Now > deadline)
            {
                Finish(Fail("no second instance asked within two minutes"));
                return true;
            }
            return false;
        });
    }

    // Plumbing

    private int RunApplication(AppShellOptions options, Action<AppShell> steps)
    {
        application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var made = new AppShell(arguments, options);
        shell = made;
        application.Startup += (_, _) =>
        {
            try
            {
                steps(made);
            }
            catch (Exception error) when (error is InvalidOperationException or IOException or ArgumentException or UnauthorizedAccessException)
            {
                Finish(Fail($"{error.GetType().Name}: {error.Message}"));
            }
        };
        _ = application.Run();
        Log(exitCode == 0 ? "PASS" : "FAIL");
        return exitCode;
    }

    /// <summary>Calls <paramref name="step"/> on the UI thread every quarter second until it returns true.</summary>
    private static void Poll(Func<bool> step)
    {
        var timer = new DispatcherTimer { Interval = PollInterval };
        timer.Tick += (_, _) =>
        {
            if (step())
            {
                timer.Stop();
            }
        };
        timer.Start();
    }

    private void Finish(int code)
    {
        exitCode = code;
        shell?.Dispose();
        application?.Shutdown(code);
    }

    private int Fail(string reason)
    {
        Log("FAIL " + reason);
        return 1;
    }

    private void Log(string line)
    {
        var text = "smoke: " + line;
        Console.Out.WriteLine(text);
        Console.Out.Flush();
        file?.WriteLine(text);
    }

    private static string Yes(bool value) => value ? "yes" : "no";

    /// <summary>Wall time running <see cref="Scale"/> times faster from <see cref="Origin"/>, without the debug scale's switch to scratch stores.</summary>
    /// <remarks>
    /// The Settings window's time scale sends everything to scratch stores (DECISIONS 85), which is
    /// right for a person trying things out and wrong here, where what was written is the point.
    /// </remarks>
    private sealed class ScaledClock(DateTimeOffset origin, double scale) : IClock
    {
        private readonly DateTimeOffset realOrigin = DateTimeOffset.Now;

        public DateTimeOffset Origin => origin;

        public double Scale => scale;

        public DateTimeOffset Now => origin.AddSeconds((DateTimeOffset.Now - realOrigin).TotalSeconds * scale);
    }

    private sealed class LoggingFatalPresenter(Smoke smoke) : IFatalPresenter
    {
        public void PresentFatal(Exception failure)
        {
            ArgumentNullException.ThrowIfNull(failure);
            _ = smoke.Fail("fatal: " + failure.Message);
        }
    }
}
