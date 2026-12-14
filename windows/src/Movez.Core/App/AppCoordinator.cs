using System.ComponentModel;
using System.Runtime.CompilerServices;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Signals;
using Movez.Core.Strength;

namespace Movez.Core.App;

using Routine = Movez.Core.Routine.Routine;
using Scheduler = Movez.Core.Scheduler.Scheduler;

/// <summary>The break currently on screen, with the break it is serving attached.</summary>
/// <remarks>
/// The mode is the one the break was built in. It is kept with the session, not read from the
/// settings, because a switch while the break is on screen applies from the next one (S13).
/// </remarks>
public sealed record BreakSession(PlannedBreak Planned, BreakMode Mode, DateTimeOffset StartedAt)
{
    public int BlockIndex { get; init; }

    public int CompletedBlocks { get; init; }

    public bool Deferred { get; init; }

    /// <summary>The movement routine, for a Movement break; the overlay shows the others from <see cref="Planned"/>.</summary>
    public Routine? Routine => Planned.Routine;

    public BreakPart? Part => BlockIndex >= 0 && BlockIndex < Planned.Parts.Count ? Planned.Parts[BlockIndex] : null;

    public int TotalBlocks => Planned.Parts.Count;

    public bool IsLastBlock => BlockIndex >= Planned.Parts.Count - 1;
}

/// <summary>How the menu bar presents the scheduler right now.</summary>
public enum MenuMode
{
    [RawValue("sitting")] Sitting,
    [RawValue("paused")] Paused,
    [RawValue("offHours")] OffHours,
    [RawValue("breaking")] Breaking,

    /// <summary>
    /// Nobody is at the desk, or the quiet minute after a wake is still deciding what the absence
    /// meant. Either way the countdown on show belongs to an interval that is not running, so the
    /// menu counts the absence instead.
    /// </summary>
    [RawValue("away")] Away,
}

/// <summary>What the menu bar shows, refreshed on every effect.</summary>
public record struct MenuState
{
    public MenuState()
    {
    }

    public MenuMode Mode { get; set; } = MenuMode.Sitting;

    public int? SecondsUntilBreak { get; set; }

    /// <summary>How long the user has been away, while they are.</summary>
    public int? AwaySeconds { get; set; }

    public DateTimeOffset? NextBreakAt { get; set; }

    public DateTimeOffset? PausedUntil { get; set; }

    /// <summary>The mode the next break will be built in.</summary>
    public BreakMode BreakMode { get; set; } = BreakModeExtensions.Fallback;

    /// <summary>The day letter and "break n of N", for a mode that plans its day.</summary>
    public ModeDayProgress? DayProgress { get; set; }
}

/// <summary>A planned break together with the mode it was built in.</summary>
public sealed record AnnouncedBreak(PlannedBreak Planned, BreakMode Mode);

/// <summary>
/// The one object that ties the pure scheduler to the world: it owns the clock, drives ticks,
/// builds the routine each break will show, records what was done, and publishes the view state
/// every surface binds to.
/// </summary>
/// <remarks>
/// The split with <see cref="Scheduler"/> is deliberate. The scheduler knows about time and state;
/// it does not know what a movement is. The coordinator knows about movements and history; it never
/// decides when a break happens. Block transitions are the clearest case: the overlay records each
/// block through the coordinator, which writes it to history, and the scheduler hears only
/// <c>BreakEnded</c> when the break is over.
/// <para>
/// The Mac class is <c>@MainActor</c>; this one is used from one thread, the UI thread in the app,
/// and the timers it is handed post their ticks back to that thread. It names no UI framework, so
/// whole simulated days run in the core tests on any machine. The Focus filter's intents are left
/// out of the port: Windows has no Focus filter for them to answer.
/// </para>
/// </remarks>
public sealed partial class AppCoordinator : IModeBuildingCoordinator, INotifyPropertyChanged
{
    /// <summary>How often the coordinator asks the scheduler to look at the clock.</summary>
    public const double TickSeconds = 2;

    /// <summary>How often the state file is refreshed while nothing is transitioning.</summary>
    /// <remarks>
    /// The file doubles as the app's proof of life, and transitions alone are far too sparse to
    /// serve as one: a quiet bout with micro-breaks off writes nothing for the best part of an hour.
    /// This must stay comfortably under the smallest away threshold the settings allow (two
    /// minutes, <see cref="SettingsStore.AwayThresholdRange"/>), or a quick relaunch would look like
    /// an absence.
    /// </remarks>
    public const double HeartbeatSeconds = 30;

