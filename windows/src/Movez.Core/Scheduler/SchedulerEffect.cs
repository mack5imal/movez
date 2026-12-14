using System.Globalization;
using Movez.Core.History;
using Movez.Core.Library;

namespace Movez.Core.Scheduler;

/// <summary>The chimes the app can play.</summary>
public enum Chime
{
    [RawValue("headsUp")] HeadsUp,
    [RawValue("transition")] Transition,
    [RawValue("completion")] Completion,

    /// <summary>
    /// One soft note as the away toast appears, so a toast that lands while the user is still
    /// turning back to the screen is not missed.
    /// </summary>
    [RawValue("toast")] Toast,

    /// <summary>
    /// The quietest note of the five, as the micro-break's count-in appears. The panel takes no
    /// focus and opens on whichever display the pointer is on, so in silence its thirty seconds run
    /// out unnoticed — which is a micro-break lost to a user who would have taken it.
    /// </summary>
    [RawValue("microCountIn")] MicroCountIn,
}

public static class ChimeExtensions
{
    public static IReadOnlyList<Chime> AllCases => RawValues.AllCases<Chime>();

    public static string RawValue(this Chime chime) => RawValues.Of(chime);

    public static string ResourceName(this Chime chime) => chime switch
    {
        Chime.HeadsUp => "headsup",
        Chime.Transition => "transition",
        Chime.Completion => "completion",
        Chime.Toast => "toast",
        Chime.MicroCountIn => "microcountin",
        _ => throw new ArgumentOutOfRangeException(nameof(chime), chime, null),
    };
}

/// <summary>What the heads-up panel needs to render itself.</summary>
public sealed record HeadsUpInfo
{
    public DateTimeOffset DueAt { get; init; }

    public DateTimeOffset StartsAt { get; init; }

    /// <summary>
    /// When the current sitting stretch began: the bout start, which a completed break and a
    /// standby or reset absence move to their end, and a paused absence shifts forward by its length.
    /// </summary>
    public DateTimeOffset SittingSince { get; init; }

    public int SittingSeconds { get; init; }

    public int SnoozesLeft { get; init; }

    public int MaxSnoozes { get; init; }

    public int SkipsToday { get; init; }

    public bool Deferred { get; init; }

    public DateTimeOffset? DeferredSince { get; init; }

    public int? DeferredForSeconds { get; init; }

    public SuppressionReason? DeferredReason { get; init; }

    /// <summary>A break that waited more than half an hour says so, and gets one snooze instead of two.</summary>
    public bool ShowDeferredBadge { get; init; }

    /// <summary>
    /// What kind of break is coming, and roughly how many minutes it runs. The scheduler leaves
    /// both empty, since it never knows what a break holds; the coordinator fills them in from the
    /// break it has planned before any surface sees the heads-up.
    /// </summary>
    public BreakKind? BreakKind { get; init; }

    public int? BreakMinutes { get; init; }
}

/// <summary>The scheduler's half of a break. The coordinator attaches the generated routine.</summary>
/// <param name="Resumed">
/// Set only when a break the lid closed on picks up again, so the coordinator serves the session it
/// kept rather than the break the heads-up announced. Any other start is a fresh break, even when
/// the scheduler had an interruption on its books a moment before.
/// </param>
public sealed record BreakPlan(DateTimeOffset StartedAt, int Seconds, bool Deferred = false, bool Resumed = false);

/// <summary>How a break finished.</summary>
public abstract record BreakOutcome
{
    private BreakOutcome()
    {
    }

    public sealed record Completed(int CompletedBlocks, int TotalBlocks, int Elapsed) : BreakOutcome;

    public sealed record Skipped(int CompletedBlocks) : BreakOutcome;

    public sealed record Snoozed : BreakOutcome;

    public sealed record Interrupted : BreakOutcome;
}

/// <summary>What the micro-break panel needs.</summary>
public sealed record MicroInfo(DateTimeOffset StartsAt, int CountInSeconds, int Seconds);

/// <summary>An absence long enough to have moved the countdowns, for the history.</summary>
public sealed record AbsenceRecord(AwayBehaviour Behaviour, int AwaySeconds);

