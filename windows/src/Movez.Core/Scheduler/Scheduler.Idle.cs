namespace Movez.Core.Scheduler;

/// <summary>Idle handling: one threshold, one choice.</summary>
/// <remarks>
/// <para>
/// An absence shorter than the user's "Count me away after" is sitting, and nothing happens. A
/// longer one either resets both countdowns or pauses them, as the user has chosen, and is never a
/// break: it adds nothing to the day's count. It is logged, and the toast that says what happened
/// offers "I was sitting", because the app cannot tell a walk to the kitchen from a long read on
/// paper.
/// </para>
/// <para>
/// An absence as long as the sitting interval itself is standby — the countdowns simply start
/// again, silently, when the user comes back, whichever behaviour is chosen. It is logged as a reset
/// all the same.
/// </para>
/// <para>
/// An absence ends only on evidence that the user is back. The monitors report the input age on
/// every poll whether or not anything was touched, and treating each of those reports as a return
/// once credited a break every two seconds for as long as the user was gone.
/// </para>
/// </remarks>
public sealed partial class Scheduler
{
    internal List<SchedulerEffect> HandleIdle(int seconds, DateTimeOffset now)
    {
        if (seconds < config.AwayThresholdSeconds)
        {
            return [];
        }
        if (!snapshot.State.InterruptibleByIdle)
        {
            return [];
        }

        // An absence cannot begin before the last break or the last absence ended, or the same
        // minutes are counted twice: once when the machine woke with nobody at it, and again when
        // the user came back.
        var since = now.AddSeconds(-seconds);
        since = Floored(since);
        if (Seconds(now, since) < config.AwayThresholdSeconds)
        {
            return [];
        }

        var effects = DismissSurfaces(now);
        CaptureCountdowns(since);
        snapshot.AwayInputAge = seconds;
        TransitionTo(new SchedulerState.Away(since), reason: Text($"idle for {seconds / 60} min"), at: now);
        effects.AddRange([Persist, MenuRefresh]);
        return effects;
    }

    /// <summary>
    /// An absence's start, moved no earlier than the last completed break or the last absence's end.
    /// </summary>
    private DateTimeOffset Floored(DateTimeOffset since)
    {
        foreach (var floor in new[] { snapshot.LastCompletedBreakAt, snapshot.LastAbsenceEndedAt })
        {
            if (floor is { } value && value > since)
            {
                since = value;
            }
        }
        return since;
    }

    /// <summary>A poll while away.</summary>
    /// <remarks>
    /// Idle time only grows until something is touched, so an input age lower than the last one seen
    /// is the evidence of a return, and nothing else is: not the age on its own, which is reported
    /// every two seconds whether anyone is there or not, and not the clock, which runs ahead of the
    /// idle counter under the debug time scale.
    /// </remarks>
    internal List<SchedulerEffect> HandleInputWhileAway(int age, DateTimeOffset since, DateTimeOffset now)
    {
        if (snapshot.AwayInputAge is not { } lastSeen || age >= lastSeen)
        {
            // The first reading after a sleep or a lock sets the baseline; every later one that has
            // not dropped moves it on.
            snapshot.AwayInputAge = age;
            return [];
        }
        return EndAbsence(since, returnedAt: now, now);
    }

    /// <summary>The user is back — noticed by a keystroke, or by the end of the wake-quiet minute.</summary>
    /// <remarks>
    /// One path for both, so which of the two notices first can never change what the absence was
    /// worth: an absence as long as the sitting interval is standby, a gap that crossed the opening of
    /// a working day starts the day over, a break the lid closed on accounts for its own absence, and
    /// anything else resets or pauses the countdowns.
    /// </remarks>
    internal List<SchedulerEffect> EndAbsence(DateTimeOffset since, DateTimeOffset returnedAt, DateTimeOffset now)
    {
        var absence = Math.Max(0, (int)Seconds(returnedAt, since));
        snapshot.LastAbsenceEndedAt = returnedAt;
        if (absence >= config.SitSeconds)
        {
            // A break the lid closed on is not resumed after this long, but one that had already met
            // the completion rule was done, and is credited before standby clears it. One that had
            // not is let go without a skip: the user left, they did not turn it down.
            List<SchedulerEffect> credited = [];
            if (snapshot.InterruptedBreak is { } interrupted && InterruptedBreakCounts(interrupted))
            {
                credited = SettleInterruptedBreak(now);
            }
            var standby = EnterStandby(absence, since, now);
            return [.. credited, .. standby, .. EndAdHocSessionAfterGap(absence, now) ?? []];
        }
        if (CrossedWorkingDayOpening(absence, returnedAt))
        {
            return ResetDay(now, reason: "gap crossed a working-day opening — new day");
        }

        // A break that was on screen when the lid closed accounts for that absence; the countdowns
        // must not be reset or paused for the same minutes as well.
        if (snapshot.InterruptedBreak is not null)
        {
            snapshot.NextFullDueAt = snapshot.DueAtAway ?? snapshot.NextFullDueAt;
            ClearAwayMarkers();
            TransitionTo(new SchedulerState.Sitting(), reason: Text($"back after {absence} s"), at: now);
            return [Persist, MenuRefresh, .. ResumeInterruptedBreak(returnedAt, now)];
        }

        return ReturnFromAway(since, absence, now);
    }

