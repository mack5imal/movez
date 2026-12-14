using System.ComponentModel;
using System.Globalization;
using Movez.Core.App;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Signals;

namespace Movez.Core.UI.Settings;

/// <summary>
/// The debug tools: a clock that runs fast, signals that can be held on by hand, and a window into
/// the scheduler.
/// </summary>
/// <remarks>
/// A sleep-or-idle bug in this category of app takes a working day to reproduce. At 60× it takes a
/// minute, and the inspector says what actually happened rather than what should have. The Mac
/// follows the coordinator's <c>objectWillChange</c> at the next turn of the run loop; here the
/// coordinator's <see cref="AppCoordinator.PropertyChanged"/> goes through <c>dispatch</c>, which
/// the app points at its dispatcher and tests leave running inline.
/// </remarks>
public sealed class DebugViewModel : INotifyPropertyChanged
{
    private readonly AppCoordinator coordinator;
    private readonly Action<Action> dispatch;
    private DebugState state = new();
    private PropertyChangedEventHandler? subscription;

    public DebugViewModel(AppCoordinator coordinator, Action<Action>? dispatch = null)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        this.coordinator = coordinator;
        this.dispatch = dispatch ?? (action => action());
        Start();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public DebugState State
    {
        get => state;
        private set
        {
            state = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        }
    }

    /// <summary>Whether the inspector is following the coordinator's publishes.</summary>
    public bool IsActive => subscription is not null;

    /// <summary>
    /// Follows the coordinator, refreshing on every publish. The settings window starts it only
    /// while the Debug section can be seen: the poll count changes on every poll, so a running
    /// inspector republishes every couple of seconds.
    /// </summary>
    public void Start()
    {
        if (subscription is not null)
        {
            return;
        }
        subscription = (_, _) => dispatch(Refresh);
        coordinator.PropertyChanged += subscription;
        Refresh();
    }

    public void Stop()
    {
        if (subscription is null)
        {
            return;
        }
        coordinator.PropertyChanged -= subscription;
        subscription = null;
    }

    public DebugActions Actions => new()
    {
        SetTimeScale = SetTimeScale,
        Fire = Fire,
    };

    // Time scale

    public void SetTimeScale(double scale)
    {
        coordinator.Settings.DebugTimeScale = scale;
        // SettingsChanged re-anchors the clock and re-plans, which is what makes the faster clock
        // take effect without the bout jumping.
        coordinator.SettingsChanged();
        Refresh();
    }

    // Injectors

    public void Fire(SignalInjector injector)
    {
        injector.Hold()?.Apply(coordinator.SignalOverrides);

        if (injector == SignalInjector.FireMicro)
        {
            FireMicroBreak();
        }
        else if (injector.Event(coordinator.Clock.Now, coordinator.SignalOverrides) is { } schedulerEvent)
        {
            coordinator.Inject(schedulerEvent);
        }
        Refresh();
    }

    /// <summary>
    /// The micro-break has no event of its own: it is due when the clock says so, so the debug
    /// button moves the clock's opinion rather than inventing a new path into the state machine.
    /// </summary>
    private void FireMicroBreak()
    {
        coordinator.Scheduler.Snapshot.NextMicroDueAt = coordinator.Clock.Now;
        coordinator.Tick();
    }

    // The inspector

    public void Refresh()
    {
        var scheduler = coordinator.Scheduler;
        var next = new DebugState
        {
            TimeScale = coordinator.Settings.DebugTimeScale,
            Rows = Rows(new InspectorInput(
                scheduler.Snapshot,
                coordinator.Clock.Now,
                scheduler.SnoozesLeft,
                scheduler.PollingRequired,
                coordinator.Aggregator?.PollCount,
                coordinator.SignalOverrides.Summary)),
            Transitions = new ValueList<string>(scheduler.Snapshot.Transitions.NewestFirst.Select(transition => transition.Line())),
        };
        if (next == State)
        {
            return;
        }
        State = next;
    }

