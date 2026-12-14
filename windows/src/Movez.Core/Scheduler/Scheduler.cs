namespace Movez.Core.Scheduler;

/// <summary>The sitting → break loop as a pure state machine.</summary>
/// <remarks>
/// <para>
/// <see cref="Handle"/> is total: every unhandled combination of state and event returns no effects
/// and changes nothing. There are no timers here — the coordinator sends a tick — and no reads of
/// the system clock, which is what lets a whole working day be replayed in milliseconds.
/// </para>
/// <para>
/// Swift's is a struct whose methods are <c>mutating</c>; this is a class that owns its snapshot,
/// a value the caller reads and writes through <see cref="Snapshot"/>. The handlers are split
/// across the <c>Scheduler.*.cs</c> partials as Swift splits them across its extensions, and a
/// Swift <c>private</c> helper is private here while the rest are internal.
/// </para>
/// </remarks>
public sealed partial class Scheduler
{
    private static readonly SchedulerEffect Persist = new SchedulerEffect.Persist();
    private static readonly SchedulerEffect MenuRefresh = new SchedulerEffect.MenuRefresh();
    private static readonly SchedulerEffect HideHeadsUp = new SchedulerEffect.HideHeadsUp();
    private static readonly SchedulerEffect HideMicro = new SchedulerEffect.HideMicro();

    private SchedulerSnapshot snapshot;
    private SchedulerConfig config;

    public Scheduler(SchedulerConfig config, DateTimeOffset now)
    {
        this.config = config;
        snapshot = new SchedulerSnapshot(now, DayKey.Key(now, config.Calendar.TimeZone));
        StartFreshInterval(now);
    }

    public Scheduler(DateTimeOffset now)
        : this(new SchedulerConfig(), now)
    {
    }

    public Scheduler(SchedulerSnapshot snapshot, SchedulerConfig config)
    {
        this.snapshot = snapshot;
        this.config = config;
    }

    /// <summary>The scheduler's whole state, by reference, so a caller can set one field as Swift's <c>var</c> allows.</summary>
    public ref SchedulerSnapshot Snapshot => ref snapshot;

    public SchedulerConfig Config => config;

    public SchedulerState State => snapshot.State;

    /// <summary>
    /// The signal monitors idle their polling loop entirely while the scheduler cannot act on what
    /// they would report.
    /// </summary>
    public bool PollingRequired => snapshot.State is not (SchedulerState.Paused or SchedulerState.OffHours);

    /// <summary>Snoozes left for the break currently being negotiated.</summary>
    public int SnoozesLeft =>
        Math.Max(0, (snapshot.SnoozeAllowanceThisBreak ?? config.MaxSnoozesPerBreak) - snapshot.SnoozesUsedThisBreak);

    // MARK: - Event dispatch

    public IReadOnlyList<SchedulerEffect> Handle(SchedulerEvent schedulerEvent, DateTimeOffset now) =>
        HandleClockEvents(schedulerEvent, now)
        ?? HandleBreakActions(schedulerEvent, now)
        ?? HandleMicroActions(schedulerEvent, now)
        ?? HandleSignalEvents(schedulerEvent, now)
        ?? HandleSessionEvents(schedulerEvent, now)
        ?? [];

    private List<SchedulerEffect>? HandleSignalEvents(SchedulerEvent schedulerEvent, DateTimeOffset now) => schedulerEvent switch
    {
        SchedulerEvent.Idle idle => HandleIdle(idle.Seconds, now),
        SchedulerEvent.Sleep => HandleSleepOrLock(now, reason: "machine slept"),
        SchedulerEvent.Lock => HandleSleepOrLock(now, reason: "screen locked"),
        SchedulerEvent.Wake wake => HandleWake(wake.GapSeconds, now, reason: Text($"woke after {wake.GapSeconds} s")),
        SchedulerEvent.Unlock unlock => HandleWake(unlock.GapSeconds, now, reason: Text($"unlocked after {unlock.GapSeconds} s")),
        SchedulerEvent.GapDetected gap =>
            HandleWake(gap.Seconds, now, reason: Text($"tick gap of {gap.Seconds} s"), fromTickGap: true),
        SchedulerEvent.Signals signals => HandleSignals(signals.Snapshot, now),
        SchedulerEvent.ToastReverse => ReverseCredit(now),
        _ => null,
    };