    /// <summary>The slowest the tick may become, so a 60x debug clock still gets ticks that matter.</summary>
    public const double MinimumTickSeconds = 0.25;

    /// <summary>
    /// While paused or off hours nothing is polled, but something still has to notice when the
    /// pause runs out or the working day opens. That is this timer, not polling.
    /// </summary>
    public const double WakeCheckSeconds = 30;

    /// <summary>
    /// How far in the future a state file's save time may be before it is taken for clock skew
    /// rather than the few seconds two clock reads can disagree by.
    /// </summary>
    public const double ClockSkewToleranceSeconds = 60;

    private MenuState menuState = new();
    private BreakSession? currentBreak;
    private PlannedMicro? currentMicro;
    private HeadsUpInfo? headsUpInfo;
    private ToastInfo? toastInfo;
    private DailyStats todayStats = DailyStats.Empty;
    private PlannedBreak? nextBreakPreview;
    private string? storageProblem;

    /// <summary>The real history, state store and scheduler state, put aside while the debug clock runs fast.</summary>
    private RealWorld? realWorld;

    /// <summary>The scale the clock and the timers were last set to.</summary>
    private double appliedTimeScale = 1;
    private IEffectSink sink;
    private readonly IRepeatingTimers timers;
    private IDisposable? tickTimer;
    private IDisposable? wakeCheckTimer;

    /// <summary>How long the app was not running, measured at launch and spent once by <see cref="ApplyLaunchGap"/>.</summary>
    private int? launchGapSeconds;

    /// <summary>
    /// Whether the monitors were last told to run, so <see cref="Deliver"/> can notice a state that
    /// needs them without an effect having said so.
    /// </summary>
    private bool pollingActive = true;

    /// <summary>The newest transition already written to the log.</summary>
    private Transition? lastLoggedTransition;

    public AppCoordinator(
        MovementLibrary library,
        SettingsStore settings,
        HistoryStore history,
        IClock clock,
        StrengthLibrary? strengthLibrary = null,
        ModeBuilderTable? modeBuilders = null,
        ISnapshotStore? snapshotStore = null,
        IEffectSink? sink = null,
        IRepeatingTimers? timers = null)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(clock);
        Library = library;
        StrengthLibrary = strengthLibrary;
        ModeBuilders = modeBuilders ?? ModeBuilderTable.Standard(strengthLibrary, library);
        CrossModeUsage = strengthLibrary is null ? null : new CrossModeUsage(library, strengthLibrary);
        Settings = settings;
        History = history;
        Clock = clock;
        SnapshotStore = snapshotStore;
        this.sink = sink ?? new NoopEffectSink();
        this.timers = timers ?? SynchronizationContextTimers.Shared;
        Builder = new RoutineBuilder(library);
        MicroBuilder = new MicroBreakBuilder(library);

        var config = settings.SchedulerConfig;
        if (Restore(snapshotStore) is { } restored)
        {
            var snapshot = restored;
            // `BoutStartedAt` is the fallback for a file written before Movez recorded when it
            // saved. It is always earlier than the real save, so the first launch on this build
            // over-states the gap rather than under-stating it, which under a policy that only ever
            // moves the countdown outwards is the harmless direction to be wrong in.
            var aliveAt = snapshot.SavedAt ?? snapshot.BoutStartedAt;
            snapshot.SavedAt = null;
            if (aliveAt > clock.Now.AddSeconds(ClockSkewToleranceSeconds))
            {
                // Saved by a clock that ran ahead of this one: an earlier build's debug scale, or a
                // clock set back by hand. Its due times are hours away and its gap measures as
                // nothing, so nothing in it can be trusted; the session starts fresh.
                MovezLog.StoreError("state was saved in the future, starting fresh");
                Scheduler = new Scheduler(config, clock.Now);
            }
            else
            {
                launchGapSeconds = Math.Max(0, (int)(clock.Now - aliveAt).TotalSeconds);
                Scheduler = new Scheduler(snapshot, config);
            }
        }
        else
        {
            Scheduler = new Scheduler(config, clock.Now);
        }
        RoutinesDayKey = DayKey.Key(clock.Now, config.Calendar.TimeZone);
        pollingActive = Scheduler.PollingRequired;
        // A restored log was written to the log the first time round.
        var transitions = Scheduler.Snapshot.Transitions.Transitions;
        lastLoggedTransition = transitions.Count > 0 ? transitions[^1] : null;
        RefreshPublished();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // Published view state. Written only by the coordinator's own partials; the UI reads it. Each
    // write raises PropertyChanged, as a write to a Swift @Published property fires whatever the
    // value, which is why RefreshPublished guards its own writes.

