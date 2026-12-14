using Movez.Core.Signals;

namespace Movez.Core.Scheduler;

/// <summary>Sleep, lock and wake (research §4.3).</summary>
/// <remarks>
/// Nothing fires for a minute after the machine comes back — waking up to a break overlay is the
/// single most complained-about behaviour in this category of app. After that quiet minute the gap
/// is treated exactly like an idle stretch of the same length.
/// </remarks>
public sealed partial class Scheduler
{
    internal List<SchedulerEffect> HandleSleepOrLock(DateTimeOffset now, string reason)
    {
        switch (snapshot.State)
        {
            case SchedulerState.Away:
                // Already away. A lock on top of an idle stretch must not restart the clock on it, or
                // a six-minute absence is measured as the four minutes since the screen locked.
                return [];
            case SchedulerState.Paused or SchedulerState.OffHours:
                // A pause outlasts a closed lid, and off hours there is nothing to interrupt. Going
                // away here would cancel the pause and reset a countdown that was not running.
                return [];
            case SchedulerState.PostBreakGrace { ResumeTo: GraceResume.ReturnFromAbsence absence }:
                // Woke and went straight back to sleep inside the quiet minute. The absence being
                // resolved is still going, and it began when the user first left, not now.
                snapshot.AwayInputAge = null;
                TransitionTo(new SchedulerState.Away(absence.Since), reason: reason, at: now);
                return [Persist, MenuRefresh];
        }

        if (snapshot.State is SchedulerState.FullBreak fullBreak)
        {
            snapshot.InterruptedBreak = new InterruptedBreak(
                StartedAt: fullBreak.StartedAt,
                PlannedEnd: fullBreak.StartedAt.AddSeconds(config.BreakSeconds),
                ElapsedSeconds: Math.Max(0, (int)Seconds(now, fullBreak.StartedAt)),
                CompletedBlocks: 0,
                TotalBlocks: 0);
        }

        // Sleep takes every surface down, not just the one that happened to be showing: waking to a
        // stale overlay is the loudest failure this whole category of app has.
        var effects = DismissSurfaces(now);
        foreach (var dismissal in new[] { HideHeadsUp, HideMicro })
        {
            if (!effects.Contains(dismissal))
            {
                effects.Add(dismissal);
            }
        }
        var since = AbsenceStart(now);
        CaptureCountdowns(since);
        // The idle age at the moment of locking is unknown here; the next poll sets the baseline.
        snapshot.AwayInputAge = null;
        TransitionTo(new SchedulerState.Away(since), reason: reason, at: now);
        effects.AddRange([Persist, MenuRefresh]);
        return effects;
    }

    /// <summary>When an absence that ends in sleep or a lock began.</summary>
    /// <remarks>
    /// A closed lid or a lock shortcut comes seconds after the last keystroke, so it changes nothing.
    /// A display that slept, or a screen saver that locked, from inactivity comes minutes after it:
    /// the user left when they last touched anything, and dating the absence from the screen going
    /// dark measured every such absence short by the display-sleep delay. The last poll's input age
    /// says when that was, floored, as the idle path is, by the last break and the last absence. A
    /// break on screen is the exception: the user is away from the keyboard on purpose, and the break
    /// ran until the screen went.
    /// </remarks>
    private DateTimeOffset AbsenceStart(DateTimeOffset sleptAt)
    {
        if (snapshot.State is SchedulerState.FullBreak)
        {
            return sleptAt;
        }
        if (snapshot.LastInputAgeSeconds is not { } age || snapshot.LastInputReadAt is not { } readAt
            || Seconds(sleptAt, readAt) > SignalAggregator.TickGapThresholdSeconds)
        {
            return sleptAt;
        }
        var lastTouched = readAt.AddSeconds(-age);
        return Floored(sleptAt < lastTouched ? sleptAt : lastTouched);
    }