    private List<SchedulerEffect>? HandleSessionEvents(SchedulerEvent schedulerEvent, DateTimeOffset now) => schedulerEvent switch
    {
        SchedulerEvent.UserPause pause => Pause(pause.Seconds, focusInitiated: false, now),
        SchedulerEvent.UserResume => ResumeFromPause(now, focusInitiated: false, reason: "resumed by hand"),
        SchedulerEvent.UserExtendPause extend => ExtendPause(extend.Seconds, now),
        SchedulerEvent.FocusFilter focus => focus.Paused
            ? Pause(null, focusInitiated: true, now)
            : ResumeFromPause(now, focusInitiated: true, reason: "focus filter cleared"),
        // A session by hand is for off hours, which is the only place the menu offers it. From any
        // other state it would drop whatever was running without ending it.
        SchedulerEvent.UserStartSession => snapshot.State is SchedulerState.OffHours ? BeginAdHocSession(now) : [],
        SchedulerEvent.UserEndSession => EndAdHocSession(now),
        _ => null,
    };

    private List<SchedulerEffect>? HandleClockEvents(SchedulerEvent schedulerEvent, DateTimeOffset now) => schedulerEvent switch
    {
        SchedulerEvent.Tick => Tick(now),
        SchedulerEvent.Input input => HandleInput(input.LastEventAgeSeconds, now),
        SchedulerEvent.SettingsChanged settings => Apply(settings.Config, now),
        SchedulerEvent.BreakLength length => SetBreakLength(length.Seconds),
        _ => null,
    };

    private List<SchedulerEffect>? HandleBreakActions(SchedulerEvent schedulerEvent, DateTimeOffset now) => schedulerEvent switch
    {
        SchedulerEvent.UserTakeBreakNow => TakeBreakNow(now),
        SchedulerEvent.UserMakeDueIn due => MakeDue(due.Seconds, now),
        SchedulerEvent.UserStartNow => StartBreakNow(now),
        SchedulerEvent.UserSnooze => Snooze(now),
        SchedulerEvent.OverlayPauseExpired => Snooze(now, beyondAllowance: true),
        SchedulerEvent.UserSkip => Skip(now),
        SchedulerEvent.BreakEnded ended => FinishBreak(ended.CompletedBlocks, ended.TotalBlocks, ended.Elapsed, now),
        _ => null,
    };

    private List<SchedulerEffect>? HandleMicroActions(SchedulerEvent schedulerEvent, DateTimeOffset now) => schedulerEvent switch
    {
        SchedulerEvent.UserMicroStartNow => StartMicroNow(now),
        SchedulerEvent.UserMicroSnooze => SnoozeMicro(now),
        SchedulerEvent.UserMicroSkip => SkipMicro(now),
        SchedulerEvent.MicroEnded => EndMicro(now),
        _ => null,
    };

    // MARK: - Tick

    private List<SchedulerEffect> Tick(DateTimeOffset now)
    {
        // Working hours first: opening a new working day already rolls the counters, and an
        // ad-hoc session that ran past midnight has to end before anything else is decided.
        var hours = ApplyWorkingHours(now);
        if (hours.Count > 0)
        {
            return hours;
        }

        // Then the day itself, for the session that simply ran through midnight — or was restored
        // from a launch on an earlier day — without either boundary firing.
        var rolled = RollDayIfStale(now);
        if (rolled.Count > 0)
        {
            return rolled;
        }
        return TickBreakStates(now) ?? TickMicroStates(now) ?? TickInterruptedStates(now) ?? [];
    }

    private List<SchedulerEffect>? TickInterruptedStates(DateTimeOffset now) => snapshot.State switch
    {
        SchedulerState.Paused paused => TickPaused(paused.Until, now),
        SchedulerState.Suppressed suppressed => TickSuppressed(suppressed.Since, suppressed.DeferredFullDue, now),
        SchedulerState.PostBreakGrace grace => now >= grace.Until ? ApplyGrace(grace.ResumeTo, now) : [],
        SchedulerState.Away or SchedulerState.OffHours => [],
        _ => null,
    };

    private List<SchedulerEffect>? TickBreakStates(DateTimeOffset now) => snapshot.State switch
    {
        SchedulerState.Sitting => TickSitting(now),
        SchedulerState.PendingFull pending =>
            Seconds(now, pending.Since) >= config.InputWaitCapSeconds ? EnterHeadsUp(now, reason: "input wait capped") : [],
        SchedulerState.HeadsUp headsUp =>
            Seconds(now, headsUp.StartedAt) >= config.HeadsUpSeconds
                ? EnterFullBreak(now, deferred: headsUp.DeferredSince is not null, reason: "heads-up elapsed")
                : [],
        SchedulerState.Snoozed snoozed => now >= snoozed.Until ? EnterHeadsUp(now, reason: "snooze elapsed") : [],
        _ => null,
    };

