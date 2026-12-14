namespace Movez.Core.Scheduler;

/// <summary>
/// The whole of the scheduler's mutable state, persisted on every transition so a crash, a
/// relaunch or a reboot resumes exactly where it left off.
/// </summary>
/// <remarks>
/// A record struct, so it is copied as Swift's struct is: a snapshot read out of the scheduler
/// never changes behind the reader's back. Every member it holds is itself a value or immutable.
/// </remarks>
public record struct SchedulerSnapshot
{
    public SchedulerSnapshot(DateTimeOffset now, string dayKey = "")
    {
        BoutStartedAt = now;
        DayKey = dayKey;
    }

    public SchedulerState State { get; set; } = new SchedulerState.Sitting();
    public DateTimeOffset BoutStartedAt { get; set; }
    public DateTimeOffset? LastCompletedBreakAt { get; set; }
    public DateTimeOffset? NextFullDueAt { get; set; }
    public DateTimeOffset? NextMicroDueAt { get; set; }

    public int SnoozesUsedThisBreak { get; set; }
    public int? SnoozeAllowanceThisBreak { get; set; }
    public bool MicroSnoozeUsed { get; set; }
    public DateTimeOffset? MicroAnchorAt { get; set; }

    public int SkipsToday { get; set; }
    public int DoneToday { get; set; }
    public int SnoozedToday { get; set; }
    public int LongestBoutSeconds { get; set; }
    public string DayKey { get; set; } = "";

    /// <summary>
    /// The countdown as it stood when the user walked away or paused, so it can be handed back
    /// untouched rather than restarted.
    /// </summary>
    public int? RemainingAtAwaySeconds { get; set; }
    public DateTimeOffset? DueAtAway { get; set; }

    /// <summary>
    /// The micro-break countdown as it stood when the user walked away, for the pause behaviour.
    /// Null when no micro-break was scheduled.
    /// </summary>
    public int? RemainingMicroAtAwaySeconds { get; set; }

    /// <summary>
    /// When the last absence ended, however it ended. An absence cannot begin before it, or the
    /// same idle minutes are counted again by the next poll after a wake nobody was there for.
    /// </summary>
    public DateTimeOffset? LastAbsenceEndedAt { get; set; }

    /// <summary>
    /// The largest input age seen since the user went away. Idle time only grows until something is
    /// touched, so a reading below it is the evidence of a return.
    /// </summary>
    public int? AwayInputAge { get; set; }

    /// <summary>
    /// The input age the last poll reported, and when. A display that sleeps or a screen that locks
    /// from inactivity is a user who left when they last touched anything, not when the screen went
    /// dark.
    /// </summary>
    public int? LastInputAgeSeconds { get; set; }
    public DateTimeOffset? LastInputReadAt { get; set; }
    public int? RemainingAtPauseSeconds { get; set; }

    /// <summary>When the pause began, so its end can tell whether a working day opened during it.</summary>
    public DateTimeOffset? PauseStartedAt { get; set; }
    public bool PauseIsFocusInitiated { get; set; }
    public InterruptedBreak? InterruptedBreak { get; set; }
    public DateTimeOffset? DeferredFullDueAt { get; set; }
    public SuppressionReason? DeferredReason { get; set; }
    public CreditRestore? CreditRestore { get; set; }
    public bool AdHocSession { get; set; }
    public DateTimeOffset? AdHocSessionStartedAt { get; set; }

    /// <summary>
    /// When the file this snapshot came from was written — the app's proof of life, so a relaunch
    /// can tell whether it was gone for two minutes or two days.
    /// </summary>
    /// <remarks>
    /// Stamped on the way to disk and cleared on the way back, so it is null in memory by design —
    /// which also means two snapshots that differ only in <c>SavedAt</c> are not equal.
    /// </remarks>
    public DateTimeOffset? SavedAt { get; set; }

    /// <summary>
    /// How many micro-breaks have closed today, which seeds the next one's draw. The name is left
    /// over from the emphasis rotation it used to drive; it stays because the saved state is keyed
    /// by it on the Mac.
    /// </summary>
    public int MicroEmphasisIndex { get; set; }
    public TransitionLog Transitions { get; set; } = new();

    /// <summary>Seconds until the next full break, or null when nothing is scheduled.</summary>
    public readonly int? SecondsUntilFullBreak(DateTimeOffset now) =>
        NextFullDueAt is { } due ? Math.Max(0, (int)(due - now).TotalSeconds) : null;
}

/// <summary>A full break that sleep or a locked screen cut short.</summary>
public sealed record InterruptedBreak(
    DateTimeOffset StartedAt,
    DateTimeOffset PlannedEnd,
    int ElapsedSeconds,
    int CompletedBlocks,
    int TotalBlocks);

/// <summary>
/// Enough of the snapshot to undo what an absence did to the countdowns when the user taps "I was
/// sitting". The name is from when an absence was credited as a break; it stays so a persisted one
/// still decodes.
/// </summary>
public sealed record CreditRestore(
    DateTimeOffset BoutStartedAt,
    DateTimeOffset? NextFullDueAt,
    DateTimeOffset? NextMicroDueAt,
    DateTimeOffset? MicroAnchorAt,
    DateTimeOffset? LastCompletedBreakAt,
    int DoneToday,
    int LongestBoutSeconds,
    DateTimeOffset ExpiresAt);