    /// <summary>Away for at least a whole sitting interval: standby.</summary>
    /// <remarks>
    /// Nothing is said — the user was not at the desk at all, and resuming a countdown from before
    /// lunch would only hand them a break the moment they sat down. The reset is logged like any
    /// other. The one thing kept is the bout that ended when they left, which is time they really did
    /// spend sitting. The day's counters move only if the absence crossed midnight, which is the only
    /// thing that ends a day.
    /// </remarks>
    private List<SchedulerEffect> EnterStandby(int absence, DateTimeOffset since, DateTimeOffset now)
    {
        RecordBout(since);
        RollDayCountersIfStale(now);
        var record = new AbsenceRecord(AwayBehaviour.Reset, absence);
        return [new SchedulerEffect.RecordAbsence(record), .. StartFreshSession(now, reason: Text($"away {absence / 60} min — standby"))];
    }

    private List<SchedulerEffect> ReturnFromAway(DateTimeOffset since, int absence, DateTimeOffset now)
    {
        if (absence < config.AwayThresholdSeconds)
        {
            snapshot.NextFullDueAt = snapshot.DueAtAway ?? snapshot.NextFullDueAt;
            ClearAwayMarkers();
            TransitionTo(new SchedulerState.Sitting(), reason: Text($"back after {absence} s"), at: now);
            return [Persist, MenuRefresh];
        }

        CaptureCreditRestore(now);
        switch (config.AwayBehaviour)
        {
            case AwayBehaviour.Reset:
                ResetCountdowns(since, now);
                break;
            case AwayBehaviour.Pause:
                PauseCountdowns(since, absence);
                break;
        }
        ClearAwayMarkers();
        var verb = config.AwayBehaviour == AwayBehaviour.Reset ? "reset" : "paused";
        TransitionTo(new SchedulerState.Sitting(), reason: Text($"away {absence / 60} min, countdowns {verb}"), at: now);

        var toast = new ToastInfo(config.AwayBehaviour, absence, snapshot.NextFullDueAt, ToastReversal.WasSitting);
        var record = new AbsenceRecord(config.AwayBehaviour, absence);
        return
        [
            new SchedulerEffect.RecordAbsence(record),
            new SchedulerEffect.ShowToast(toast),
            new SchedulerEffect.Chime(Chime.Toast),
            Persist,
            MenuRefresh,
        ];
    }

    /// <summary>
    /// Both countdowns start again from now. The bout that ended when the user left is kept, but
    /// nothing is counted as done: the last break is still the last break.
    /// </summary>
    private void ResetCountdowns(DateTimeOffset since, DateTimeOffset now)
    {
        RecordBout(since);
        StartFreshInterval(now);
    }

    /// <summary>Both countdowns carry on with exactly the time they had when the user left.</summary>
    /// <remarks>
    /// The bout and the micro anchor move forward by the absence along with the due times, as the
    /// launch shift does: <see cref="Apply"/> re-plans from them when a setting changes, and left
    /// behind they would make the countdown jump for no reason the user can see.
    /// </remarks>
    private void PauseCountdowns(DateTimeOffset since, int absence)
    {
        var returnedAt = since.AddSeconds(absence);
        snapshot.BoutStartedAt = snapshot.BoutStartedAt.AddSeconds(absence);
        snapshot.MicroAnchorAt = snapshot.MicroAnchorAt?.AddSeconds(absence);
        DateTimeOffset? full = snapshot.RemainingAtAwaySeconds is { } remainingFull ? returnedAt.AddSeconds(remainingFull) : null;
        snapshot.NextFullDueAt = full ?? snapshot.NextFullDueAt;
        DateTimeOffset? nextMicro = null;
        if (snapshot.RemainingMicroAtAwaySeconds is { } remaining)
        {
            var micro = returnedAt.AddSeconds(remaining);
            // The same quiet zone MicroDue keeps before a full break.
            var tooClose = snapshot.NextFullDueAt is { } fullDue && Seconds(fullDue, micro) < config.MicroMinGapBeforeFullSeconds;
            nextMicro = tooClose ? null : micro;
        }
        snapshot.NextMicroDueAt = nextMicro;
    }