    private List<SchedulerEffect>? TickMicroStates(DateTimeOffset now) => snapshot.State switch
    {
        SchedulerState.MicroCountIn countIn =>
            Seconds(now, countIn.StartedAt) >= config.MicroCountInSeconds ? EnterMicroRunning(now) : [],
        SchedulerState.MicroRunning running =>
            Seconds(now, running.StartedAt) >= config.MicroSeconds ? EndMicro(now) : [],
        _ => null,
    };

    private List<SchedulerEffect> TickSitting(DateTimeOffset now)
    {
        if (snapshot.NextFullDueAt is { } due && now >= due)
        {
            return EnterPendingFull(now);
        }
        if (!config.MicroEnabled || snapshot.NextMicroDueAt is not { } micro || now < micro)
        {
            return [];
        }
        if (snapshot.NextFullDueAt is { } full && Seconds(full, now) < config.MicroMinGapBeforeFullSeconds)
        {
            // Too close to the full break to be worth interrupting for.
            snapshot.NextMicroDueAt = null;
            return [Persist];
        }
        return EnterMicroCountIn(now);
    }

    private List<SchedulerEffect> HandleInput(int age, DateTimeOffset now)
    {
        snapshot.LastInputAgeSeconds = age;
        snapshot.LastInputReadAt = now;
        if (snapshot.State is SchedulerState.Away away)
        {
            return HandleInputWhileAway(age, away.Since, now);
        }
        if (snapshot.State is not SchedulerState.PendingFull || age < config.InputPauseSeconds)
        {
            return [];
        }
        return EnterHeadsUp(now, reason: Text($"input paused for {age} s"));
    }

    // MARK: - Interval bookkeeping

    /// <summary>
    /// Starts a new sitting bout: the countdown, the micro anchor and the per-break allowances all
    /// reset together.
    /// </summary>
    /// <remarks>
    /// Defer, never reset. Exactly four things move <c>BoutStartedAt</c>: a completed break or an
    /// absence past the away threshold (reset here, or moved forward by its length when the user has
    /// chosen to pause), a gap long enough to have ended the session (standby — an absence at least
    /// as long as the sitting interval — or one spanning a working-day opening), the working day or
    /// an ad-hoc session opening, and the launch shift that moves the whole bout forward by time
    /// movez was not running. Midnight is deliberately not one of them — it rolls the day's counters
    /// and leaves the bout alone.
    /// </remarks>
    internal void StartFreshInterval(DateTimeOffset now)
    {
        snapshot.BoutStartedAt = now;
        snapshot.NextFullDueAt = now.AddSeconds(config.SitSeconds);
        snapshot.MicroAnchorAt = null;
        snapshot.MicroSnoozeUsed = false;
        snapshot.SnoozesUsedThisBreak = 0;
        snapshot.SnoozeAllowanceThisBreak = null;
        // A deferral belongs to the countdown it was deferred from. Left behind, it would label the
        // next break as having waited for a call, and send a later call's end straight to a break
        // nobody owed.
        snapshot.DeferredFullDueAt = null;
        snapshot.DeferredReason = null;
        snapshot.NextMicroDueAt = MicroDue(now);
    }

    /// <summary>
    /// The next micro-break time for an anchor, or null when it would land inside the ten-minute
    /// quiet zone before the full break — or when micro-breaks are off.
    /// </summary>
    internal DateTimeOffset? MicroDue(DateTimeOffset anchoredAt)
    {
        if (!config.MicroEnabled)
        {
            return null;
        }
        var candidate = anchoredAt.AddSeconds(config.MicroEverySeconds);
        if (snapshot.NextFullDueAt is not { } full)
        {
            return candidate;
        }
        return Seconds(full, candidate) >= config.MicroMinGapBeforeFullSeconds ? candidate : null;
    }

    /// <summary>
    /// Drops the micro cycle in progress (a snoozed micro-break that a call or a pause swallowed)
    /// and plans a fresh one from now. The cycle's anchor and its used snooze belong to the
    /// micro-break that was lost: kept, they made the next one's snooze a skip and planned the one
    /// after it from a time already past.
    /// </summary>
    internal void AbandonMicroCycle(DateTimeOffset now)
    {
        snapshot.MicroAnchorAt = null;
        snapshot.MicroSnoozeUsed = false;
        snapshot.NextMicroDueAt = MicroDue(now);
    }

