namespace Movez.Core.Scheduler;

/// <summary>Where the scheduler resumes after a grace period ends.</summary>
public abstract record GraceResume
{
    private GraceResume()
    {
    }

    /// <summary>A wake or unlock: judge the absence from when it began to when the machine came back.</summary>
    /// <remarks>
    /// Dates rather than a length, so a later notification for the same wake can keep the earliest
    /// start instead of overwriting the whole absence with its own, smaller gap.
    /// </remarks>
    public sealed record ReturnFromAbsence(DateTimeOffset Since, DateTimeOffset ReturnedAt) : GraceResume;

    /// <summary>
    /// What earlier builds wrote for a wake. Still decoded, so a saved state written mid-grace by one
    /// of them loads; nothing writes it any more.
    /// </summary>
    public sealed record ApplyGap(int Seconds) : GraceResume;

    /// <summary>A call or screen share ended: serve the deferred break, or go back to sitting.</summary>
    public sealed record AfterSuppression : GraceResume;
}

/// <summary>Every state the scheduler can be in (research §5).</summary>
/// <remarks>
/// A closed hierarchy of records, so two states are equal exactly when Swift's enum cases with
/// their associated values would be.
/// </remarks>
public abstract record SchedulerState
{
    private SchedulerState()
    {
    }

    public sealed record OffHours : SchedulerState;

    public sealed record Paused(DateTimeOffset? Until) : SchedulerState;

    public sealed record Sitting : SchedulerState;

    public sealed record Away(DateTimeOffset Since) : SchedulerState;

    public sealed record Suppressed(DateTimeOffset Since, DateTimeOffset? DeferredFullDue) : SchedulerState;

    public sealed record PendingFull(DateTimeOffset Since) : SchedulerState;

    public sealed record HeadsUp(DateTimeOffset StartedAt, DateTimeOffset? DeferredSince) : SchedulerState;

    public sealed record Snoozed(DateTimeOffset Until) : SchedulerState;

    public sealed record MicroCountIn(DateTimeOffset StartedAt) : SchedulerState;

    public sealed record MicroRunning(DateTimeOffset StartedAt) : SchedulerState;

    public sealed record FullBreak(DateTimeOffset StartedAt) : SchedulerState;

    public sealed record PostBreakGrace(DateTimeOffset Until, GraceResume ResumeTo) : SchedulerState;

    /// <summary>A short, stable label for the transition log and the debug inspector.</summary>
    public string Name => this switch
    {
        OffHours => "off_hours",
        Paused => "paused",
        Sitting => "sitting",
        Away => "away",
        Suppressed => "suppressed",
        PendingFull => "pending_full",
        HeadsUp => "heads_up",
        Snoozed => "snoozed",
        MicroCountIn => "micro_count_in",
        MicroRunning => "micro_running",
        FullBreak => "full_break",
        PostBreakGrace => "post_break_grace",
        _ => throw new InvalidOperationException("an unknown scheduler state"),
    };

    /// <summary>True while a full break is on screen in any form.</summary>
    public bool IsBreakSurfaceVisible => this is HeadsUp or FullBreak or MicroCountIn or MicroRunning;

    /// <summary>
    /// The states an idle stretch may interrupt. A running full break is not one of them: the user
    /// standing still during a stretch is the point.
    /// </summary>
    public bool InterruptibleByIdle => this is Sitting or PendingFull or HeadsUp or MicroCountIn or MicroRunning;

    /// <summary>The sitting countdown only runs in these states.</summary>
    public bool CountdownRuns => this is Sitting or Suppressed or PendingFull or MicroCountIn or MicroRunning;
}
