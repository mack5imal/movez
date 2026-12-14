using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;

namespace Movez.Core.App;

/// <summary>
/// Everything the UI can ask for. Each intent is a thin wrapper around a scheduler event plus
/// whatever block bookkeeping the scheduler cannot do itself. The port of
/// <c>AppCoordinator+Intents.swift</c>, less the Focus filter's, which Windows has no Focus filter
/// to send.
/// </summary>
public sealed partial class AppCoordinator
{
    // Menu bar

    public void TakeBreakNow() => Inject(new SchedulerEvent.UserTakeBreakNow());

    public void MakeDue(int inSeconds) => Inject(new SchedulerEvent.UserMakeDueIn(inSeconds));

    public void Pause(int? forSeconds) => Inject(new SchedulerEvent.UserPause(forSeconds));

    public void Resume() => Inject(new SchedulerEvent.UserResume());

    public void ExtendPause(int bySeconds) => Inject(new SchedulerEvent.UserExtendPause(bySeconds));

    public void StartSession() => Inject(new SchedulerEvent.UserStartSession());

    public void EndSession() => Inject(new SchedulerEvent.UserEndSession());

    // Heads-up and overlay

    public void StartNow() => Inject(new SchedulerEvent.UserStartNow());

    public void Snooze() => Inject(new SchedulerEvent.UserSnooze());

    public void Skip() => Inject(new SchedulerEvent.UserSkip());

    /// <summary>The overlay sat paused for five minutes without the break counting: it ends as snoozed.</summary>
    public void PauseExpired() => Inject(new SchedulerEvent.OverlayPauseExpired());

    /// <summary>
    /// The overlay owns block progression while a break is on screen (it is the only thing that
    /// knows about blocks), so this records what it did without driving the scheduler.
    /// </summary>
    /// <remarks>
    /// The block is the one the overlay names by <paramref name="index"/>, as with
    /// <see cref="RecordOverlayPart"/>. A block already recorded is ignored: written twice, it
    /// counted twice in recency and toward the difficulty-3 unlock.
    /// </remarks>
    public void RecordOverlayBlock(RoutineBlock block, int index)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (CurrentBreak is not { } current || index < current.CompletedBlocks || index >= current.TotalBlocks)
        {
            return;
        }
        RecordPartCompletion(new BreakPart(block.Movement.Id, block.Seconds), current.Planned.Id);
        CurrentBreak = current with
        {
            CompletedBlocks = index + 1,
            BlockIndex = Math.Min(index + 1, Math.Max(0, current.TotalBlocks - 1)),
        };
    }

    /// <summary>
    /// Records the part of a strength or end-range break the overlay just finished: its warm-up, a
    /// set, its cool-down or an end-range block. As with <see cref="RecordOverlayBlock"/>, the
    /// overlay owns the progression and this only writes it down.
    /// </summary>
    /// <remarks>
    /// The part is the one the overlay names by <paramref name="index"/>, not the session's own
    /// position: after a wake the overlay is rebuilt and replays the parts already done from the
    /// backdated start, so a part already recorded, or an index past the last part, is ignored
    /// rather than written again.
    /// </remarks>
    public void RecordOverlayPart(int index)
    {
        if (CurrentBreak is not { } current)
        {
            return;
        }
        var parts = current.Planned.Parts;
        if (index < 0 || index >= parts.Count || index < current.CompletedBlocks)
        {
            return;
        }
        RecordPartCompletion(parts[index], current.Planned.Id);
        CurrentBreak = current with
        {
            CompletedBlocks = index + 1,
            BlockIndex = Math.Min(index + 1, Math.Max(0, current.TotalBlocks - 1)),
        };
    }

    /// <summary>
    /// Ends a break the overlay finished. The scheduler decides whether that counts, from the time
    /// the overlay says the break ran: it knows about time spent paused, and the wall clock doesn't.
    /// </summary>
    public void FinishOverlayBreak(int completed, int total, int elapsed) =>
        Inject(new SchedulerEvent.BreakEnded(completed, total, elapsed));

    // Micro-break

    public void MicroStartNow() => Inject(new SchedulerEvent.UserMicroStartNow());

    public void MicroSnooze() => Inject(new SchedulerEvent.UserMicroSnooze());

    public void MicroSkip() => Inject(new SchedulerEvent.UserMicroSkip());

    /// <summary>
    /// The micro-break's minute ran out. The panel owns its own countdown, the way the overlay owns
    /// the break's, so it is the panel that says when the minute is done.
    /// </summary>
    public void MicroEnded() => Inject(new SchedulerEvent.MicroEnded());

    // Toast

    public void ReverseToast()
    {
        if (ToastInfo is not { } toast)
        {
            return;
        }
        Inject(new SchedulerEvent.ToastReverse(toast.Reversal));
    }
}
