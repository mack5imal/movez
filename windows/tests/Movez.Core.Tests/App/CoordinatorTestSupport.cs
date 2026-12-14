using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.Signals;
using Movez.Core.Tests.Library;
using Movez.Core.Tests.Scheduler;
using Movez.Core.Tests.Settings;

namespace Movez.Core.Tests.App;

using Scheduler = Movez.Core.Scheduler.Scheduler;

/// <summary>
/// Builds a coordinator on a manual clock with isolated settings and history, and drives it the way
/// the real tick timer would. The port of <c>CoordinatorTestSupport.swift</c>.
/// </summary>
public sealed class CoordinatorHarness
{
    private readonly ModeBuilderTable? modeBuilders;

    public CoordinatorHarness(
        WorkingHours? workingHours = null,
        DateTimeOffset? startAt = null,
        ModeBuilderTable? modeBuilders = null,
        Action<SettingsStore>? configure = null)
    {
        Clock = new ManualClock(startAt ?? SchedulerHarness.MondayMorning);
        Defaults = ScratchSettings.Make();
        Settings = new SettingsStore(Defaults)
        {
            WorkingHours = workingHours ?? WorkingHours.Standard,
        };
        configure?.Invoke(Settings);
        History = new HistoryStore(HistoryStore);
        this.modeBuilders = modeBuilders;
        Coordinator = MakeCoordinator(Settings, History);
    }

    public ManualClock Clock { get; }

    public SettingsStore Settings { get; }

    public HistoryStore History { get; }

    public RecordingEffectSink Sink { get; } = new();

    public InMemorySnapshotStore SnapshotStore { get; } = new();

    public InMemoryHistoryStore HistoryStore { get; } = new();

    /// <summary>The settings' own storage, so a relaunch can read the same settings back.</summary>
    public InMemorySettingsBackend Defaults { get; }

    /// <summary>The timers the coordinator is handed: they never fire, since the harness ticks by hand.</summary>
    public ManualRepeatingTimers Timers { get; } = new();

    public AppCoordinator Coordinator { get; private set; }

    public Scheduler Scheduler => Coordinator.Scheduler;

    public SchedulerState State => Coordinator.Scheduler.State;

    public DateTimeOffset Now => Clock.Now;

    /// <summary>
    /// Quits and starts again on the same state file, history file and settings, the way a relaunch
    /// reads them back: the coordinator, the settings and the history are all new objects, and only
    /// what was written survives. Read them through <see cref="Coordinator"/> afterwards:
    /// <see cref="History"/> and <see cref="Settings"/> stay the first launch's.
    /// </summary>
    public void Relaunch()
    {
        Coordinator.Stop();
        Coordinator = MakeCoordinator(new SettingsStore(Defaults), new HistoryStore(HistoryStore));
        Coordinator.ApplyLaunchGap();
    }

    /// <summary>Advances in 2 s ticks.</summary>
    public void Run(double seconds)
    {
        double elapsed = 0;
        while (elapsed < seconds)
        {
            Clock.Advance(2);
            elapsed += 2;
            Coordinator.Tick();
        }
    }

    public bool Run(Func<SchedulerState, bool> predicate, double limit = 4 * 3600)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        double elapsed = 0;
        while (elapsed < limit)
        {
            if (predicate(Coordinator.Scheduler.State))
            {
                return true;
            }
            Clock.Advance(2);
            elapsed += 2;
            Coordinator.Tick();
        }
        return predicate(Coordinator.Scheduler.State);
    }

    /// <summary>Works through every block of the break currently on screen.</summary>
    public void CompleteBreak()
    {
        if (Coordinator.CurrentBreak is not { } current)
        {
            return;
        }
        var remaining = current.TotalBlocks;
        while (remaining > 0 && Coordinator.CurrentBreak is not null)
        {
            Clock.Advance(60);
            Coordinator.NextBlock();
            remaining -= 1;
        }
    }

    private AppCoordinator MakeCoordinator(SettingsStore settings, HistoryStore history) =>
        new(
            RoutineTestSupportLibraries.Library,
            settings,
            history,
            Clock,
            strengthLibrary: RoutineTestSupportLibraries.StrengthLibrary,
            modeBuilders: modeBuilders,
            snapshotStore: SnapshotStore,
            sink: Sink,
            timers: Timers);
}

/// <summary>
/// The bundled libraries every coordinator a test builds is handed: Swift's
/// <c>RoutineTestSupport.library</c> and its <c>strengthLibrary</c> extension.
/// </summary>
public static class RoutineTestSupportLibraries
{
    public static MovementLibrary Library => TestLibraries.BundledMovement;

    public static StrengthLibrary StrengthLibrary => TestLibraries.BundledStrength;
}

/// <summary>What the tests drive the coordinator through on top of its own intents.</summary>
public static class AppCoordinatorTestExtensions
{
    /// <summary>
    /// What the overlay does when the block on screen ends, through the same intents the overlay
    /// calls: the block is recorded by its index, and the last one finishes the break. Production
    /// has no "next block" intent of its own, so the tests drive the path the app actually takes.
    /// </summary>
    public static void NextBlock(this AppCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        if (coordinator.CurrentBreak is not { } current)
        {
            return;
        }
        var index = current.BlockIndex;
        if (current.Routine is { } routine)
        {
            if (index < 0 || index >= routine.Blocks.Count)
            {
                return;
            }
            coordinator.RecordOverlayBlock(routine.Blocks[index], index);
        }
        else
        {
            coordinator.RecordOverlayPart(index);
        }
        if (coordinator.CurrentBreak is not { } after || index < after.TotalBlocks - 1)
        {
            return;
        }
        coordinator.FinishOverlayBreak(
            after.CompletedBlocks,
            after.TotalBlocks,
            Math.Max(0, (int)(coordinator.Clock.Now - after.StartedAt).TotalSeconds));
    }

    /// <summary>
    /// What the debug panel's time-scale buttons do (Swift's <c>DebugViewModel.setTimeScale</c>):
    /// the scale is written to the settings and the coordinator is told, which re-anchors the clock
    /// and re-plans. A stand-in until the debug panel's view model is ported with the UI; the
    /// panel's own refresh only redraws its rows.
    /// </summary>
    public static void SetTimeScale(this AppCoordinator coordinator, double scale)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        coordinator.Settings.DebugTimeScale = scale;
        coordinator.SettingsChanged();
    }
}
