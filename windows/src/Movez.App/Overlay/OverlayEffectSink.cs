using System.Windows;
using Movez.Core.App;
using Movez.Core.Audio;
using Movez.Core.Scheduler;
using Movez.Core.UI.Overlay;

namespace Movez.App.Overlay;

/// <summary>
/// Turns scheduler effects into the overlay appearing, advancing and going away, and into sound.
/// The port of Swift's <c>OverlayEffectSink</c>.
/// </summary>
public sealed class OverlayEffectSink : IEffectSink
{
    public OverlayEffectSink(OverlayWindowController controller, IChimes chimes)
    {
        Controller = controller;
        Chimes = chimes;
    }

    public OverlayWindowController Controller { get; }

    public IChimes Chimes { get; }

    /// <summary>
    /// Whether the user asked Windows for fewer animations ("Animation effects" off), Windows'
    /// counterpart of the Mac's Reduce Motion.
    /// </summary>
    private static bool ReduceMotion => !SystemParameters.ClientAreaAnimation;

    public void Apply(SchedulerEffect effect, AppCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        switch (effect)
        {
            case SchedulerEffect.StartFullBreak:
                Present(coordinator);
                break;
            case SchedulerEffect.EndFullBreak end:
                // A break the user finished fades out; one cut short by sleep or a lock goes at once.
                Controller.Dismiss(animated: IsGraceful(end.Outcome));
                break;
            case SchedulerEffect.Chime chime:
                // Sound inside a break belongs to the overlay, which is the only thing that knows
                // about blocks; by the time the scheduler reports the break ended, the completion
                // chime has already played. Playing its copy too would double it.
                if (chime.Sound == Chime.Completion && Controller.IsPresenting)
                {
                    break;
                }
                Chimes.Play(chime.Sound);
                break;
            default:
                break;
        }
    }

    private static bool IsGraceful(BreakOutcome outcome) => outcome is not BreakOutcome.Interrupted;

    private void Present(AppCoordinator coordinator)
    {
        if (coordinator.CurrentBreak is not { } session)
        {
            return;
        }
        if (session.Routine is { } routine)
        {
            PresentRoutine(routine, session, coordinator);
            return;
        }
        var scheduler = coordinator.Scheduler;
        StrengthOverlayViewModel viewModel;
        if (session.Planned.StrengthBreak is { } strengthBreak)
        {
            viewModel = new StrengthOverlayViewModel(
                strengthBreak, session.StartedAt, coordinator.Clock, scheduler.Config, Chimes, scheduler.SnoozesLeft,
                scheduler.Snapshot.SkipsToday, ReduceMotion, session.Mode);
        }
        else if (session.Planned.EndRangeBreak is { } endRangeBreak)
        {
            viewModel = new StrengthOverlayViewModel(
                endRangeBreak, session.StartedAt, coordinator.Clock, scheduler.Config, Chimes, scheduler.SnoozesLeft,
                scheduler.Snapshot.SkipsToday, ReduceMotion, session.Mode);
        }
        else
        {
            return;
        }
        viewModel.OnWorkCompleted = coordinator.RecordOverlayPart;
        viewModel.OnSnooze = coordinator.Snooze;
        viewModel.OnSkip = coordinator.Skip;
        viewModel.OnPauseExpired = coordinator.PauseExpired;
        viewModel.OnFinished = coordinator.FinishOverlayBreak;
        Controller.Present(viewModel);
    }

    private void PresentRoutine(Core.Routine.Routine routine, BreakSession session, AppCoordinator coordinator)
    {
        var scheduler = coordinator.Scheduler;
        var viewModel = new OverlayViewModel(
            routine,
            session.StartedAt,
            coordinator.Clock,
            // The scheduler's config, not the settings': it carries the length of the break on
            // screen, which is what "half the time" is measured against.
            scheduler.Config,
            Chimes,
            scheduler.SnoozesLeft,
            scheduler.Snapshot.SkipsToday,
            ReduceMotion,
            session.Mode,
            session.BlockIndex,
            session.CompletedBlocks)
        {
            OnBlockCompleted = coordinator.RecordOverlayBlock,
            OnSnooze = coordinator.Snooze,
            OnSkip = coordinator.Skip,
            OnPauseExpired = coordinator.PauseExpired,
            OnFinished = coordinator.FinishOverlayBreak,
        };
        Controller.Present(viewModel);
    }
}