    /// <summary>The machine or the screen came back.</summary>
    /// <remarks>
    /// The system sends several notifications for one return — wake, screens wake, session active,
    /// unlock — and each measures its gap from the last poll, which the monitors take again within
    /// two seconds of waking. A later notification therefore routinely reports a gap of nothing for
    /// an absence of hours. So the absence is measured from when it began, which the scheduler
    /// already knows, and a later, smaller report can never shrink it.
    /// </remarks>
    internal List<SchedulerEffect> HandleWake(int gapSeconds, DateTimeOffset now, string reason, bool fromTickGap = false)
    {
        var reportedStart = now.AddSeconds(-gapSeconds);
        switch (snapshot.State)
        {
            case SchedulerState.Paused or SchedulerState.OffHours:
                // A pause outlasts a closed lid in both directions, and off hours there is nothing to
                // come back to — the mirrors of the guards in HandleSleepOrLock. Without them the wake
                // cancels the pause, or leaves off hours with the monitors still stopped.
                return [];
            case SchedulerState.Away away:
                // A poll that ran late is the process held back, not the user. Input or a real wake
                // ends an absence.
                if (fromTickGap)
                {
                    return [];
                }
                return EnterAbsenceGrace(Earlier(away.Since, reportedStart), returnedAt: now, now, reason);
            case SchedulerState.PostBreakGrace { ResumeTo: GraceResume.ReturnFromAbsence absence }:
                // As in Away: a late poll inside the quiet minute must not push the minute out.
                if (fromTickGap)
                {
                    return [];
                }
                return EnterAbsenceGrace(Earlier(absence.Since, reportedStart), returnedAt: absence.ReturnedAt, now, reason);
            default:
                // Nothing was away, so a gap no longer than a poll is the notification for a return
                // that has already been handled. Treating it as a wake would throw away a heads-up, a
                // snooze or a deferred break for a quiet minute that protects nothing.
                if (gapSeconds <= SignalAggregator.TickGapThresholdSeconds)
                {
                    return [];
                }
                // A late poll with a break on screen is the process being slow, not the user leaving:
                // they are looking at the break.
                if (fromTickGap && snapshot.State.IsBreakSurfaceVisible)
                {
                    return [];
                }
                // The sleep was never reported, so its work was never done: take the surfaces down,
                // keep an interrupted break, and put the countdowns away, all as of when the gap
                // began. Then the return is judged like any other.
                var effects = HandleSleepOrLock(reportedStart, reason: $"{reason}, sleep not reported");
                if (snapshot.State is not SchedulerState.Away nowAway)
                {
                    return effects;
                }
                effects.AddRange(EnterAbsenceGrace(nowAway.Since, returnedAt: now, now, reason));
                return effects;
        }
    }

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private List<SchedulerEffect> EnterAbsenceGrace(DateTimeOffset since, DateTimeOffset returnedAt, DateTimeOffset now, string reason)
    {
        var until = now.AddSeconds(config.WakeQuietSeconds);
        var resume = new GraceResume.ReturnFromAbsence(since, returnedAt);
        TransitionTo(new SchedulerState.PostBreakGrace(until, resume), reason: reason, at: now);
        return [Persist, MenuRefresh];
    }

    /// <summary>The quiet minute is over. Decide what the gap meant.</summary>
    internal List<SchedulerEffect> ApplyGrace(GraceResume resume, DateTimeOffset now) => resume switch
    {
        GraceResume.ReturnFromAbsence absence => EndAbsence(absence.Since, absence.ReturnedAt, now),
        // Written by an earlier build, which measured the gap back from the end of the grace.
        GraceResume.ApplyGap gap => EndAbsence(now.AddSeconds(-gap.Seconds), returnedAt: now, now),
        GraceResume.AfterSuppression => ResumeAfterSuppression(now),
        _ => [],
    };

    /// <summary>
    /// A break cut short by a closed lid picks up where it left off if the user came back before the
    /// break was due to end; otherwise it is judged by the completion rule.
    /// </summary>
    /// <remarks>
    /// The return is what is measured, not the moment it is noticed: a wake is only confirmed at the
    /// end of the quiet minute, and that minute must not tip a break the user came back to in time
    /// into one judged as over.
    /// </remarks>
    internal List<SchedulerEffect> ResumeInterruptedBreak(DateTimeOffset returnedAt, DateTimeOffset now)
    {
        if (snapshot.InterruptedBreak is not { } interrupted)
        {
            return [];
        }
        if (returnedAt >= interrupted.PlannedEnd)
        {
            return SettleInterruptedBreak(now);
        }
        snapshot.InterruptedBreak = null;

        var resumedStart = now.AddSeconds(-interrupted.ElapsedSeconds);
        TransitionTo(new SchedulerState.FullBreak(resumedStart), reason: "break resumed after wake", at: now);
        var plan = new BreakPlan(resumedStart, config.BreakSeconds, Resumed: true);
        return [new SchedulerEffect.StartFullBreak(plan), Persist, MenuRefresh];
    }

