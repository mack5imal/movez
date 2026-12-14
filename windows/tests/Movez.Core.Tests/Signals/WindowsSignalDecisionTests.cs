using Movez.Core.Scheduler;
using Movez.Core.Signals;

namespace Movez.Core.Tests.Signals;

/// <summary>
/// The idle arithmetic of the Windows reader (no Swift twin: the Mac's reader asks
/// <c>CGEventSource</c>, which has no counter to wrap).
/// </summary>
public sealed class WindowsIdleTests
{
    [Fact]
    public void testIdleIsTheTicksSinceTheLastInput()
    {
        Assert.Equal(0, IdleMonitor.IdleSeconds(5_000, 5_000));
        Assert.Equal(12.5, IdleMonitor.IdleSeconds(5_000, 17_500));
    }

    /// <summary>
    /// <c>GetLastInputInfo</c> hands back a 32-bit tick that wraps after 49.7 days of uptime, while
    /// <c>GetTickCount64</c> runs on: input just before the wrap, read just after, is seconds old.
    /// </summary>
    [Fact]
    public void testTheThirtyTwoBitWrapIsCrossed()
    {
        const uint justBeforeWrap = uint.MaxValue - 999;
        const ulong justAfterWrap = (1UL << 32) + 2_000;
        Assert.Equal(3, IdleMonitor.IdleSeconds(justBeforeWrap, justAfterWrap));
    }

    /// <summary>Weeks of uptime past the wrap change nothing: only the low 32 bits are compared.</summary>
    [Fact]
    public void testUptimeBeyondTheWrapIsIgnored()
    {
        const ulong now = (3UL << 32) + 60_000;
        Assert.Equal(60, IdleMonitor.IdleSeconds(0, now));
    }

    /// <summary>
    /// The last input's tick can lead the tick read made after it; that reads as no idle, not as
    /// 49.7 days of it, on either side of the wrap.
    /// </summary>
    [Fact]
    public void testATickAheadOfNowIsNoIdle()
    {
        Assert.Equal(0, IdleMonitor.IdleSeconds(5_001, 5_000));
        Assert.Equal(0, IdleMonitor.IdleSeconds(5, (1UL << 32) + 2));
    }

    [Fact]
    public void testAFailedReadIsNoIdle()
    {
        Assert.Equal(0, new IdleMonitor(() => null, () => 99_000).IdleSeconds());
        Assert.Equal(4, new IdleMonitor(() => 1_000, () => 5_000).IdleSeconds());
    }
}

/// <summary>
/// How Windows' power and session messages become scheduler events (no Swift twin: the Mac's
/// monitor observes notifications and has no message to translate).
/// </summary>
public sealed class WindowsPowerTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 7, 9, 0, 0, TimeSpan.Zero);

    private static (PowerMonitor Monitor, List<SchedulerEvent> Events, Action<double> Advance) Make()
    {
        var events = new List<SchedulerEvent>();
        var now = Start;
        var monitor = new PowerMonitor(() => now, () => Start, events.Add);
        return (monitor, events, seconds => now = now.AddSeconds(seconds));
    }

    [Fact]
    public void testMessagesTranslateAsTheMacsNotificationsDo()
    {
        Assert.Equal(PowerSignal.Suspend, PowerMonitor.Translate(PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtApmSuspend));
        Assert.Equal(PowerSignal.Resume, PowerMonitor.Translate(PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtApmResumeAutomatic));
        Assert.Equal(PowerSignal.Lock, PowerMonitor.Translate(PowerMonitor.WmWtsSessionChange, PowerMonitor.WtsSessionLock));
        Assert.Equal(PowerSignal.Unlock, PowerMonitor.Translate(PowerMonitor.WmWtsSessionChange, PowerMonitor.WtsSessionUnlock));
        var display = PowerMonitor.ConsoleDisplayState;
        Assert.Equal(PowerSignal.DisplayOff, PowerMonitor.Translate(PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtPowerSettingChange, display, 0));
        Assert.Equal(PowerSignal.DisplayOn, PowerMonitor.Translate(PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtPowerSettingChange, display, 1));
        Assert.Equal(PowerSignal.DisplayDimmed, PowerMonitor.Translate(PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtPowerSettingChange, display, 2));
    }

    [Fact]
    public void testUnrelatedMessagesMeanNothing()
    {
        // PBT_APMRESUMESUSPEND follows the automatic resume whenever the user wakes the PC.
        Assert.Null(PowerMonitor.Translate(PowerMonitor.WmPowerBroadcast, 0x0007));
        Assert.Null(PowerMonitor.Translate(PowerMonitor.WmPowerBroadcast, PowerMonitor.PbtPowerSettingChange, Guid.NewGuid(), 0));
        Assert.Null(PowerMonitor.Translate(PowerMonitor.WmWtsSessionChange, 0x5));
        Assert.Null(PowerMonitor.Translate(0x0010, PowerMonitor.PbtApmSuspend));
    }

    [Fact]
    public void testSleepAndLockAreSentAsTheyCome()
    {
        var (monitor, events, _) = Make();
        monitor.Handle(PowerSignal.Suspend);
        monitor.Handle(PowerSignal.Lock);
        Assert.Equal<SchedulerEvent>([new SchedulerEvent.Sleep(), new SchedulerEvent.Lock()], events);
    }

    /// <summary>The gap is measured from the last activity, in whole seconds, as the Mac's is.</summary>
    [Fact]
    public void testAWakeAndAnUnlockCarryTheGapSinceTheLastActivity()
    {
        var (monitor, events, advance) = Make();
        advance(3_600.9);
        monitor.Handle(PowerSignal.Resume);
        monitor.Handle(PowerSignal.Unlock);
        Assert.Equal<SchedulerEvent>([new SchedulerEvent.Wake(3_600), new SchedulerEvent.Unlock(3_600)], events);
    }

    /// <summary>
    /// Registering for the display state makes Windows send the current one at once, and coming
    /// back from dimmed is a nudge of the mouse: only a display that was off wakes.
    /// </summary>
    [Fact]
    public void testTheDisplayWakesOnlyAfterItWasOff()
    {
        var (monitor, events, advance) = Make();
        monitor.Handle(PowerSignal.DisplayOn);
        monitor.Handle(PowerSignal.DisplayDimmed);
        monitor.Handle(PowerSignal.DisplayOn);
        Assert.Empty(events);

        monitor.Handle(PowerSignal.DisplayOff);
        advance(600);
        monitor.Handle(PowerSignal.DisplayOn);
        monitor.Handle(PowerSignal.DisplayOn);
        Assert.Equal<SchedulerEvent>([new SchedulerEvent.Sleep(), new SchedulerEvent.Wake(600)], events);
    }

    [Fact]
    public void testAClockThatRunsBackwardsIsNoGap()
    {
        var (monitor, events, advance) = Make();
        advance(-30);
        monitor.Handle(PowerSignal.Resume);
        Assert.Equal<SchedulerEvent>([new SchedulerEvent.Wake(0)], events);
    }
}