    public MenuState MenuState
    {
        get => menuState;
        set => Publish(ref menuState, value);
    }

    public BreakSession? CurrentBreak
    {
        get => currentBreak;
        set => Publish(ref currentBreak, value);
    }

    /// <summary>
    /// A break that sleep or a locked screen cut short, kept so the one that resumes is the same
    /// break rather than a fresh routine at block zero.
    /// </summary>
    public BreakSession? InterruptedSession { get; set; }

    public PlannedMicro? CurrentMicro
    {
        get => currentMicro;
        set => Publish(ref currentMicro, value);
    }

    /// <summary>The mode the micro-break on screen was built in.</summary>
    public BreakMode? CurrentMicroMode { get; set; }

    public HeadsUpInfo? HeadsUpInfo
    {
        get => headsUpInfo;
        set => Publish(ref headsUpInfo, value);
    }

    public ToastInfo? ToastInfo
    {
        get => toastInfo;
        set => Publish(ref toastInfo, value);
    }

    public DailyStats TodayStats
    {
        get => todayStats;
        set => Publish(ref todayStats, value);
    }

    public PlannedBreak? NextBreakPreview
    {
        get => nextBreakPreview;
        set => Publish(ref nextBreakPreview, value);
    }

    /// <summary>
    /// Why nothing is being saved, when the stores could not be opened at launch. The menu shows
    /// it, because otherwise the app looks normal and loses the whole session at quit.
    /// </summary>
    public string? StorageProblem
    {
        get => storageProblem;
        set => Publish(ref storageProblem, value);
    }

    public IClock Clock { get; }

    public MovementLibrary Library { get; }

    /// <summary>
    /// Null where no strength library was supplied, as in tests that never use Strength mode; the
    /// mode then serves Movement breaks rather than none.
    /// </summary>
    public StrengthLibrary? StrengthLibrary { get; }

    public ModeBuilderTable ModeBuilders { get; }

    /// <summary>How a strength move served today rules out its movement-library counterpart (S8).</summary>
    public CrossModeUsage? CrossModeUsage { get; }

    /// <summary>
    /// The history in use. While the debug clock runs fast this is a scratch copy, so nothing
    /// stamped in scaled time reaches the real record.
    /// </summary>
    public HistoryStore History { get; private set; }

    public SettingsStore Settings { get; }

    public RoutineBuilder Builder { get; }

    public MicroBreakBuilder MicroBuilder { get; }

    public Scheduler Scheduler { get; set; }

    /// <summary>Where the state is written. While the debug clock runs fast this is a scratch store.</summary>
    public ISnapshotStore? SnapshotStore { get; private set; }

    /// <summary>The signal monitors, attached at launch and absent in tests.</summary>
    public SignalAggregator? Aggregator { get; set; }

    /// <summary>Debug values held in front of the real sources. Empty unless an injector is pressed.</summary>
    public SignalOverrides SignalOverrides { get; } = new();

    /// <summary>How often the tick timer fires, while it runs; null when it does not.</summary>
    public double? TickInterval { get; private set; }

    /// <summary>
    /// When the state file was last written, so the heartbeat knows whether it is due. Written by
    /// <see cref="PersistSnapshot"/>.
    /// </summary>
    public DateTimeOffset? LastPersistAt { get; set; }

    /// <summary>
    /// Breaks already put on screen today, so the builders can avoid repeats and know whether
    /// balance has been covered.
    /// </summary>
    public List<PlannedBreak> BreaksToday { get; } = [];

    public string RoutinesDayKey { get; set; }

