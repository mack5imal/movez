using System.ComponentModel;
using System.Globalization;
using Movez.Core.App;
using Movez.Core.Audio;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.Core.UI.Panels;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// What the floating panels can ask the app to do. Defaults do nothing, which is what the snapshots
/// and the string tests want.
/// </summary>
public sealed class PanelActions
{
    public Action StartNow { get; set; } = () => { };

    public Action Snooze { get; set; } = () => { };

    public Action Skip { get; set; } = () => { };

    public Action MicroStartNow { get; set; } = () => { };

    public Action MicroSnooze { get; set; } = () => { };

    public Action MicroSkip { get; set; } = () => { };

    public Action MicroEnded { get; set; } = () => { };

    public Action ReverseToast { get; set; } = () => { };

    /// <summary>Take this panel off screen. The controller sets it; nothing else needs to.</summary>
    public Action Dismiss { get; set; } = () => { };
}

/// <summary>Which panel is on screen. Swift's <c>PanelViewModel.Phase</c>.</summary>
public enum PanelPhase
{
    [Library.RawValue("headsUp")] HeadsUp,
    [Library.RawValue("microCountIn")] MicroCountIn,
    [Library.RawValue("microRunning")] MicroRunning,
    [Library.RawValue("toast")] Toast,
}

/// <summary>Drives the three small panels: the heads-up minute, the micro-break, and the away toast.</summary>
/// <remarks>
/// One view model rather than three because they are the same object at different moments: a
/// countdown, a title, a body and at most three actions. The phase decides which words go in.
///
/// Its stored members are declared in Swift's order, because the reference dump of a panel surface
/// (<c>screen-states.json</c>) writes them in that order.
/// </remarks>
public sealed class PanelViewModel : INotifyPropertyChanged
{
    private PanelPhase phase;

    /// <summary>Republished on every tick; every string and ring below is a function of it.</summary>
    private DateTimeOffset now;

    public PanelViewModel(PanelPhase phase, IClock clock, DateTimeOffset startedAt, int totalSeconds)
    {
        this.phase = phase;
        Clock = clock;
        StartedAt = startedAt;
        TotalSeconds = totalSeconds;
        now = clock.Now;
    }

    public PanelPhase Phase
    {
        get => phase;
        private set
        {
            phase = value;
            Changed(nameof(Phase));
        }
    }

    public DateTimeOffset Now
    {
        get => now;
        private set
        {
            now = value;
            Changed(nameof(Now));
        }
    }

    public IClock Clock { get; }

    public DateTimeOffset StartedAt { get; private set; }

    public int TotalSeconds { get; private set; }

    // What the words are made of.
    public int BlockCount { get; set; }

    public int BreakMinutes { get; set; } = 5;

    public int SnoozesLeft { get; set; } = 2;

    public int SkipsToday { get; set; }

    public DeferredInfo? Deferred { get; set; }

    /// <summary>
    /// The mode whose badge heads the panel. It is the mode the break or micro-break was built in,
    /// so a mode switch while a panel is up does not relabel it.
    /// </summary>
    public ModeDefinition ModeDefinition { get; set; } = ModeDefinition.Movement;

    /// <summary>The kind of full break the heads-up announces, which decides its title and body.</summary>
    public HeadsUpAnnouncement Announced { get; set; } = HeadsUpAnnouncement.Movement;

    public MicroPanelBreak? Micro { get; set; }

    /// <summary>
    /// The longest a micro-break runs, from the scheduler. The panel runs the micro-break's own
    /// length, which is shorter when it is a single movement.
    /// </summary>
    public int MicroSeconds { get; set; } = 70;

    /// <summary>The micro-break's one snooze. A second request is a skip.</summary>
    public bool MicroSnoozeUsed { get; set; }

    public ToastInfo? Toast { get; set; }

    /// <summary>
    /// How long Skip stays inert, so no panel is dismissed by reflex. The sink sets it from the
    /// scheduler's config, which refuses a heads-up skip for the same time.
    /// </summary>
    public double SkipDelaySeconds { get; set; } = new SchedulerConfig().SkipDelaySeconds;

    public PanelActions Actions { get; set; } = new();

    /// <summary>
    /// Inside a micro-break the panel chimes its own transitions, as the overlay does in a full
    /// break: the scheduler never knows how a micro-break is made up.
    /// </summary>
    public IChimes? Chimes { get; set; }

    private bool microEndSent;
    private readonly HashSet<int> chimedAppearances = [];
    private readonly HashSet<int> chimedHalfways = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // Time

