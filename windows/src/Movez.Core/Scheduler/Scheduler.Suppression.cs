namespace Movez.Core.Scheduler;

/// <summary>
/// Suppression (research §4.4): a break that comes due during a call, a screen share or a
/// fullscreen presentation is deferred, never dropped and never reset. The countdown keeps running;
/// only the interruption waits.
/// </summary>
public sealed partial class Scheduler
{
    internal List<SchedulerEffect> HandleSignals(SignalSnapshot signals, DateTimeOffset now) =>
        signals.Suppressing ? BeginSuppression(signals.Reason, now) : EndSuppression(now);

    private List<SchedulerEffect> BeginSuppression(SuppressionReason? reason, DateTimeOffset now)
    {
        DateTimeOffset? deferred = null;
        List<SchedulerEffect> effects = [];

        switch (snapshot.State)
        {
            case SchedulerState.Sitting:
                break;
            case SchedulerState.PendingFull or SchedulerState.Snoozed:
                // A snooze that runs out during a call must not put the heads-up on screen for the two
                // seconds it takes the next poll to notice.
                deferred = snapshot.NextFullDueAt;
                break;
            case SchedulerState.HeadsUp headsUp:
                deferred = headsUp.DeferredSince ?? snapshot.NextFullDueAt;
                effects.Add(HideHeadsUp);
                break;
            case SchedulerState.PostBreakGrace { ResumeTo: GraceResume.AfterSuppression }:
                // The call, share or presentation came back inside the grace after it: a rejoined
                // call or a back-to-back meeting. It is the same deferral, still waiting.
                deferred = snapshot.DeferredFullDueAt;
                break;
            default:
                // A break already on screen is left alone — a micro-break as much as a full one,
                // since both are a few seconds from over and taking one down loses it entirely: its
                // re-anchor lands inside the quiet zone before the full break, where a micro-break is
                // dropped. Paused and off-hours outrank a call too.
                return [];
        }

        snapshot.DeferredFullDueAt = deferred ?? snapshot.DeferredFullDueAt;
        snapshot.DeferredReason = reason ?? snapshot.DeferredReason;
        TransitionTo(new SchedulerState.Suppressed(now, deferred), reason: "call or screen share", at: now);
        return [.. effects, Persist, MenuRefresh];
    }

    private List<SchedulerEffect> EndSuppression(DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.Suppressed)
        {
            return [];
        }
        var until = now.AddSeconds(config.PostSuppressionGraceSeconds);
        TransitionTo(new SchedulerState.PostBreakGrace(until, new GraceResume.AfterSuppression()), reason: "signals cleared", at: now);
        return [Persist, MenuRefresh];
    }

    /// <summary>
    /// The grace after a call is over. A deferred break is served only while it is still owed: a
    /// countdown that has since been moved on (an absence the user took during the grace, say) owes
    /// nothing yet, and its deferral is dropped rather than served early.
    /// </summary>
    internal List<SchedulerEffect> ResumeAfterSuppression(DateTimeOffset now)
    {
        var owed = snapshot.NextFullDueAt is { } due && now >= due;
        if (!owed)
        {
            snapshot.DeferredFullDueAt = null;
            snapshot.DeferredReason = null;
        }
        if (snapshot.DeferredFullDueAt is null)
        {
            TransitionTo(new SchedulerState.Sitting(), reason: "back from a call, nothing was due", at: now);
            return [Persist, MenuRefresh];
        }
        return EnterPendingFull(now);
    }

    /// <summary>
    /// While suppressed the countdown still runs; reaching zero simply records that a break is
    /// waiting, at its original due time.
    /// </summary>
    internal List<SchedulerEffect> TickSuppressed(DateTimeOffset since, DateTimeOffset? deferredFullDue, DateTimeOffset now)
    {
        List<SchedulerEffect> effects = [];

        if (deferredFullDue is null && snapshot.NextFullDueAt is { } due && now >= due)
        {
            snapshot.DeferredFullDueAt = due;
            TransitionTo(new SchedulerState.Suppressed(since, due), reason: "break deferred", at: now);
            effects.AddRange([Persist, MenuRefresh]);
        }

        if (snapshot.NextMicroDueAt is { } micro && now >= micro)
        {
            // A micro-break during a call is simply not worth having.
            AbandonMicroCycle(now);
            effects.Add(Persist);
        }
        return effects;
    }
}
