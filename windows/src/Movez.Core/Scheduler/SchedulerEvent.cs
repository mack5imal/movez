using Movez.Core.Library;

namespace Movez.Core.Scheduler;

/// <summary>
/// Everything that can move the scheduler. The coordinator drives ticks and input; the monitors
/// drive signals; the UI drives the user actions.
/// </summary>
public abstract record SchedulerEvent
{
    private SchedulerEvent()
    {
    }

    public sealed record Tick : SchedulerEvent;

    public sealed record Input(int LastEventAgeSeconds) : SchedulerEvent;

    // User actions — menu bar

    public sealed record UserTakeBreakNow : SchedulerEvent;

    public sealed record UserMakeDueIn(int Seconds) : SchedulerEvent;

    public sealed record UserPause(int? Seconds) : SchedulerEvent;

    public sealed record UserResume : SchedulerEvent;

    public sealed record UserExtendPause(int Seconds) : SchedulerEvent;

    public sealed record UserStartSession : SchedulerEvent;

    public sealed record UserEndSession : SchedulerEvent;

    // User actions — heads-up and overlay

    public sealed record UserStartNow : SchedulerEvent;

    public sealed record UserSnooze : SchedulerEvent;

    public sealed record UserSkip : SchedulerEvent;

    /// <summary>
    /// The break left the overlay: its last block ran out, or Done was pressed. The overlay offers
    /// Done only once the break counts, so the scheduler judges every end the same way.
    /// </summary>
    public sealed record BreakEnded(int CompletedBlocks, int TotalBlocks, int Elapsed) : SchedulerEvent;

    /// <summary>The overlay was left paused for its limit. A snooze, even with none left.</summary>
    public sealed record OverlayPauseExpired : SchedulerEvent;

    // User actions — micro

    public sealed record UserMicroStartNow : SchedulerEvent;

    public sealed record UserMicroSnooze : SchedulerEvent;

    public sealed record UserMicroSkip : SchedulerEvent;

    public sealed record MicroEnded : SchedulerEvent;

    // System signals

    public sealed record Idle(int Seconds) : SchedulerEvent;

    public sealed record Sleep : SchedulerEvent;

    public sealed record Wake(int GapSeconds) : SchedulerEvent;

    public sealed record Lock : SchedulerEvent;

    public sealed record Unlock(int GapSeconds) : SchedulerEvent;

    public sealed record GapDetected(int Seconds) : SchedulerEvent;

    public sealed record Signals(SignalSnapshot Snapshot) : SchedulerEvent;

    public sealed record FocusFilter(bool Paused) : SchedulerEvent;

    // Settings and toasts

    public sealed record SettingsChanged(SchedulerConfig Config) : SchedulerEvent;

    /// <summary>
    /// How long the next full break is planned to run, which the coordinator knows and the
    /// scheduler does not: it never looks inside a break, and the breaks of different modes run for
    /// different lengths. Sets <see cref="SchedulerConfig.BreakSeconds"/> and nothing else.
    /// </summary>
    public sealed record BreakLength(int Seconds) : SchedulerEvent;

    public sealed record ToastReverse(ToastReversal Reversal) : SchedulerEvent;
}

/// <summary>What the away toast can undo.</summary>
public enum ToastReversal
{
    /// <summary>
    /// "I was sitting": the time away was sitting after all, so the countdowns go back to running
    /// through it as if the user never left.
    /// </summary>
    [RawValue("wasSitting")] WasSitting,
}
