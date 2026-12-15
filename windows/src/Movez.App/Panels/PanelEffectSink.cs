using Movez.Core.App;
using Movez.Core.Audio;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.UI.Panels;

namespace Movez.App.Panels;

/// <summary>
/// Turns the scheduler's panel effects into windows, and the panels' buttons back into intents.
/// The port of Swift's <c>PanelEffectSink</c>.
/// </summary>
/// <remarks>
/// The coordinator has already applied the effect to its own state by the time this runs, which
/// is why the micro-break and the toast can be read straight off it.
/// </remarks>
public sealed class PanelEffectSink : IEffectSink
{
    private readonly IChimes? chimes;

    public PanelEffectSink(PanelWindowController controller, IChimes? chimes = null)
    {
        Controller = controller;
        this.chimes = chimes;
    }

    public PanelWindowController Controller { get; }

    public void Apply(SchedulerEffect effect, AppCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        switch (effect)
        {
            case SchedulerEffect.ShowHeadsUp show:
                PresentHeadsUp(show.Info, coordinator);
                break;
            case SchedulerEffect.HideHeadsUp or SchedulerEffect.HideMicro:
                Controller.HidePanel();
                break;
            case SchedulerEffect.ShowMicroCountIn show:
                PresentMicro(show.Info, coordinator);
                break;
            case SchedulerEffect.ShowMicroRunning:
                // The count-in panel stays put; only its contents change.
                Controller.PanelModel?.BeginMicroRunning(coordinator.Clock.Now);
                break;
            case SchedulerEffect.ShowToast:
                PresentToast(coordinator);
                break;
            case SchedulerEffect.HideToast:
                Controller.HideToast();
                break;
            default:
                break;
        }
    }

    private void PresentHeadsUp(HeadsUpInfo info, AppCoordinator coordinator)
    {
        var now = coordinator.Clock.Now;
        var config = coordinator.Settings.SchedulerConfig;
        // The break this heads-up announced, which the coordinator fixed as the effect arrived.
        var planned = coordinator.HeadsUpBreak?.Planned ?? coordinator.NextBreak(now);
        var mode = coordinator.HeadsUpBreak?.Mode ?? coordinator.Settings.Mode;
        var model = new PanelViewModel(PanelPhase.HeadsUp, coordinator.Clock, now, config.HeadsUpSeconds)
        {
            ModeDefinition = mode.Definition(),
            Announced = HeadsUpAnnouncement.From(planned),
            BlockCount = planned.Parts.Count,
            BreakMinutes = info.BreakMinutes ?? Math.Max(1, config.BreakSeconds / 60),
            SnoozesLeft = info.SnoozesLeft,
            SkipsToday = info.SkipsToday,
            SkipDelaySeconds = coordinator.Scheduler.Config.SkipDelaySeconds,
        };
        if (info.ShowDeferredBadge)
        {
            model.Deferred = new PanelViewModel.DeferredInfo(info.SittingSeconds, info.DeferredReason ?? SuppressionReason.Microphone);
        }
        model.Actions.StartNow = coordinator.StartNow;
        model.Actions.Snooze = coordinator.Snooze;
        model.Actions.Skip = coordinator.Skip;
        Controller.PresentPanel(model);
    }

    private void PresentMicro(MicroInfo info, AppCoordinator coordinator)
    {
        if (coordinator.CurrentMicro is not { } micro)
        {
            return;
        }
        var model = new PanelViewModel(PanelPhase.MicroCountIn, coordinator.Clock, coordinator.Clock.Now, info.CountInSeconds)
        {
            Micro = MicroPanelBreakModes.From(micro),
            ModeDefinition = (coordinator.CurrentMicroMode ?? coordinator.Settings.Mode).Definition(),
            MicroSeconds = info.Seconds,
            SkipDelaySeconds = coordinator.Scheduler.Config.SkipDelaySeconds,
            Chimes = chimes,
            MicroSnoozeUsed = coordinator.Scheduler.Snapshot.MicroSnoozeUsed,
        };
        model.Actions.MicroStartNow = coordinator.MicroStartNow;
        model.Actions.MicroSnooze = coordinator.MicroSnooze;
        model.Actions.MicroSkip = coordinator.MicroSkip;
        model.Actions.MicroEnded = coordinator.MicroEnded;
        Controller.PresentPanel(model);
    }

    private void PresentToast(AppCoordinator coordinator)
    {
        if (coordinator.ToastInfo is not { } info)
        {
            return;
        }
        var model = new PanelViewModel(PanelPhase.Toast, coordinator.Clock, coordinator.Clock.Now, info.SecondsOnScreen)
        {
            Toast = info,
        };
        model.Actions.ReverseToast = coordinator.ReverseToast;
        Controller.PresentToast(model);
    }
}
