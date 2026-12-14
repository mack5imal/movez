using System.Runtime.InteropServices;
using System.Windows.Interop;
using Movez.Core.Signals;

namespace Movez.App.Signals;

/// <summary>
/// A message-only window that receives Windows' power and session messages and hands each to the
/// core's <see cref="PowerMonitor"/>, which turns it into a scheduler event (DECISIONS 109).
/// </summary>
/// <remarks>
/// A message-only window gets no broadcasts, so each message is registered for and sent to it
/// directly: <c>RegisterSuspendResumeNotification</c> for <c>PBT_APMSUSPEND</c> and
/// <c>PBT_APMRESUMEAUTOMATIC</c>, <c>RegisterPowerSettingNotification</c> for the console display
/// state (Modern Standby turns the display off rather than suspending), and
/// <c>WTSRegisterSessionNotification</c> for lock and unlock. It must be made on the UI thread,
/// whose dispatcher pumps its messages, so events reach the coordinator there as the Mac's reach
/// the main actor.
/// </remarks>
internal sealed class PowerWindow : IDisposable
{
    private const int HwndMessage = -3;

    private readonly PowerMonitor monitor;
    private readonly HwndSource source;
    private readonly IntPtr suspendResume;
    private readonly IntPtr displayState;
    private readonly bool sessionRegistered;

    public PowerWindow(PowerMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        this.monitor = monitor;
        source = new HwndSource(new HwndSourceParameters("MovezPower")
        {
            ParentWindow = new IntPtr(HwndMessage),
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        });
        source.AddHook(Hook);
        suspendResume = NativeSignals.RegisterSuspendResumeNotification(Handle, NativeSignals.DeviceNotifyWindowHandle);
        displayState = NativeSignals.RegisterPowerSettingNotification(Handle, PowerMonitor.ConsoleDisplayState, NativeSignals.DeviceNotifyWindowHandle);
        sessionRegistered = NativeSignals.WTSRegisterSessionNotification(Handle, NativeSignals.NotifyForThisSession);
    }

    public IntPtr Handle => source.Handle;

    /// <summary>Whether each registration took, for the tests and the probe.</summary>
    public bool IsRegistered => suspendResume != IntPtr.Zero && displayState != IntPtr.Zero && sessionRegistered;

    public void Dispose()
    {
        if (suspendResume != IntPtr.Zero)
        {
            NativeSignals.UnregisterSuspendResumeNotification(suspendResume);
        }
        if (displayState != IntPtr.Zero)
        {
            NativeSignals.UnregisterPowerSettingNotification(displayState);
        }
        if (sessionRegistered)
        {
            NativeSignals.WTSUnRegisterSessionNotification(Handle);
        }
        source.RemoveHook(Hook);
        source.Dispose();
    }

    private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != PowerMonitor.WmPowerBroadcast && message != PowerMonitor.WmWtsSessionChange)
        {
            return IntPtr.Zero;
        }
        Guid? setting = null;
        uint? data = null;
        if (message == PowerMonitor.WmPowerBroadcast && wParam.ToInt64() == PowerMonitor.PbtPowerSettingChange && lParam != IntPtr.Zero)
        {
            // POWERBROADCAST_SETTING: the setting's GUID, a DWORD length, then the data.
            setting = Marshal.PtrToStructure<Guid>(lParam);
            var length = Marshal.ReadInt32(lParam, 16);
            data = length >= sizeof(uint) ? unchecked((uint)Marshal.ReadInt32(lParam, 20)) : null;
        }
        if (PowerMonitor.Translate(message, wParam.ToInt64(), setting, data) is { } signal)
        {
            monitor.Handle(signal);
        }
        if (message == PowerMonitor.WmPowerBroadcast)
        {
            // TRUE grants any request a power broadcast carries; the app never holds the PC awake here.
            handled = true;
            return new IntPtr(1);
        }
        return IntPtr.Zero;
    }
}
