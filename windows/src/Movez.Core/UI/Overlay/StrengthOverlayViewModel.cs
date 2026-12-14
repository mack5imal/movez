using System.ComponentModel;
using Movez.Core.Audio;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.Overlay;

using Kind = StrengthSessionTimeline.Kind;
using KindCase = StrengthSessionTimeline.Kind.KindCase;
using TimelineEvent = StrengthSessionTimeline.TimelineEvent;

/// <summary>
/// Drives the overlay for a strength break or an end-range break: one tick a second, rendered from
/// a <see cref="StrengthSessionTimeline"/>.
/// </summary>
/// <remarks>
/// The timeline decides where the break is; this turns that into what the overlay draws and plays
/// the two chimes a strength break has, one as a set ends and one as a per-side move changes side.
/// The rep meter is silent: a sound every three seconds would be a metronome, not a cue. An
/// end-range break keeps the movement break's chime as each block appears. Neither has an end
/// screen: when the last segment ends the session closes and the overlay dismisses itself.
///
/// It is a sibling of <see cref="OverlayViewModel"/> rather than a mode of it, so a Movement
/// break's flow is left exactly as it was. Swift's <c>handleKey(_:)</c> maps macOS key codes, so
/// the port leaves keys to the window, which calls <see cref="Done"/> for Space, → and Return.
/// </remarks>
public sealed class StrengthOverlayViewModel : INotifyPropertyChanged
{
    private readonly IClock clock;
    private readonly IChimes? chimes;

    /// <summary>Read from the system by the view layer and handed in; the model never asks the system.</summary>
    private readonly bool reduceMotion;
    private readonly BreakMode mode;
    private readonly int setCount;

    /// <summary>
    /// The scheduler's own rules, with the length of the break on screen, so a pause that runs out
    /// ends the break the way the scheduler would judge it.
    /// </summary>
    private readonly SchedulerConfig config;

    private StrengthOverlayState state = new();

    /// <summary>The work segments already reported through <see cref="OnWorkCompleted"/>.</summary>
    private int reportedWork;
    private bool pauseExpiredHandled;

    /// <summary>The break ended before its timeline did: its pause ran out after it already counted.</summary>
    private bool endedEarly;

    public StrengthOverlayViewModel(
        StrengthBreak strengthBreak,
        DateTimeOffset startedAt,
        IClock clock,
        SchedulerConfig? config = null,
        IChimes? chimes = null,
        int snoozesLeft = 2,
        int skipsToday = 0,
        bool reduceMotion = false,
        BreakMode mode = BreakMode.Strength)
        : this(new StrengthSessionTimeline(strengthBreak, startedAt), clock, config, chimes, snoozesLeft, skipsToday, reduceMotion, mode)
    {
    }

    public StrengthOverlayViewModel(
        EndRangeBreak endRangeBreak,
        DateTimeOffset startedAt,
        IClock clock,
        SchedulerConfig? config = null,
        IChimes? chimes = null,
        int snoozesLeft = 2,
        int skipsToday = 0,
        bool reduceMotion = false,
        BreakMode mode = BreakMode.Strength)
        : this(new StrengthSessionTimeline(endRangeBreak, startedAt), clock, config, chimes, snoozesLeft, skipsToday, reduceMotion, mode)
    {
    }