    /// <summary>
    /// Judges an interrupted break that is over by the completion rule, and says so with the same
    /// EndFullBreak a break on screen ends with.
    /// </summary>
    /// <remarks>
    /// The coordinator, which kept the session the lid closed on, writes the record from it: without
    /// the effect it never learnt the break had happened, and the menu and the strength planner both
    /// read history.
    /// </remarks>
    internal List<SchedulerEffect> SettleInterruptedBreak(DateTimeOffset now)
    {
        if (snapshot.InterruptedBreak is not { } interrupted)
        {
            return [];
        }
        snapshot.InterruptedBreak = null;
        if (InterruptedBreakCounts(interrupted))
        {
            snapshot.DoneToday += 1;
            snapshot.LastCompletedBreakAt = now;
            RecordBout(interrupted.StartedAt);
            StartFreshInterval(now);
            var outcome = new BreakOutcome.Completed(interrupted.CompletedBlocks, interrupted.TotalBlocks, interrupted.ElapsedSeconds);
            return [new SchedulerEffect.EndFullBreak(outcome), Persist, MenuRefresh];
        }
        snapshot.SkipsToday += 1;
        RescheduleAfterSkip(now);
        return [new SchedulerEffect.EndFullBreak(new BreakOutcome.Skipped(interrupted.CompletedBlocks)), Persist, MenuRefresh];
    }

    internal bool InterruptedBreakCounts(InterruptedBreak interrupted) =>
        MeetsCompletionRule(interrupted.CompletedBlocks, interrupted.TotalBlocks, interrupted.ElapsedSeconds, config);

    /// <summary>The app was not running for a while.</summary>
    /// <remarks>
    /// Time movez could not observe is time it will not judge. A running app knows from the idle
    /// clock whether the user was at the keyboard; an app that was not running knows nothing, so the
    /// countdown is moved forward by the gap rather than credited as a break. A gap as long as the
    /// sitting interval is standby, exactly as the same stretch of idle would be.
    /// </remarks>
    internal List<SchedulerEffect> ApplyLaunchGap(int seconds, DateTimeOffset now)
    {
        if (snapshot.State.IsBreakSurfaceVisible)
        {
            // Whatever was on screen died with the process, however briefly it was gone. There is
            // nothing left to resume, and a scheduler left in FullBreak would wait for an overlay
            // that no longer exists.
            RollDayCountersIfStale(now);
            return StartFreshSession(now, reason: "relaunched with a break on screen");
        }

        if (seconds <= SignalAggregator.TickGapThresholdSeconds)
        {
            return RollDayIfStale(now);
        }

        if (snapshot.State is SchedulerState.Paused or SchedulerState.OffHours)
        {
            // A pause and a closed working day outrank a gap, exactly as they do a closed lid.
            return RollDayIfStale(now);
        }

        if (EndAdHocSessionAfterGap(seconds, now) is { } ended)
        {
            RollDayCountersIfStale(now);
            return ended;
        }

        if (seconds >= config.SitSeconds)
        {
            // Standby, applied to a launch: a gap that long has outlasted the interval it
            // interrupted, so there is nothing left to carry forward. The counters are the day's, not
            // the session's, and only midnight moves them.
            RollDayCountersIfStale(now);
            return StartFreshSession(now, reason: Text($"gone {seconds / 60} min — standby"));
        }

        return ShiftInterval(seconds, now);
    }

    /// <summary>
    /// Moves the bout forward by the time the app was not watching, so the user keeps exactly the
    /// countdown they had.
    /// </summary>
    /// <remarks>
    /// <c>BoutStartedAt</c> moves with the due times rather than staying put: <see cref="Apply"/>
    /// recomputes from it whenever a setting changes, so the two drifting apart would show up later as
    /// a countdown that jumps for no reason the user can see.
    /// </remarks>
    private List<SchedulerEffect> ShiftInterval(int seconds, DateTimeOffset now)
    {
        var gap = TimeSpan.FromSeconds(seconds);
        snapshot.BoutStartedAt += gap;
        snapshot.NextFullDueAt += gap;
        snapshot.NextMicroDueAt += gap;
        snapshot.MicroAnchorAt += gap;
        snapshot.DueAtAway += gap;
        RollDayCountersIfStale(now);

        snapshot.DeferredFullDueAt += gap;

        var reason = Text($"relaunched after {seconds} s — countdown moved on");
        TransitionTo(Shifted(snapshot.State, gap), reason: reason, at: now);
        return [Persist, MenuRefresh];
    }

    /// <summary>
    /// A state with every date it carries moved on by the time the app was not running, so a snooze
    /// keeps the minutes it had left and an absence measures only the stretch movez was awake to see.
    /// <c>since + gap</c> can never overtake now: the user was already away when the app went down.
    /// </summary>
    internal static SchedulerState Shifted(SchedulerState state, TimeSpan gap) => state switch
    {
        SchedulerState.Away away => new SchedulerState.Away(away.Since + gap),
        SchedulerState.Snoozed snoozed => new SchedulerState.Snoozed(snoozed.Until + gap),
        SchedulerState.PendingFull pending => new SchedulerState.PendingFull(pending.Since + gap),
        SchedulerState.Suppressed suppressed => new SchedulerState.Suppressed(suppressed.Since + gap, suppressed.DeferredFullDue + gap),
        SchedulerState.PostBreakGrace { ResumeTo: GraceResume.ReturnFromAbsence absence } grace =>
            new SchedulerState.PostBreakGrace(
                grace.Until + gap,
                new GraceResume.ReturnFromAbsence(absence.Since + gap, absence.ReturnedAt + gap)),
        SchedulerState.PostBreakGrace grace => new SchedulerState.PostBreakGrace(grace.Until + gap, grace.ResumeTo),
        _ => state,
    };