    internal void RecordBout(DateTimeOffset endingAt)
    {
        var seconds = (int)Seconds(endingAt, snapshot.BoutStartedAt);
        snapshot.LongestBoutSeconds = Math.Max(snapshot.LongestBoutSeconds, Math.Max(0, seconds));
    }

    internal void TransitionTo(SchedulerState to, string reason, DateTimeOffset at)
    {
        var from = snapshot.State;
        snapshot.State = to;
        snapshot.Transitions = snapshot.Transitions.Appending(new Transition(at, from, to, reason));
    }

    // MARK: - Settings

    /// <summary>Settings apply live, to the countdown that is already running, by the change they make.</summary>
    /// <remarks>
    /// A longer or shorter sitting interval moves the next break by the difference, so changing the
    /// preset mid-bout never costs the user the time they have already sat. Anything else leaves the
    /// due time alone. It is deliberately not re-planned from <c>BoutStartedAt</c>: a skip, a
    /// resumed pause and a wake each restart the countdown without moving the bout, and re-planning
    /// from the bout brought the break they had just dealt with straight back.
    /// </remarks>
    internal List<SchedulerEffect> Apply(SchedulerConfig updated, DateTimeOffset now)
    {
        var previous = config;
        config = updated;

        if (snapshot.State.CountdownRuns)
        {
            var sitChange = updated.SitSeconds - previous.SitSeconds;
            snapshot.NextFullDueAt = snapshot.NextFullDueAt?.AddSeconds(sitChange);
            snapshot.NextMicroDueAt = ReplannedMicroDue(previous, now);
        }

        // Polling follows the state alone, which a settings change never moves, so there is no
        // pollingChanged to send here.
        return [Persist, MenuRefresh];
    }

    /// <summary>The micro-break due time after a settings change, measured from the cycle it belongs to.</summary>
    /// <remarks>
    /// A scheduled micro-break keeps its own cycle: its anchor is its due time less the old interval,
    /// whatever set it (a bout start, a skip, a snooze or a closed micro-break). It is then checked
    /// again against the full break, which may have moved. Micro-breaks turned on mid-bout, or one
    /// dropped by the quiet zone that the change might let back, are planned from now, so a
    /// micro-break is never due in the past.
    /// </remarks>
    private DateTimeOffset? ReplannedMicroDue(SchedulerConfig previous, DateTimeOffset now)
    {
        var unchanged = previous.MicroEnabled == config.MicroEnabled
            && previous.MicroEverySeconds == config.MicroEverySeconds
            && previous.MicroMinGapBeforeFullSeconds == config.MicroMinGapBeforeFullSeconds
            && previous.SitSeconds == config.SitSeconds;
        if (unchanged)
        {
            return snapshot.NextMicroDueAt;
        }
        if (!config.MicroEnabled)
        {
            return null;
        }
        if (previous.MicroEnabled && snapshot.NextMicroDueAt is { } due)
        {
            return MicroDue(due.AddSeconds(-previous.MicroEverySeconds));
        }
        return MicroDue(now);
    }

    /// <summary>
    /// Takes the next break's planned length, which is what "half the time" in the completion rule
    /// and a slept-through break's planned end are measured against.
    /// </summary>
    /// <remarks>
    /// Deliberately not <see cref="Apply"/>: the length changes after every strength break, and it is
    /// not a setting the user changed, so nothing is re-planned, persisted or redrawn.
    /// </remarks>
    internal List<SchedulerEffect> SetBreakLength(int seconds)
    {
        config.BreakSeconds = Math.Max(1, seconds);
        return [];
    }

    /// <summary>Research §4.11: a break counts as done at half the movements or half the time.</summary>
    public static bool MeetsCompletionRule(int completed, int total, int elapsed, SchedulerConfig config)
    {
        var required = (int)Math.Ceiling(total * config.CompletionFraction);
        return completed >= Math.Max(1, required) || elapsed >= config.CompletionSeconds;
    }

    /// <summary>Swift's <c>a.timeIntervalSince(b)</c>, a double number of seconds.</summary>
    private static double Seconds(DateTimeOffset a, DateTimeOffset b) => (a - b).TotalSeconds;

    /// <summary>
    /// A reason with numbers in it, formatted as Swift's string interpolation formats an
    /// <c>Int</c>: plain digits, whatever the PC's culture.
    /// </summary>
    private static string Text(FormattableString text) => FormattableString.Invariant(text);
}