/// <summary>The away toast.</summary>
/// <param name="Behaviour">What the absence did: reset the countdowns, or paused them.</param>
/// <param name="SecondsOnScreen">
/// How long "I was sitting" stays available, which is how long the toast stays on screen.
/// </param>
public sealed record ToastInfo(
    AwayBehaviour Behaviour,
    int AwaySeconds,
    DateTimeOffset? NextBreakAt,
    ToastReversal Reversal,
    int SecondsOnScreen = ToastInfo.DefaultSecondsOnScreen)
{
    /// <summary>
    /// Fifteen, not the handoff's six: the toast usually lands the moment a display wakes, and six
    /// seconds had gone before a hand reached the trackpad (<c>docs/DECISIONS.md</c> 23a).
    /// </summary>
    public const int DefaultSecondsOnScreen = 15;
}

/// <summary>What became of a break that was never started, so the coordinator can write it down.</summary>
/// <remarks>
/// A heads-up that is snoozed or skipped leaves nothing on screen to end, so <c>hideHeadsUp</c> is
/// all the coordinator used to see — and that same effect is sent by sleep, idle and a pause. The
/// outcome has to be named, or the day's snoozes and skips are the overlay's only.
/// </remarks>
public enum HeadsUpOutcome
{
    [RawValue("snoozed")] Snoozed,
    [RawValue("skipped")] Skipped,
}

/// <summary>Everything the scheduler asks the world to do. The scheduler itself touches nothing.</summary>
public abstract record SchedulerEffect
{
    private SchedulerEffect()
    {
    }

    public sealed record ShowHeadsUp(HeadsUpInfo Info) : SchedulerEffect;

    public sealed record HideHeadsUp : SchedulerEffect;

    public sealed record RecordHeadsUpOutcome(HeadsUpOutcome Outcome) : SchedulerEffect;

    public sealed record StartFullBreak(BreakPlan Plan) : SchedulerEffect;

    public sealed record EndFullBreak(BreakOutcome Outcome) : SchedulerEffect;

    public sealed record ShowMicroCountIn(MicroInfo Info) : SchedulerEffect;

    public sealed record ShowMicroRunning : SchedulerEffect;

    /// <summary>The micro-break ran long enough to count, and its movements belong in history.</summary>
    public sealed record RecordMicroDone(int Seconds) : SchedulerEffect;

    /// <summary>An absence reset or paused the countdowns. Logged, but not a break: it counts for nothing.</summary>
    public sealed record RecordAbsence(AbsenceRecord Record) : SchedulerEffect;

    public sealed record HideMicro : SchedulerEffect;

    /// <remarks>The parameter is spelled out in full because the nested record hides the enum's name.</remarks>
    public sealed record Chime(global::Movez.Core.Scheduler.Chime Sound) : SchedulerEffect;

    public sealed record ShowToast(ToastInfo Info) : SchedulerEffect;

    public sealed record HideToast : SchedulerEffect;

    public sealed record Persist : SchedulerEffect;

    public sealed record PollingChanged(bool Enabled) : SchedulerEffect;

    public sealed record MenuRefresh : SchedulerEffect;

    /// <summary>A short, stable label for logs, tests and the debug inspector.</summary>
    /// <remarks>Swift's spelling, <c>pollingChanged(true)</c> included, so logs from the two apps compare.</remarks>
    public string Name => this switch
    {
        ShowHeadsUp => "showHeadsUp",
        HideHeadsUp => "hideHeadsUp",
        RecordHeadsUpOutcome outcome => $"recordHeadsUpOutcome({RawValues.Of(outcome.Outcome)})",
        StartFullBreak => "startFullBreak",
        EndFullBreak => "endFullBreak",
        ShowMicroCountIn => "showMicroCountIn",
        ShowMicroRunning => "showMicroRunning",
        RecordMicroDone done => string.Create(CultureInfo.InvariantCulture, $"recordMicroDone({done.Seconds})"),
        RecordAbsence absence => $"recordAbsence({RawValues.Of(absence.Record.Behaviour)})",
        HideMicro => "hideMicro",
        Chime chime => $"chime({RawValues.Of(chime.Sound)})",
        ShowToast => "showToast",
        HideToast => "hideToast",
        Persist => "persist",
        PollingChanged polling => polling.Enabled ? "pollingChanged(true)" : "pollingChanged(false)",
        MenuRefresh => "menuRefresh",
        _ => throw new InvalidOperationException("an unknown scheduler effect"),
    };
}