    /// <summary>Midnight, crossed while the app was running or while it was gone.</summary>
    /// <remarks>
    /// The counters and the routine seed key off <c>DayKey</c>, so a stale one is rolled forward
    /// before anything reads it — otherwise Monday opens with Friday's numbers and Friday's routines.
    /// The sitting bout is deliberately not rolled with them: a body fifteen minutes from a break at
    /// 23:45 is fifteen minutes from a break at 00:01, and handing it a fresh fifty-five minutes there
    /// is the one thing a break reminder must never do. Nor is the state touched — a break on screen,
    /// a call in progress, a pause and an absence all outlast midnight the same way they outlast a
    /// closed lid.
    /// </remarks>
    internal List<SchedulerEffect> RollDayIfStale(DateTimeOffset now)
    {
        if (!RollDayCountersIfStale(now))
        {
            return [];
        }
        // A self-transition: nothing moves, but the log is the only place this is visible.
        TransitionTo(snapshot.State, reason: "midnight — a new day's counters", at: now);
        return [Persist, MenuRefresh];
    }

    /// <summary>
    /// True when a gap swallowed the opening of a working day, which is the one thing other than
    /// midnight that ends a day. Length alone no longer resets anything: a long absence is standby,
    /// and standby leaves the day's counters where they are.
    /// </summary>
    internal bool CrossedWorkingDayOpening(int gapSeconds, DateTimeOffset now)
    {
        var since = now.AddSeconds(-gapSeconds);
        if (config.WorkingHours.NextStart(since, config.Calendar) is not { } start || start > now)
        {
            return false;
        }
        // A window that runs to midnight and opens again at midnight never closed: what the gap
        // crossed is a day boundary, not the start of a working day. Someone who works 00:00–24:00
        // and steps away at 23:55 comes back to the countdown they left.
        return !config.WorkingHours.IsWithin(start.AddSeconds(-1), config.Calendar);
    }

    /// <summary>
    /// Everything scoped to one calendar day, and nothing else. The sitting bout is not one of those
    /// things — see <see cref="RollDayIfStale"/>.
    /// </summary>
    private void RollDayCounters(DateTimeOffset now)
    {
        snapshot.DoneToday = 0;
        snapshot.SnoozedToday = 0;
        snapshot.SkipsToday = 0;
        snapshot.LongestBoutSeconds = 0;
        snapshot.MicroEmphasisIndex = 0;
        snapshot.DayKey = DayKey.Key(now, config.Calendar.TimeZone);
    }

    /// <summary>Rolls the day-scoped counters when the calendar day has moved on. True when it did.</summary>
    internal bool RollDayCountersIfStale(DateTimeOffset now)
    {
        if (snapshot.DayKey.Length == 0)
        {
            return false;
        }
        if (DayKey.Key(now, config.Calendar.TimeZone) == snapshot.DayKey)
        {
            return false;
        }
        RollDayCounters(now);
        return true;
    }

    /// <summary>A new sitting session: the interval starts from now and nothing is owed from the last one.</summary>
    /// <remarks>
    /// The three transients cleared here are kept across midnight on purpose — a break interrupted at
    /// 23:58 must still resume, an absence handled at 23:59:58 must still be reversible while its
    /// toast is up, and a break deferred by a call still in progress is still owed. They are only moot
    /// once the session they belong to has genuinely ended.
    /// </remarks>
    internal List<SchedulerEffect> StartFreshSession(DateTimeOffset now, string reason)
    {
        snapshot.InterruptedBreak = null;
        snapshot.CreditRestore = null;
        snapshot.DeferredFullDueAt = null;
        ClearAwayMarkers();
        StartFreshInterval(now);
        TransitionTo(new SchedulerState.Sitting(), reason: reason, at: now);
        return [Persist, MenuRefresh];
    }

    /// <summary>
    /// A working day that opened while movez was not watching: the counters start again, the interval
    /// starts again, the settings do not.
    /// </summary>
    internal List<SchedulerEffect> ResetDay(DateTimeOffset now, string reason)
    {
        // Unconditional: a working day that opened during the gap is a new day, whether or not the
        // calendar day has turned over with it.
        RollDayCounters(now);
        return StartFreshSession(now, reason: reason);
    }
}