    /// <summary>The field labels, kept here so the view and the tests read the same list.</summary>
    public static class Field
    {
        public const string State = "state";
        public const string BoutStartedAt = "bout started";
        public const string LastCompletedBreakAt = "last break";
        public const string NextFullDueAt = "next full";
        public const string NextMicroDueAt = "next micro";
        public const string PauseUntil = "pause until";
        public const string SnoozesLeft = "snoozes left";
        public const string SkipsToday = "skips today";
        public const string DoneToday = "done today";
        public const string SnoozedToday = "snoozed today";
        public const string Polling = "polling";
        public const string AdHocSession = "ad-hoc session";
        public const string Overrides = "overrides";

        public static readonly IReadOnlyList<string> All =
        [
            State, BoutStartedAt, LastCompletedBreakAt, NextFullDueAt, NextMicroDueAt, PauseUntil,
            SnoozesLeft, SkipsToday, DoneToday, SnoozedToday, Polling,
            AdHocSession, Overrides,
        ];
    }

    /// <summary>
    /// Everything the inspector reports, gathered in one value so the rendering is a pure function
    /// of it, which is what lets a fixture draw a populated inspector.
    /// </summary>
    public sealed record InspectorInput(
        SchedulerSnapshot Snapshot,
        DateTimeOffset Now,
        int SnoozesLeft,
        bool Polling,
        int? PollCount,
        string Overrides);

    public static ValueList<InspectorRow> Rows(InspectorInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var snapshot = input.Snapshot;
        return new ValueList<InspectorRow>(
        [
            new InspectorRow(Field.State, snapshot.State.Name),
            new InspectorRow(Field.BoutStartedAt, Time(snapshot.BoutStartedAt)),
            new InspectorRow(Field.LastCompletedBreakAt, Time(snapshot.LastCompletedBreakAt)),
            new InspectorRow(Field.NextFullDueAt, Countdown(snapshot.NextFullDueAt, input.Now)),
            new InspectorRow(Field.NextMicroDueAt, Countdown(snapshot.NextMicroDueAt, input.Now)),
            new InspectorRow(Field.PauseUntil, Time((snapshot.State as SchedulerState.Paused)?.Until)),
            new InspectorRow(Field.SnoozesLeft, Number(input.SnoozesLeft)),
            new InspectorRow(Field.SkipsToday, Number(snapshot.SkipsToday)),
            new InspectorRow(Field.DoneToday, Number(snapshot.DoneToday)),
            new InspectorRow(Field.SnoozedToday, Number(snapshot.SnoozedToday)),
            new InspectorRow(Field.Polling, PollingValue(input.Polling, input.PollCount)),
            new InspectorRow(Field.AdHocSession, snapshot.AdHocSession ? "yes" : "no"),
            new InspectorRow(Field.Overrides, input.Overrides),
        ]);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string PollingValue(bool polling, int? pollCount)
    {
        var onOff = polling ? "on" : "off";
        return pollCount is { } count ? $"{onOff} · {Number(count)} polls" : onOff;
    }

    /// <summary>"09:55:00" in the machine's zone, as the transition log writes its times.</summary>
    private static string Time(DateTimeOffset? date) =>
        date is { } known ? Transition.TimeText(known) : "—";

    /// <summary>"09:55:00 (in 32 min)": the absolute time, and the thing anyone actually wants from it.</summary>
    private static string Countdown(DateTimeOffset? date, DateTimeOffset now)
    {
        if (date is not { } due)
        {
            return "—";
        }
        // Swift's rounded() rounds halves away from zero.
        var minutes = (int)Math.Round(SwiftDate.Interval(due, now) / 60, MidpointRounding.AwayFromZero);
        var relative = minutes >= 0 ? $"in {Number(minutes)} min" : $"{Number(-minutes)} min ago";
        return $"{Transition.TimeText(due)} ({relative})";
    }
}