    public double Elapsed => Math.Max(0, Now.Since(StartedAt));

    public double RemainingExact => Math.Max(0, TotalSeconds - Elapsed);

    /// <summary>Whole seconds left, rounded up, so a countdown shows "1:00" for its whole first second.</summary>
    public int Remaining => (int)Math.Ceiling(RemainingExact);

    /// <summary>1 when the panel appears, 0 when its time is up.</summary>
    public double Progress => TotalSeconds > 0 ? RemainingExact / TotalSeconds : 0;

    /// <summary>One tick of whichever panel is on screen.</summary>
    public void Tick()
    {
        Now = Clock.Now;
        if (Phase == PanelPhase.MicroRunning)
        {
            ChimeMicroTransitions();
        }
        if (RemainingExact > 0)
        {
            return;
        }
        switch (Phase)
        {
            case PanelPhase.MicroCountIn:
                BeginMicroRunning(Now);
                break;
            case PanelPhase.MicroRunning:
                if (microEndSent)
                {
                    return;
                }
                microEndSent = true;
                Actions.MicroEnded();
                break;
            case PanelPhase.Toast:
                Actions.Dismiss();
                break;
            case PanelPhase.HeadsUp:
                // The scheduler starts the break; the panel just runs out.
                break;
        }
    }

    /// <summary>
    /// The count-in is over and the movement starts. Driven by the tick, and by the scheduler's
    /// <c>ShowMicroRunning</c> when the user pressed Start now.
    /// </summary>
    public void BeginMicroRunning(DateTimeOffset date)
    {
        if (Phase != PanelPhase.MicroCountIn)
        {
            return;
        }
        Phase = PanelPhase.MicroRunning;
        StartedAt = date;
        TotalSeconds = Micro?.TotalSeconds ?? MicroSeconds;
        Now = Clock.Now;
    }

    // The running micro-break

    /// <summary>
    /// The move on screen: the count-in shows the first, and each later one takes over as it
    /// appears, at the start of its lead-in.
    /// </summary>
    public int MicroBlockIndex
    {
        get
        {
            if (Phase != PanelPhase.MicroRunning || Micro is not { } micro)
            {
                return 0;
            }
            for (var index = micro.Moves.Count - 1; index >= 0; index--)
            {
                if (micro.AppearsAt(index) <= Elapsed)
                {
                    return index;
                }
            }
            return 0;
        }
    }

    public MicroPanelMove? MicroBlock
    {
        get
        {
            if (Micro is not { } micro)
            {
                return null;
            }
            var index = MicroBlockIndex;
            return index >= 0 && index < micro.Moves.Count ? micro.Moves[index] : null;
        }
    }

    /// <summary>Seconds into the running micro-break at which the move on screen starts moving.</summary>
    private double MicroBlockStart => Micro?.StartsAt(MicroBlockIndex) ?? 0;

    /// <summary>The five seconds before each movement starts, the first included.</summary>
    public bool IsMicroLeadIn => Phase == PanelPhase.MicroRunning && Elapsed < MicroBlockStart;

    /// <summary>Which side a per-side movement is on.</summary>
    public BreakSide MicroSide
    {
        get
        {
            if (MicroBlock is not { PerSide: true } block)
            {
                return BreakSide.None;
            }
            return Elapsed - MicroBlockStart >= block.SecondsPerSide ? BreakSide.Right : BreakSide.Left;
        }
    }

    private double MicroBlockRemainingExact
    {
        get
        {
            if (MicroBlock is not { } block)
            {
                return 0;
            }
            if (IsMicroLeadIn)
            {
                return MicroBlockStart - Elapsed;
            }
            return Math.Max(0, MicroBlockStart + block.Seconds - Elapsed);
        }
    }

    /// <summary>
    /// The transition chime as each movement appears and at a per-side movement's halfway point, as
    /// in a full break. The first one sounds as the count-in hands over to its lead-in.
    /// </summary>
    private void ChimeMicroTransitions()
    {
        var index = MicroBlockIndex;
        if (chimedAppearances.Add(index))
        {
            Chimes?.Play(Chime.Transition);
        }
        if (MicroSide == BreakSide.Right && chimedHalfways.Add(index))
        {
            Chimes?.Play(Chime.Transition);
        }
    }

    // Words

