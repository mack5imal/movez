namespace Movez.Core.Scheduler;

/// <summary>Manual pause and the Focus filter (research §4.5).</summary>
/// <remarks>
/// A pause never costs the user the time they have already sat: the remaining countdown is put in a
/// drawer and handed back when the pause lifts. A Focus filter turning off does not lift a pause the
/// user set by hand.
/// </remarks>
public sealed partial class Scheduler
{
    /// <summary>Pass null seconds for "the rest of the day".</summary>
    internal List<SchedulerEffect> Pause(int? seconds, bool focusInitiated, DateTimeOffset now)
    {
        if (snapshot.State is SchedulerState.FullBreak)
        {
            return [];
        }
        if (snapshot.State is SchedulerState.Paused)
        {
            return ExtendOrSwitchPause(seconds, focusInitiated, now);
        }

        var wasPolling = PollingRequired;
        var effects = DismissSurfaces(now);

        snapshot.RemainingAtPauseSeconds = snapshot.NextFullDueAt is { } due ? Math.Max(0, (int)Seconds(due, now)) : null;
        snapshot.PauseStartedAt = now;
        snapshot.PauseIsFocusInitiated = focusInitiated;
        // A pause taken while away replaces the absence; its put-away countdowns would otherwise be
        // read by the next return as if they were still current.
        ClearAwayMarkers();
        var until = PauseEnd(seconds, focusInitiated, now);
        TransitionTo(new SchedulerState.Paused(until), reason: focusInitiated ? "focus filter" : "paused by hand", at: now);

        effects.AddRange([Persist, MenuRefresh]);
        if (wasPolling)
        {
            effects.Add(new SchedulerEffect.PollingChanged(false));
        }
        return effects;
    }

    private DateTimeOffset? PauseEnd(int? seconds, bool focusInitiated, DateTimeOffset now)
    {
        if (focusInitiated)
        {
            return null;
        }
        if (seconds is { } length)
        {
            return now.AddSeconds(length);
        }
        // "Rest of the day" runs to the end of working hours, or to midnight on a day off.
        return config.WorkingHours.EndOfToday(now, config.Calendar)
            ?? config.Calendar.StartOfDay(now).AddSeconds(24 * 3600 - 60);
    }

    private List<SchedulerEffect> ExtendOrSwitchPause(int? seconds, bool focusInitiated, DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.Paused)
        {
            return [];
        }
        // A Focus turning on over a pause the user set by hand changes nothing. The deliberate choice
        // outranks the automatic one — and rewriting it would both lengthen the pause to the end of
        // the day and leave the Focus unable to lift what it did not set.
        if (focusInitiated && !snapshot.PauseIsFocusInitiated)
        {
            return [];
        }

        snapshot.PauseIsFocusInitiated = focusInitiated;
        var until = PauseEnd(seconds, focusInitiated, now);
        TransitionTo(new SchedulerState.Paused(until), reason: "pause changed", at: now);
        return [Persist, MenuRefresh];
    }

    /// <summary>
    /// A pause with no end (a Focus pause) is left alone: extending it from now turned "until the
    /// Focus ends" into a timed pause, which then lifted with the Focus still on and left the Focus
    /// ending with nothing to lift.
    /// </summary>
    internal List<SchedulerEffect> ExtendPause(int seconds, DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.Paused { Until: { } until })
        {
            return [];
        }
        var extended = until.AddSeconds(seconds);
        TransitionTo(new SchedulerState.Paused(extended), reason: "pause extended", at: now);
        return [Persist, MenuRefresh];
    }

    internal List<SchedulerEffect> ResumeFromPause(DateTimeOffset now, bool focusInitiated, string reason)
    {
        if (snapshot.State is not SchedulerState.Paused)
        {
            return [];
        }
        // A Focus filter switching off must not cancel a pause the user set deliberately.
        if (focusInitiated && !snapshot.PauseIsFocusInitiated)
        {
            return [];
        }

        // A pause can outlast the working day (a Focus left on overnight, say). Ending outside
        // working hours goes straight to off hours, and ending after a working day opened starts
        // that day fresh, as the opening itself would have: the countdown the pause put away belongs
        // to yesterday.
        if (!snapshot.AdHocSession && !config.WorkingHours.IsWithin(now, config.Calendar))
        {
            ClearPauseBookkeeping();
            return EnterOffHours(now, reason: $"{reason}, outside working hours");
        }
        if (snapshot.PauseStartedAt is { } started
            && CrossedWorkingDayOpening(Math.Max(0, (int)Seconds(now, started)), now))
        {
            ClearPauseBookkeeping();
            RollDayCountersIfStale(now);
            return [new SchedulerEffect.PollingChanged(true), .. StartFreshSession(now, reason: $"{reason}, a working day opened during it")];
        }

        // The bout moves on with the countdown the pause hands back, as it does for an absence, so
        // the time spent paused is never counted as time sat.
        if (snapshot.PauseStartedAt is { } pausedAt)
        {
            snapshot.BoutStartedAt += now - pausedAt;
        }
        var effects = EndPauseBookkeeping(now);
        TransitionTo(new SchedulerState.Sitting(), reason: reason, at: now);
        effects.AddRange([Persist, MenuRefresh]);
        return effects;
    }

    private void ClearPauseBookkeeping()
    {
        snapshot.RemainingAtPauseSeconds = null;
        snapshot.PauseStartedAt = null;
        snapshot.PauseIsFocusInitiated = false;
    }

    /// <summary>Restores the countdown a pause was holding and turns polling back on.</summary>
    internal List<SchedulerEffect> EndPauseBookkeeping(DateTimeOffset now)
    {
        var remaining = snapshot.RemainingAtPauseSeconds ?? config.SitSeconds;
        snapshot.NextFullDueAt = now.AddSeconds(remaining);
        AbandonMicroCycle(now);
        ClearPauseBookkeeping();
        return [new SchedulerEffect.PollingChanged(true)];
    }

    internal List<SchedulerEffect> TickPaused(DateTimeOffset? until, DateTimeOffset now)
    {
        if (until is not { } end || now < end)
        {
            return [];
        }
        return ResumeFromPause(now, focusInitiated: false, reason: "pause elapsed");
    }
}
