using Movez.Core.Scheduler;

namespace Movez.Core.Signals;

/// <summary>What Windows told the app about power and the session, before it becomes a scheduler event.</summary>
public enum PowerSignal
{
    /// <summary><c>PBT_APMSUSPEND</c>: the PC is going to sleep.</summary>
    Suspend,

    /// <summary><c>PBT_APMRESUMEAUTOMATIC</c>: the PC woke, with or without the user.</summary>
    Resume,

    /// <summary><c>GUID_CONSOLE_DISPLAY_STATE</c> = 0: the display turned off, which is how Modern Standby begins.</summary>
    DisplayOff,

    /// <summary><c>GUID_CONSOLE_DISPLAY_STATE</c> = 1.</summary>
    DisplayOn,

    /// <summary><c>GUID_CONSOLE_DISPLAY_STATE</c> = 2: dimmed, not off.</summary>
    DisplayDimmed,

    /// <summary><c>WTS_SESSION_LOCK</c>.</summary>
    Lock,

    /// <summary><c>WTS_SESSION_UNLOCK</c>.</summary>
    Unlock,
}

/// <summary>
/// Sleep, wake, lock and unlock, delivered as scheduler events. The port of
/// <c>Sources/movez/Signals/PowerMonitor.swift</c>.
/// </summary>
/// <remarks>
/// The Mac observes workspace notifications; Windows sends window messages, which the app's
/// message-only window receives and hands to <see cref="Translate"/> (DECISIONS 109). The mapping
/// follows the Mac's: going to sleep and the screens sleeping are both <c>.sleep</c>, a session
/// resigning is <c>.lock</c>, a wake or the screens waking is <c>.wake</c>, and the session coming
/// back is <c>.unlock</c>. The gap each wake reports is measured from the last time anything
/// ticked, because the message itself carries no duration and the whole idle table hangs off how
/// long the machine was actually gone.
/// </remarks>
public sealed class PowerMonitor
{
    public const int WmPowerBroadcast = 0x0218;
    public const int WmWtsSessionChange = 0x02B1;
    public const int PbtApmSuspend = 0x0004;
    public const int PbtApmResumeAutomatic = 0x0012;
    public const int PbtPowerSettingChange = 0x8013;
    public const int WtsSessionLock = 0x7;
    public const int WtsSessionUnlock = 0x8;

    /// <summary><c>GUID_CONSOLE_DISPLAY_STATE</c>.</summary>
    public static readonly Guid ConsoleDisplayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");

    private readonly Func<DateTimeOffset> now;
    private readonly Func<DateTimeOffset> lastActivity;
    private readonly Action<SchedulerEvent> onEvent;
    private bool displayOff;

    public PowerMonitor(Func<DateTimeOffset> now, Func<DateTimeOffset> lastActivity, Action<SchedulerEvent> onEvent)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(lastActivity);
        ArgumentNullException.ThrowIfNull(onEvent);
        this.now = now;
        this.lastActivity = lastActivity;
        this.onEvent = onEvent;
    }

    /// <summary>
    /// The signal a window message carries, or null for one that means nothing here.
    /// <paramref name="setting"/> and <paramref name="settingData"/> are the
    /// <c>POWERBROADCAST_SETTING</c> a <c>PBT_POWERSETTINGCHANGE</c> points at.
    /// </summary>
    /// <remarks>
    /// <c>PBT_APMRESUMESUSPEND</c> is left out: it follows <c>PBT_APMRESUMEAUTOMATIC</c> whenever
    /// the user wakes the PC, and would report the same wake twice.
    /// </remarks>
    public static PowerSignal? Translate(int message, long wParam, Guid? setting = null, uint? settingData = null) =>
        message switch
        {
            WmPowerBroadcast => wParam switch
            {
                PbtApmSuspend => PowerSignal.Suspend,
                PbtApmResumeAutomatic => PowerSignal.Resume,
                PbtPowerSettingChange when setting == ConsoleDisplayState => settingData switch
                {
                    0 => PowerSignal.DisplayOff,
                    1 => PowerSignal.DisplayOn,
                    2 => PowerSignal.DisplayDimmed,
                    _ => null,
                },
                _ => null,
            },
            WmWtsSessionChange => wParam switch
            {
                WtsSessionLock => PowerSignal.Lock,
                WtsSessionUnlock => PowerSignal.Unlock,
                _ => null,
            },
            _ => null,
        };

    /// <summary>
    /// Sends the scheduler event a signal stands for. A display coming on is a wake only after it
    /// was off: registering for the display state makes Windows send the current state at once,
    /// and coming back from dimmed is the user nudging the mouse, neither of which is a wake.
    /// </summary>
    public void Handle(PowerSignal signal)
    {
        switch (signal)
        {
            case PowerSignal.Suspend:
                onEvent(new SchedulerEvent.Sleep());
                break;
            case PowerSignal.DisplayOff:
                displayOff = true;
                onEvent(new SchedulerEvent.Sleep());
                break;
            case PowerSignal.DisplayOn:
                if (displayOff)
                {
                    displayOff = false;
                    EmitWake();
                }
                break;
            case PowerSignal.DisplayDimmed:
                break;
            case PowerSignal.Resume:
                EmitWake();
                break;
            case PowerSignal.Lock:
                onEvent(new SchedulerEvent.Lock());
                break;
            case PowerSignal.Unlock:
                EmitUnlock();
                break;
        }
    }

    /// <summary>Whole seconds since the last activity, truncated as Swift's <c>Int(_:)</c> does, never negative.</summary>
    public int GapSeconds() => Math.Max(0, (int)(now() - lastActivity()).TotalSeconds);

    private void EmitWake() => onEvent(new SchedulerEvent.Wake(GapSeconds()));

    private void EmitUnlock() => onEvent(new SchedulerEvent.Unlock(GapSeconds()));
}