    /// <summary>
    /// What the mode badge says: "{MODE} BREAK" on the heads-up and "{MODE} MICRO-BREAK" on every
    /// micro-break state. The micro panel no longer names a body area or side there; the move's name
    /// and instruction already say both.
    /// </summary>
    public ModeBadge.Label? EyebrowLabel => Phase switch
    {
        PanelPhase.HeadsUp => ModeBadge.Label.BreakEyebrow,
        PanelPhase.MicroCountIn or PanelPhase.MicroRunning => ModeBadge.Label.MicroBreakEyebrow,
        _ => null,
    };

    public string Eyebrow => EyebrowLabel is { } label ? ModeBadge.TextFor(ModeDefinition, label) : "";

    public string Title => Phase switch
    {
        PanelPhase.HeadsUp => Announced.Title,
        PanelPhase.MicroCountIn => $"{MovementName} in a moment",
        PanelPhase.MicroRunning => MovementName,
        _ => ToastTitle,
    };

    public string Body
    {
        get
        {
            switch (Phase)
            {
                case PanelPhase.HeadsUp:
                    return Announced.FixedBody ?? HeadsUpBody(BreakMinutes, BlockCount);
                case PanelPhase.MicroCountIn:
                    return MicroCountInBody;
                case PanelPhase.MicroRunning:
                    if (Micro is not { } micro || MicroBlock is not { } move)
                    {
                        return "";
                    }
                    return micro.Instructions(move);
                default:
                    return ToastSubtitle;
            }
        }
    }

    /// <summary>The move on screen.</summary>
    public string MovementName => MicroBlock?.Name ?? "";

    /// <summary>
    /// The dose under the move's name, written by the design's dose rule. Only a running strength
    /// micro-break has one: the count-in's title already names the move, and Movement moves carry no
    /// dose.
    /// </summary>
    public DoseText? MicroDose => Phase == PanelPhase.MicroRunning ? MicroBlock?.Dose : null;

    /// <summary>"Five minutes, four movements." Counts this small are spelled out.</summary>
    public static string HeadsUpBody(int minutes, int movements)
    {
        var minuteWord = minutes == 1 ? "minute" : "minutes";
        var movementWord = movements == 1 ? "movement" : "movements";
        var count = OverlayState.NumberWord(movements).ToLowerInvariant();
        return $"{OverlayState.NumberWord(minutes)} {minuteWord}, {count} {movementWord}.";
    }

    /// <summary>"One minute, standing. Starts in 21 seconds." The seconds count down live.</summary>
    public string MicroCountInBody
    {
        get
        {
            var minutes = Math.Max(1, (Micro?.TotalSeconds ?? MicroSeconds) / 60);
            var minuteWord = minutes == 1 ? "minute" : "minutes";
            var remaining = Remaining;
            var secondWord = remaining == 1 ? "second" : "seconds";
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{OverlayState.NumberWord(minutes)} {minuteWord}, {Posture}. Starts in {remaining} {secondWord}.");
        }
    }

    /// <summary>How the micro-break is done, worded by the library that built it.</summary>
    public string Posture => Micro?.Posture ?? "standing";

    /// <summary>The countdown on the disc.</summary>
    /// <remarks>
    /// A count-in runs towards a break rather than through one, so it wears a minus: the heads-up
    /// minute and the micro-break's thirty seconds both count down to zero, and without it nothing
    /// tells them apart from the break time they are about to hand over to.
    /// </remarks>
    public string DiscNumerals
    {
        get
        {
            switch (Phase)
            {
                case PanelPhase.MicroRunning:
                    var seconds = (int)Math.Ceiling(MicroBlockRemainingExact);
                    return IsMicroLeadIn ? OverlayState.UntilStart(seconds) : OverlayState.Clock(seconds);
                case PanelPhase.HeadsUp:
                case PanelPhase.MicroCountIn:
                    return OverlayState.UntilStart(Remaining);
                default:
                    return "";
            }
        }
    }

    /// <summary>
    /// The disc's ring, which runs the way the full break's does: a movement fills it as it goes,
    /// per side for a per-side one, and a lead-in or count-in drains it towards the start.
    /// </summary>
    public double DiscProgress
    {
        get
        {
            if (Phase != PanelPhase.MicroRunning || MicroBlock is not { } block)
            {
                return Progress;
            }
            if (IsMicroLeadIn)
            {
                return MicroBlockRemainingExact / (Micro?.LeadInSeconds ?? Routine.LeadInSeconds);
            }
            if (!block.PerSide)
            {
                return Math.Max(0, Math.Min(1, 1 - MicroBlockRemainingExact / Math.Max(1, block.Seconds)));
            }
            var half = (double)Math.Max(1, block.SecondsPerSide);
            var sideRemaining = MicroSide == BreakSide.Left ? MicroBlockRemainingExact - half : MicroBlockRemainingExact;
            return Math.Max(0, Math.Min(1, 1 - sideRemaining / half));
        }
    }

