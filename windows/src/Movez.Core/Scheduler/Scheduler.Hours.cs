namespace Movez.Core.Scheduler;

/// <summary>Working hours and ad-hoc sessions (research §4.9).</summary>
/// <remarks>
/// Outside working hours movez is silent and stops polling entirely. The user can still start a
/// session by hand — an evening of work gets the same treatment as a weekday.
/// </remarks>
public sealed partial class Scheduler
{
    /// <summary>DECISIONS 16: an ad-hoc session also ends at a four-hour gap.</summary>
    public const int AdHocGapSeconds = 4 * 3600;

    /// <summary>Called at the top of every tick, before the state machine runs.</summary>
    internal List<SchedulerEffect> ApplyWorkingHours(DateTimeOffset now)
    {
        if (snapshot.AdHocSession)
        {
            return EndAdHocSessionIfStale(now);
        }

        var within = config.WorkingHours.IsWithin(now, config.Calendar);
        switch (snapshot.State)
        {
            case SchedulerState.OffHours:
                return within ? OpenWorkingDay(now) : [];
            case SchedulerState.Paused or SchedulerState.FullBreak:
                // A pause outlasts the working day, and a break already running is allowed to finish.
                return [];
            default:
                return within ? [] : EnterOffHours(now, reason: "outside working hours");
        }
    }

    internal List<SchedulerEffect> EnterOffHours(DateTimeOffset now, string reason)
    {
        var wasPolling = PollingRequired;
        var effects = DismissSurfaces(now);
        snapshot.AdHocSession = false;
        snapshot.AdHocSessionStartedAt = null;
        ClearAwayMarkers();
        TransitionTo(new SchedulerState.OffHours(), reason: reason, at: now);
        effects.AddRange([Persist, MenuRefresh]);
        if (wasPolling)
        {
            effects.Add(new SchedulerEffect.PollingChanged(false));
        }
        return effects;
    }

    /// <summary>The working day opens with a clean interval and clean counters.</summary>
    /// <remarks>
    /// One branch, not two: midnight has usually rolled the counters already
    /// (<see cref="RollDayIfStale"/>), so a "is this a new day?" test would read false by 09:00 and
    /// skip the roll that a session running through the night still needs.
    /// </remarks>
    private List<SchedulerEffect> OpenWorkingDay(DateTimeOffset now)
    {
        RollDayCountersIfStale(now);
        return [new SchedulerEffect.PollingChanged(true), .. StartFreshSession(now, reason: "working hours started")];
    }

    internal List<SchedulerEffect> BeginAdHocSession(DateTimeOffset now)
    {
        snapshot.AdHocSession = true;
        snapshot.AdHocSessionStartedAt = now;
        // Rolls as well as stamps: a session started at 00:30 must not carry yesterday's counters.
        RollDayCountersIfStale(now);
        snapshot.DayKey = DayKey.Key(now, config.Calendar.TimeZone);
        StartFreshInterval(now);
        TransitionTo(new SchedulerState.Sitting(), reason: "session started by hand", at: now);
        return [new SchedulerEffect.PollingChanged(true), Persist, MenuRefresh];
    }

    internal List<SchedulerEffect> EndAdHocSession(DateTimeOffset now)
    {
        if (!snapshot.AdHocSession)
        {
            return [];
        }
        return EnterOffHours(now, reason: "session ended");
    }

    /// <summary>
    /// An ad-hoc session does not survive midnight, though a break already running when the clock
    /// strikes twelve is allowed to finish: the next tick after it ends the session.
    /// </summary>
    private List<SchedulerEffect> EndAdHocSessionIfStale(DateTimeOffset now)
    {
        if (snapshot.AdHocSessionStartedAt is not { } started)
        {
            return [];
        }
        if (config.Calendar.IsDateInSameDay(now, started))
        {
            return [];
        }
        if (snapshot.State is SchedulerState.FullBreak)
        {
            return [];
        }
        return EnterOffHours(now, reason: "session ended at midnight");
    }

    /// <summary>
    /// DECISIONS 16: an ad-hoc session also ends at a four-hour gap, a lid closed or the app quit for
    /// that long. Null when the gap leaves the session running.
    /// </summary>
    internal List<SchedulerEffect>? EndAdHocSessionAfterGap(int seconds, DateTimeOffset now)
    {
        if (!snapshot.AdHocSession || seconds < AdHocGapSeconds)
        {
            return null;
        }
        return EnterOffHours(now, reason: Text($"session ended after {seconds / 3600} h away"));
    }

    /// <summary>The next time the working day opens, for the off-hours menu.</summary>
    public DateTimeOffset? NextWorkingStart(DateTimeOffset after) =>
        config.WorkingHours.NextStart(after, config.Calendar);
}