    public IReadOnlySet<string> LastMicroIds { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// The break the menu is currently advertising, kept so the overlay serves exactly what the
    /// menu promised. Rebuilt whenever anything it depends on moves.
    /// </summary>
    public (string Key, PlannedBreak Planned)? CachedPreview { get; set; }

    /// <summary>
    /// The break a heads-up on screen announced, in the mode it was built in. The full break that
    /// follows serves this one, even if the mode changed while the heads-up was up.
    /// </summary>
    public AnnouncedBreak? HeadsUpBreak { get; set; }

    /// <summary>
    /// A heads-up's break, kept for the rest of the effects that dismissed it, so that a snooze or
    /// skip records the break it turned away.
    /// </summary>
    public AnnouncedBreak? DismissedHeadsUpBreak { get; set; }

    /// <summary>
    /// The day's progress the menu shows, refreshed with the preview rather than on every tick,
    /// because the planner reads the whole break history.
    /// </summary>
    public ModeDayProgress? DayProgress { get; set; }

    /// <summary>The active mode's builder.</summary>
    public IModeBreakBuilding ActiveModeBuilder => ModeBuilders.Builder(Settings.Mode.RawValue());

    // IModeBuildingCoordinator: what the mode builders read, as Swift's read the coordinator.

    string IModeBuildingCoordinator.SchedulerDayKey => Scheduler.Snapshot.DayKey;

    int IModeBuildingCoordinator.SchedulerMicroEmphasisIndex => Scheduler.Snapshot.MicroEmphasisIndex;

    TimeZoneInfo IModeBuildingCoordinator.CalendarTimeZone => Settings.SchedulerConfig.Calendar.TimeZone;

    /// <summary>
    /// A state file that will not parse is not worth crashing over (the day simply starts fresh),
    /// but it is worth saying so somewhere a developer can find it. Valid JSON of the wrong shape
    /// surfaces as InvalidOperationException or FormatException from System.Text.Json.Nodes, so
    /// those start fresh too, as Swift's restore does for every error.
    /// </summary>
    public static SchedulerSnapshot? Restore(ISnapshotStore? store)
    {
        if (store is null)
        {
            return null;
        }
        try
        {
            return store.Load();
        }
        catch (Exception error) when (error is PersistenceException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            MovezLog.StoreError($"state could not be read, starting fresh: {error.Message}");
            return null;
        }
    }

    // Lifecycle

    /// <summary>Attaches the UI sinks. Called once at launch, after the coordinator exists.</summary>
    public void Register(IEffectSink effectSink) => sink = effectSink;

    /// <summary>Starts the timers. Head-less command-line runs never call this.</summary>
    public void Start()
    {
        ApplyTimeScale();
        // Before the timers: a tick that ran first could fire a break off a due time that belongs
        // to a session which ended whenever the app went down.
        ApplyLaunchGap();
        RestartTimers();
        RefreshPublished();
    }

    /// <summary>Hands the scheduler the stretch the app was not running for. Spent once, at launch.</summary>
    public void ApplyLaunchGap()
    {
        try
        {
            if (launchGapSeconds is { } seconds)
            {
                Deliver(Scheduler.ApplyLaunchGap(seconds, Clock.Now));
            }
        }
        finally
        {
            launchGapSeconds = null;
        }
    }

    /// <summary>
    /// Wires the signal monitors in, each behind the debug overrides. The app hands in the Windows
    /// readers; tests drive the scheduler directly and never call this.
    /// </summary>
    public void AttachSignals(IIdleSource idle, IMicSource mic, ICaptureSource capture, IFullscreenSource fullscreen)
    {
        var aggregator = new SignalAggregator(
            new OverridingIdleSource(idle, SignalOverrides),
            new OverridingMicSource(mic, SignalOverrides),
            new OverridingCaptureSource(capture, SignalOverrides),
            new OverridingFullscreenSource(fullscreen, SignalOverrides),
            Clock,
            Settings,
            Inject,
            SignalOverrides,
            timers);
        Aggregator = aggregator;
        aggregator.SetPolling(Scheduler.PollingRequired);
    }

    /// <summary>
    /// A power or session event from the platform: sleep, wake, lock or unlock. A wake or an unlock
    /// is a real wake, which the aggregator notes so its own tick-gap check does not report it twice.
    /// </summary>
    public void PowerEvent(SchedulerEvent schedulerEvent)
    {
        if (schedulerEvent is SchedulerEvent.Wake or SchedulerEvent.Unlock)
        {
            Aggregator?.NoteRealWake(Clock.Now);
        }
        Inject(schedulerEvent);
    }

    /// <summary>When the signals were last polled, or now when they never were: the power monitor's last activity.</summary>
    public DateTimeOffset LastActivity => Aggregator?.LastPollAt ?? Clock.Now;

    public void Stop()
    {
        Aggregator?.Stop();
        tickTimer?.Dispose();
        tickTimer = null;
        TickInterval = null;
        wakeCheckTimer?.Dispose();
        wakeCheckTimer = null;
    }

    /// <summary>One pass of the clock. Exposed so the tests can drive a whole day in milliseconds.</summary>
    public void Tick()
    {
        Deliver(Scheduler.Handle(new SchedulerEvent.Tick(), Clock.Now));
        // Nothing is written while paused or off hours: there is no session to be alive in, and a
        // gap in those states is ignored anyway.
        if (Scheduler.PollingRequired
            && (Clock.Now - (LastPersistAt ?? DateTimeOffset.MinValue)).TotalSeconds >= HeartbeatSeconds)
        {
            Deliver([new SchedulerEffect.Persist()]);
        }
        // The countdown in the menu bar moves every tick even when no effect fires.
        MenuState = MakeMenuState(Clock.Now);
    }

    /// <summary>Sends any event straight through: the path the debug injectors use.</summary>
    public void Inject(SchedulerEvent schedulerEvent) => Deliver(Scheduler.Handle(schedulerEvent, Clock.Now));

    /// <summary>Pushes the current settings into the scheduler without disturbing the sitting bout.</summary>
    public void SettingsChanged()
    {
        ApplyTimeScale();
        InvalidatePreview();
        var config = Settings.SchedulerConfig;
        config.BreakSeconds = PreviewNextBreak(Clock.Now).PlannedSeconds;
        Deliver(Scheduler.Handle(new SchedulerEvent.SettingsChanged(config), Clock.Now));
    }

    /// <summary>Sets the clock and the timers to the debug scale, and swaps the stores when it crosses 1x.</summary>
    /// <remarks>
    /// Everything that happens while the clock runs fast is stamped in a future that never comes,
    /// so it goes to scratch: a copy of the history and an in-memory state store. Back at 1x the
    /// clock snaps to the wall, the real stores and the scheduler state from before come back, and
    /// the countdown starts again from now (DECISIONS 85).
    /// </remarks>
    private void ApplyTimeScale()
    {
        var scale = Math.Max(1, Settings.DebugTimeScale);
        if (scale == appliedTimeScale)
        {
            return;
        }
        var wasScaled = appliedTimeScale > 1;
        appliedTimeScale = scale;
        if (!wasScaled && scale > 1)
        {
            EnterScratch();
        }
        if (Clock is SystemClock systemClock)
        {
            systemClock.TimeScale = scale;
        }
        if (wasScaled && scale == 1)
        {
            LeaveScratch();
        }
        Aggregator?.RestartIfRunning();
        if (tickTimer is not null || wakeCheckTimer is not null)
        {
            RestartTimers();
        }
    }

    private void EnterScratch()
    {
        realWorld = new RealWorld(History, SnapshotStore, Scheduler.Snapshot);
        History = new HistoryStore(History.Data.Copy(), calendar: Settings.SchedulerConfig.Calendar);
        SnapshotStore = new InMemorySnapshotStore();
    }

    private void LeaveScratch()
    {
        // Whatever is on screen belongs to the scaled run; it is taken down while the scratch
        // stores are still the ones it would write to.
        Deliver(Scheduler.DismissSurfaces(Clock.Now));
        if (realWorld is not { } real)
        {
            return;
        }
        realWorld = null;
        History = real.History;
        SnapshotStore = real.SnapshotStore;
        Scheduler = new Scheduler(real.Snapshot, Scheduler.Config);
        InvalidatePreview();
        if (Scheduler.State is SchedulerState.Paused or SchedulerState.OffHours)
        {
            // A pause or off hours ends at a time the real clock still keeps.
            Deliver([new SchedulerEffect.Persist(), new SchedulerEffect.MenuRefresh()]);
        }
        else
        {
            Deliver(Scheduler.StartFreshSession(Clock.Now, reason: "debug clock back to real time"));
        }
    }

    // Timers

    private void RestartTimers()
    {
        tickTimer?.Dispose();
        tickTimer = null;
        wakeCheckTimer?.Dispose();
        wakeCheckTimer = null;

        if (Scheduler.PollingRequired)
        {
            var scale = Math.Max(1, Settings.DebugTimeScale);
            var interval = Math.Max(MinimumTickSeconds, TickSeconds / scale);
            TickInterval = interval;
            tickTimer = timers.Start(TimeSpan.FromSeconds(interval), Tick);
        }
        else
        {
            TickInterval = null;
            wakeCheckTimer = timers.Start(TimeSpan.FromSeconds(WakeCheckSeconds), Tick);
        }
    }

    // Effect delivery

    public void Deliver(IReadOnlyList<SchedulerEffect> effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        if (effects.Count == 0)
        {
            return;
        }
        var pollingChanged = false;
        try
        {
            foreach (var planned in effects)
            {
                var effect = AttachingBreak(planned);
                Apply(effect);
                if (effect is SchedulerEffect.PollingChanged)
                {
                    pollingChanged = true;
                }
                sink.Apply(effect, this);
            }
            // The kept session is only good while the scheduler still holds the interruption it
            // belongs to. A wake after the break's planned end settles the interruption without
            // starting a break, and a session kept past that point would stand in for the next
            // break in the preview, the break length and the next start.
            if (Scheduler.Snapshot.InterruptedBreak is null)
            {
                InterruptedSession = null;
            }
            LogNewTransitions();
            // Whether the monitors run is a fact about the state the scheduler is in, not about
            // which effects it remembered to emit on the way there. A wake that took the scheduler
            // out of off hours without `PollingChanged` used to leave them stopped in a state that
            // needs them.
            if (Scheduler.PollingRequired != pollingActive)
            {
                if (!pollingChanged)
                {
                    Aggregator?.SetPolling(Scheduler.PollingRequired);
                }
                pollingChanged = true;
            }
            pollingActive = Scheduler.PollingRequired;
            if (pollingChanged && (tickTimer is not null || wakeCheckTimer is not null))
            {
                RestartTimers();
            }
            RefreshPublished();
        }
        finally
        {
            DismissedHeadsUpBreak = null;
        }
    }

    /// <summary>Writes each transition the scheduler has just made to the log.</summary>
    /// <remarks>
    /// The snapshot keeps only the last twenty, which a flapping microphone uses up within the
    /// hour; the log keeps days, which is what an overnight sleep bug needs to be read.
    /// </remarks>
    private void LogNewTransitions()
    {
        var transitions = Scheduler.Snapshot.Transitions.Transitions;
        var start = transitions.Count;
        while (start > 0 && transitions[start - 1] != lastLoggedTransition)
        {
            start--;
        }
        for (var index = start; index < transitions.Count; index++)
        {
            var transition = transitions[index];
            MovezLog.SchedulerNotice($"{transition.From.Name} → {transition.To.Name} ({transition.Reason})");
        }
        lastLoggedTransition = transitions.Count > 0 ? transitions[^1] : null;
    }

    /// <summary>Republishes what an effect may have changed.</summary>
    /// <remarks>
    /// Each assignment is guarded: a published property notifies on every write, equal or not, and
    /// unconditional writes here wake every view model several times for one event.
    /// </remarks>
    public void RefreshPublished()
    {
        var now = Clock.Now;
        var stats = History.Stats(now);
        if (stats != TodayStats)
        {
            TodayStats = stats;
        }
        var preview = PreviewNextBreak(now);
        if (!Equals(preview, NextBreakPreview))
        {
            NextBreakPreview = preview;
        }
        DayProgress = ActiveModeBuilder.DayProgress(this, now);
        SyncBreakLength(preview);
        MenuState = MakeMenuState(now);
    }

    /// <summary>Tells the scheduler how long the break it will start next runs.</summary>
    /// <remarks>
    /// The length goes in through the config whenever the preview changes, rather than with the
    /// start of the break, because the scheduler starts a break on its own clock (the heads-up
    /// running out) and has the length to hand when it does; and it goes in through its own event
    /// rather than <c>SettingsChanged</c>, which persists and redraws for a change the user made.
    /// The preview is the break on screen while there is one, so a running break's "done at half"
    /// is measured against that break, not the one after it.
    /// </remarks>
    private void SyncBreakLength(PlannedBreak preview)
    {
        if (Scheduler.Config.BreakSeconds == preview.PlannedSeconds)
        {
            return;
        }
        Deliver(Scheduler.Handle(new SchedulerEvent.BreakLength(preview.PlannedSeconds), Clock.Now));
    }

    /// <summary>Throws the cached preview away, so the next read rebuilds it against current settings.</summary>
    public void InvalidatePreview() => CachedPreview = null;

    private void Publish<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>What a scaled debug run puts aside.</summary>
    private sealed record RealWorld(HistoryStore History, ISnapshotStore? SnapshotStore, SchedulerSnapshot Snapshot);
}