    public TimerDiscMode DiscMode
    {
        get
        {
            if (Phase != PanelPhase.MicroRunning)
            {
                return new TimerDiscMode.Full();
            }
            if (IsMicroLeadIn)
            {
                return new TimerDiscMode.LeadIn();
            }
            return MicroBlock?.PerSide == true ? new TimerDiscMode.HalfShare(MicroSide.Index()) : new TimerDiscMode.Full();
        }
    }

    /// <summary>"Sitting for 1 h 35 m · break waited for your call"</summary>
    public string? DeferredBadge
    {
        get
        {
            if (Deferred is not { } deferred)
            {
                return null;
            }
            var sitting = AppCoordinator.Duration((int)deferred.SittingFor);
            return $"Sitting for {sitting} · break waited for {deferred.Reason.Phrase()}";
        }
    }

    public string SkipLabel => Phase == PanelPhase.HeadsUp
        ? string.Create(CultureInfo.InvariantCulture, $"Skip · {SkipsToday} today")
        : "Skip";

    /// <summary>
    /// Once the snoozes are gone the button is omitted rather than disabled: a dead button is worse
    /// than no button.
    /// </summary>
    public bool ShowSnooze => Phase switch
    {
        PanelPhase.HeadsUp => SnoozesLeft > 0,
        PanelPhase.MicroCountIn or PanelPhase.MicroRunning => true,
        _ => false,
    };

    public bool SkipEnabled => Elapsed >= SkipDelaySeconds;

    /// <summary>The deferred variant widens to fit its badge.</summary>
    public double PanelWidth => Deferred is null ? Tokens.Metric.PanelWidth : Tokens.Metric.PanelWidthDeferred;

    // Toast words

    public string ToastTitle
    {
        get
        {
            if (Toast is not { } toast)
            {
                return "";
            }
            var what = toast.Behaviour == AwayBehaviour.Reset ? "break timer reset" : "break timer paused";
            return string.Create(CultureInfo.InvariantCulture, $"Away {toast.AwaySeconds / 60} min · {what}");
        }
    }

    public string ToastSubtitle => Toast?.NextBreakAt is { } next ? $"Next break at {MovezClock.Label(next)}" : "";

    // Actions

    public void StartNow()
    {
        switch (Phase)
        {
            case PanelPhase.HeadsUp:
                Actions.StartNow();
                break;
            case PanelPhase.MicroCountIn:
                Actions.MicroStartNow();
                break;
            default:
                break;
        }
    }

    public void Snooze()
    {
        switch (Phase)
        {
            case PanelPhase.HeadsUp:
                if (SnoozesLeft <= 0)
                {
                    return;
                }
                SnoozesLeft -= 1;
                Actions.Snooze();
                break;
            case PanelPhase.MicroCountIn:
            case PanelPhase.MicroRunning:
                // One snooze puts the micro-break back in five minutes; asking twice is a skip.
                if (MicroSnoozeUsed)
                {
                    Actions.MicroSkip();
                }
                else
                {
                    MicroSnoozeUsed = true;
                    Actions.MicroSnooze();
                }
                break;
            default:
                break;
        }
    }

    public void Skip()
    {
        if (!SkipEnabled)
        {
            return;
        }
        switch (Phase)
        {
            case PanelPhase.HeadsUp:
                Actions.Skip();
                break;
            case PanelPhase.MicroCountIn:
            case PanelPhase.MicroRunning:
                Actions.MicroSkip();
                break;
            default:
                break;
        }
    }

    /// <summary>"I was sitting": undo what the absence did and take the toast away.</summary>
    public void Reverse()
    {
        if (Phase != PanelPhase.Toast)
        {
            return;
        }
        Actions.ReverseToast();
        Actions.Dismiss();
    }

    /// <summary>
    /// "Dismiss": take the toast away and let the reset or pause stand, exactly as running out of
    /// time does.
    /// </summary>
    public void DismissToast()
    {
        if (Phase != PanelPhase.Toast)
        {
            return;
        }
        Actions.Dismiss();
    }

    /// <summary>A break that has been waiting for a call to finish, and how long the user has been sitting.</summary>
    public sealed record DeferredInfo(double SittingFor, SuppressionReason Reason = SuppressionReason.Microphone);
}