    /// <summary>
    /// "I was sitting" — put back exactly what the absence changed, as long as the toast is still on
    /// screen.
    /// </summary>
    internal List<SchedulerEffect> ReverseCredit(DateTimeOffset now)
    {
        if (snapshot.CreditRestore is not { } restore || now > restore.ExpiresAt)
        {
            return [];
        }
        // "I was sitting" undoes what the return did to a sitting countdown. Once the scheduler has
        // moved on (the heads-up of a break the pause handed back, say), undoing it would jump to
        // sitting under a surface that is still on screen.
        if (snapshot.State is not SchedulerState.Sitting)
        {
            return [];
        }
        snapshot.BoutStartedAt = restore.BoutStartedAt;
        snapshot.NextFullDueAt = restore.NextFullDueAt;
        snapshot.NextMicroDueAt = restore.NextMicroDueAt;
        snapshot.MicroAnchorAt = restore.MicroAnchorAt;
        snapshot.LastCompletedBreakAt = restore.LastCompletedBreakAt;
        snapshot.DoneToday = restore.DoneToday;
        snapshot.LongestBoutSeconds = restore.LongestBoutSeconds;
        snapshot.CreditRestore = null;
        TransitionTo(new SchedulerState.Sitting(), reason: "absence reversed — I was sitting", at: now);
        return [new SchedulerEffect.HideToast(), Persist, MenuRefresh];
    }

    private void CaptureCreditRestore(DateTimeOffset now)
    {
        snapshot.CreditRestore = new CreditRestore(
            BoutStartedAt: snapshot.BoutStartedAt,
            NextFullDueAt: snapshot.DueAtAway ?? snapshot.NextFullDueAt,
            NextMicroDueAt: snapshot.NextMicroDueAt,
            MicroAnchorAt: snapshot.MicroAnchorAt,
            LastCompletedBreakAt: snapshot.LastCompletedBreakAt,
            DoneToday: snapshot.DoneToday,
            LongestBoutSeconds: snapshot.LongestBoutSeconds,
            ExpiresAt: now.AddSeconds(ToastInfo.DefaultSecondsOnScreen));
    }

    /// <summary>Notes what both countdowns had left when the user went, measured from when they went.</summary>
    internal void CaptureCountdowns(DateTimeOffset since)
    {
        // A snooze is a promise of quiet until it runs out. The due time it put off is already past,
        // so a short lock handing that back brought the heads-up straight back.
        var due = snapshot.NextFullDueAt;
        if (snapshot.State is SchedulerState.Snoozed snoozed)
        {
            var current = due ?? snoozed.Until;
            due = current > snoozed.Until ? current : snoozed.Until;
        }
        snapshot.DueAtAway = due;
        snapshot.RemainingAtAwaySeconds = due is { } dueAt ? Math.Max(0, (int)Seconds(dueAt, since)) : null;
        snapshot.RemainingMicroAtAwaySeconds = snapshot.NextMicroDueAt is { } micro ? Math.Max(0, (int)Seconds(micro, since)) : null;
    }

    /// <summary>
    /// Forgets the countdown an absence was holding. Called on every way out of an absence: a
    /// <c>DueAtAway</c> left behind is yesterday's due time waiting for the next short gap to restore it.
    /// </summary>
    internal void ClearAwayMarkers()
    {
        snapshot.RemainingAtAwaySeconds = null;
        snapshot.RemainingMicroAtAwaySeconds = null;
        snapshot.DueAtAway = null;
        snapshot.AwayInputAge = null;
    }

    /// <summary>Takes every break surface off screen. Used by sleep, lock, pause and idle alike.</summary>
    /// <remarks>
    /// It takes <paramref name="now"/> rather than reading the system clock: the scheduler is a pure
    /// function of the clock it is handed, and a single wall-clock read in here would break replay
    /// at 60×.
    /// </remarks>
    internal List<SchedulerEffect> DismissSurfaces(DateTimeOffset now)
    {
        switch (snapshot.State)
        {
            case SchedulerState.HeadsUp or SchedulerState.PendingFull:
                return [HideHeadsUp];
            case SchedulerState.FullBreak:
                return [new SchedulerEffect.EndFullBreak(new BreakOutcome.Interrupted())];
            case SchedulerState.MicroCountIn or SchedulerState.MicroRunning:
                var record = MicroRecord(now);
                snapshot.NextMicroDueAt = MicroDue(snapshot.MicroAnchorAt ?? now);
                snapshot.MicroAnchorAt = null;
                snapshot.MicroSnoozeUsed = false;
                return [.. record, HideMicro];
            default:
                return [];
        }
    }
}