    private StrengthOverlayViewModel(
        StrengthSessionTimeline timeline,
        IClock clock,
        SchedulerConfig? config,
        IChimes? chimes,
        int snoozesLeft,
        int skipsToday,
        bool reduceMotion,
        BreakMode mode)
    {
        Timeline = timeline;
        this.mode = mode;
        this.clock = clock;
        this.config = config ?? new SchedulerConfig();
        this.chimes = chimes;
        SnoozesLeft = snoozesLeft;
        SkipsToday = skipsToday;
        this.reduceMotion = reduceMotion;
        setCount = timeline.Segments.Count(segment => segment.Kind.Value == KindCase.Set);
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What the view draws. Swift's <c>@Published private(set) var state</c>.</summary>
    public StrengthOverlayState State
    {
        get => state;
        private set
        {
            state = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        }
    }

    public StrengthSessionTimeline Timeline { get; }

    public int SnoozesLeft { get; set; }

    public int SkipsToday { get; set; }

    public Action? OnSnooze { get; set; }

    public Action? OnSkip { get; set; }

    /// <summary>A pause ran its five minutes.</summary>
    public Action? OnPauseExpired { get; set; }

    /// <summary>The break closed itself: moves completed, moves planned, and seconds the break ran.</summary>
    public Action<int, int, int>? OnFinished { get; set; }

    /// <summary>
    /// A warm-up, set, cool-down or end-range block finished, by its clock or by the disc, so the
    /// app can record it as the movement break records each block. It carries the 0-based index of
    /// the part that finished, in the break's part order: a view model rebuilt on a resume replays
    /// the parts already done, and the index is what lets the app record each one once.
    /// </summary>
    public Action<int>? OnWorkCompleted { get; set; }

    // Derived values

    public bool IsClosed => Timeline.IsClosed || endedEarly;

    /// <summary>True once the break counts, by the scheduler's rule: half the moves, or half the time.</summary>
    public bool DoneAvailable =>
        Scheduler.Scheduler.MeetsCompletionRule(Timeline.CompletedWork, Timeline.TotalWork, ElapsedSeconds, config);

    public bool IsPaused => Timeline.IsPaused;

    public DateTimeOffset StartedAt => Timeline.StartedAt;

    /// <summary>Whole seconds the break has run, pauses excluded.</summary>
    public int ElapsedSeconds => (int)Timeline.Elapsed(clock.Now);

    /// <summary>Skip stays inert for the scheduler's skip delay, as it does in a movement break.</summary>
    public bool SkipEnabled => Timeline.Elapsed(clock.Now) >= config.SkipDelaySeconds;

    /// <summary>Body crossfades follow the system's reduce-motion setting, as the movement break's do.</summary>
    public bool AnimationsEnabled => !reduceMotion;

    /// <summary>
    /// The meter as it stands this instant. The state moves once a second with the tick; the smooth
    /// meter reads this every frame so its fill rises and falls rather than stepping.
    /// </summary>
    public RepPacerState? LivePacer()
    {
        if (Timeline.Current is not { } current || current.Kind.Value != KindCase.Set || current.Pacer is not { } pacer)
        {
            return State.Pacer;
        }
        var elapsed = Math.Min(Timeline.SegmentElapsed(clock.Now), current.Seconds);
        return pacer.State(elapsed, IsPaused, reduceMotion);
    }

    /// <summary>Whole seconds before the current pause ends the break, rounded up.</summary>
    public int PauseRemaining =>
        Timeline.PausedAt is { } pausedAt ? WholeSeconds(OverlayViewModel.PauseLimitSeconds - clock.Now.Since(pausedAt)) : 0;

    // The tick

    public void Tick()
    {
        if (IsClosed)
        {
            return;
        }
        if (Timeline.PausedAt is { } pausedAt)
        {
            if (clock.Now.Since(pausedAt) >= OverlayViewModel.PauseLimitSeconds)
            {
                PauseExpired();
            }
            else
            {
                Refresh();
            }
            return;
        }
        Handle(Timeline.Update(clock.Now));
        Refresh();
    }

    // Actions

    /// <summary>
    /// The disc and Space: Done on a set, Next on the warm-up, the cool-down and an end-range block,
    /// skip on a rest. The timeline decides which moments ignore it.
    /// </summary>
    public void Done()
    {
        Handle(Timeline.Press(clock.Now));
        Refresh();
    }

    /// <summary>
    /// A key pressed while the overlay holds focus. Space, → and Return are the disc; it returns
    /// false for any other key, which the overlay swallows without acting on it.
    /// </summary>
    public bool HandleKey(int keyCode)
    {
        if (OverlayKeyMap.Timeline(keyCode) != OverlayKeyAction.Disc)
        {
            return false;
        }
        Done();
        return true;
    }

    /// <summary>The Pause button. Space is Done on a strength break, so it does not pause.</summary>
    public void TogglePause()
    {
        if (IsClosed)
        {
            return;
        }
        if (Timeline.IsPaused)
        {
            Timeline.Resume(clock.Now);
        }
        else
        {
            Timeline.Pause(clock.Now);
        }
        Refresh();
    }

    public void Snooze()
    {
        if (IsClosed || SnoozesLeft <= 0)
        {
            return;
        }
        OnSnooze?.Invoke();
    }

    public void Skip()
    {
        if (IsClosed || !SkipEnabled)
        {
            return;
        }
        OnSkip?.Invoke();
    }

    /// <summary>
    /// Five minutes paused. As on a movement break (DECISIONS 38), a break that already counts ends
    /// as done; any other ends as snoozed.
    /// </summary>
    private void PauseExpired()
    {
        if (pauseExpiredHandled)
        {
            return;
        }
        pauseExpiredHandled = true;
        Timeline.Resume(clock.Now);
        if (DoneAvailable)
        {
            endedEarly = true;
            chimes?.Play(Chime.Completion);
            OnFinished?.Invoke(Timeline.CompletedWork, Timeline.TotalWork, ElapsedSeconds);
        }
        else
        {
            OnPauseExpired?.Invoke();
        }
        Refresh();
    }

    private void Handle(List<TimelineEvent> events)
    {
        // Each finished move is reported before the close, so the last one is recorded before the
        // break ends.
        while (reportedWork < Timeline.CompletedWork)
        {
            var index = reportedWork;
            reportedWork += 1;
            OnWorkCompleted?.Invoke(index);
        }
        foreach (var timelineEvent in events)
        {
            switch (timelineEvent.Value)
            {
                case TimelineEvent.EventCase.SetEnded:
                case TimelineEvent.EventCase.SideSwitched:
                    chimes?.Play(Chime.Transition);
                    break;
                case TimelineEvent.EventCase.Started
                    when timelineEvent.StartedKind == Kind.LeadIn && Timeline.SessionFlow == StrengthSessionTimeline.Flow.EndRange:
                    chimes?.Play(Chime.Transition);
                    break;
                case TimelineEvent.EventCase.Closed:
                    // The overlay owns the break's sound, so the scheduler's completion chime is
                    // dropped while it is on screen; a break that runs to its end plays it here.
                    chimes?.Play(Chime.Completion);
                    OnFinished?.Invoke(Timeline.CompletedWork, Timeline.TotalWork, ElapsedSeconds);
                    break;
                default:
                    break;
            }
        }
    }

    // State

    public void Refresh()
    {
        var next = new StrengthOverlayState
        {
            Mode = mode.Definition(),
            Eyebrow = mode.Definition().BreakEyebrow,
            ReduceMotion = reduceMotion,
            SkipsToday = SkipsToday,
            Strip = Strip(),
        };
        if (Timeline.Current is not { } current)
        {
            next.IsClosed = true;
            State = next;
            return;
        }
        var now = clock.Now;
        next.Segment = current.Kind;
        next.IsPaused = IsPaused;
        next.HeaderTrailing = IsPaused
            ? $"PAUSED · ENDS IN {OverlayState.Clock(PauseRemaining)}"
            : $"{OverlayState.Clock(WholeSeconds(Timeline.BreakRemaining(now)))} LEFT";
        FillBody(next, current, now);
        FillDisc(next, current, now);
        next.SnoozeAvailable = SnoozesLeft > 0;
        next.SkipEnabled = SkipEnabled;
        State = next;
    }

    /// <summary>A lead-in and a rest show what they lead into; everything else shows itself.</summary>
    private void FillBody(StrengthOverlayState state, StrengthSessionTimeline.Segment current, DateTimeOffset now)
    {
        var waiting = current.Movement is null;
        var shown = waiting ? (Timeline.Following ?? current) : current;
        var dose = new DoseText(shown.Dose);

        state.MovementName = shown.Movement?.Name ?? "";
        state.Instruction = shown.Movement?.Instructions ?? "";
        state.Dose = dose.Line;
        state.DoseModifier = dose.Modifier;
        state.Kicker = KickerFor(shown.Kind);
        state.IsSideBlock = shown.Movement?.PerSide == true;
        state.Side = SideOf(current);

        if (current.Kind.Value == KindCase.Rest)
        {
            state.Headline = StrengthOverlayState.RestHeadline;
            state.UpNext = StrengthOverlayState.UpNextLine(state.MovementName, dose.Line);
            return;
        }
        // The lead-in before a set shows its meter empty at Rep 1, ready to rise.
        if (shown.Kind.Value == KindCase.Set && shown.Pacer is { } pacer)
        {
            var elapsed = waiting ? 0 : Timeline.SegmentElapsed(now);
            var pacerState = pacer.State(elapsed, IsPaused, reduceMotion);
            state.Pacer = pacerState;
            state.Counter = pacerState.Counter;
        }
    }

    private void FillDisc(StrengthOverlayState state, StrengthSessionTimeline.Segment current, DateTimeOffset now)
    {
        var remaining = Timeline.SegmentRemaining(now);
        var seconds = (double)Math.Max(1, current.Seconds);
        switch (current.Kind.Value)
        {
            case KindCase.LeadIn:
            case KindCase.Rest:
                state.DiscNumerals = OverlayState.UntilStart(WholeSeconds(remaining));
                state.DiscProgress = remaining / seconds;
                state.DiscMode = new TimerDiscMode.LeadIn();
                state.DiscLabel = current.Kind == Kind.LeadIn ? "GET READY" : "REST";
                break;
            case KindCase.Set:
                state.DiscNumerals = OverlayState.Clock(WholeSeconds(remaining));
                state.DiscProgress = Math.Min(1, Timeline.SegmentElapsed(now) / seconds);
                state.DiscMode = new TimerDiscMode.Full();
                state.DiscLabel = "DONE";
                break;
            default:
                state.DiscNumerals = OverlayState.Clock(WholeSeconds(remaining));
                var fraction = Math.Min(1, Timeline.SegmentElapsed(now) / seconds);
                if (current.Movement?.PerSide == true)
                {
                    // The ring shows only the half that is running, as in a movement break.
                    var half = state.Side == BreakSide.Left ? fraction * 2 : (fraction - 0.5) * 2;
                    state.DiscProgress = Math.Max(0, Math.Min(1, half));
                    state.DiscMode = new TimerDiscMode.HalfShare(state.Side.Index());
                    state.DiscLabel = state.Side == BreakSide.Left ? "THEN RIGHT" : "NEXT →";
                }
                else
                {
                    state.DiscProgress = fraction;
                    state.DiscMode = new TimerDiscMode.Full();
                    state.DiscLabel = "NEXT →";
                }
                break;
        }
        if (IsPaused)
        {
            state.DiscLabel = "PAUSED";
        }
    }

    private string KickerFor(Kind kind) => kind.Value switch
    {
        KindCase.WarmUp => StrengthOverlayState.WarmUpKicker,
        KindCase.Set or KindCase.Rest => StrengthOverlayState.SetKicker(kind.Number, setCount),
        KindCase.CoolDown => StrengthOverlayState.CoolDownKicker,
        _ => "",
    };

    /// <summary>A per-side move runs its left side first; a lead-in or rest before one shows left.</summary>
    private BreakSide SideOf(StrengthSessionTimeline.Segment current)
    {
        var shown = current.Movement is null ? Timeline.Following : current;
        if (shown?.Movement?.PerSide != true)
        {
            return BreakSide.None;
        }
        return current.Movement is not null && Timeline.SideSwitched ? BreakSide.Right : BreakSide.Left;
    }

    /// <summary>
    /// Five columns for a strength break (warm-up, the sets, cool-down), one per block for an
    /// end-range break. The column a lead-in or rest leads into is the current one.
    /// </summary>
    private ValueList<StripItem> Strip()
    {
        var currentColumn = Timeline.Current?.Column ?? Timeline.Columns;
        var currentSide = Timeline.Current is { } current ? SideOf(current) : BreakSide.None;
        return new ValueList<StripItem>(Enumerable.Range(0, Timeline.Columns).Select(column =>
        {
            var itemState = column < currentColumn
                ? StripItemState.Done
                : (column == currentColumn ? StripItemState.Current : StripItemState.Upcoming);
            return new StripItem(
                column + 1,
                StripName(column),
                itemState,
                itemState == StripItemState.Current && currentSide != BreakSide.None ? currentSide.Index() : null,
                StripTitle(column));
        }));
    }

    /// <summary>A strength column's label: "Warm-up", "Set 1" … "Cool-down". End-range columns are numbered.</summary>
    private string? StripTitle(int column)
    {
        if (Timeline.SessionFlow == StrengthSessionTimeline.Flow.EndRange)
        {
            return null;
        }
        if (column == 0)
        {
            return StrengthOverlayState.WarmUpKicker;
        }
        if (column == Timeline.Columns - 1)
        {
            return StrengthOverlayState.CoolDownKicker;
        }
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Set {column}");
    }

    /// <summary>
    /// The move under the column's label. An end-range name carries " /side" as a movement break's
    /// does; a strength set says it on its dose line instead.
    /// </summary>
    private string StripName(int column)
    {
        var movement = Timeline.Segments.FirstOrDefault(segment => segment.Column == column && segment.Movement is not null)?.Movement;
        if (movement is null)
        {
            return "";
        }
        return Timeline.SessionFlow == StrengthSessionTimeline.Flow.EndRange
            ? OverlayViewModel.StripName(movement.Name, movement.PerSide)
            : movement.Name;
    }

    /// <summary>
    /// Whole seconds, rounded up, so a countdown reads 0:05 the moment a five-second segment appears
    /// and 0:00 only as it ends.
    /// </summary>
    private static int WholeSeconds(double seconds) => Math.Max(0, (int)Math.Ceiling(seconds));
}
