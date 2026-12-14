using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Movez.Core.Signals;

namespace Movez.App.Signals;

/// <summary>
/// The Windows readers behind the four signal interfaces. Each decision lives in Movez.Core and is
/// tested on the Mac; what is here only asks Windows and hands the answer over.
/// </summary>
internal static class WindowsSignals
{
    /// <summary>Movez's own process name: what the fullscreen reader must never count against itself.</summary>
    public static string OwnProcessName { get; } = CurrentProcessName();

    /// <summary>Idle from <c>GetLastInputInfo</c> against <c>GetTickCount64</c> (DECISIONS 108).</summary>
    public static IdleMonitor Idle() => new(LastInputTick, NativeSignals.GetTickCount64);

    /// <summary>
    /// The microphone reader: the consent store under <paramref name="consentStorePath"/> in
    /// HKEY_CURRENT_USER, OR'd with Core Audio's capture sessions (DECISIONS 110). The path is a
    /// parameter so the tests can point it at a key of their own and never touch the real store.
    /// </summary>
    public static MicrophoneMonitor Microphone(string consentStorePath = ConsentStore.MicrophonePath) =>
        new(
            Environment.ProcessId,
            CoreAudioSessions.CaptureSessions,
            // Windows has no device-wide "running somewhere" to fall back on that does not capture,
            // and the consent store already stands beside Core Audio, so there is no device list.
            () => [],
            () => RegistryNode.OpenCurrentUser(consentStorePath));

    /// <summary>Screen capture from the Windows signatures file and the process table (DECISIONS 111).</summary>
    public static ScreenCaptureMonitor Capture(CaptureSignatures? signatures = null) => new(signatures);

    /// <summary>The shell's notification state, then the foreground window's bounds (DECISIONS 112).</summary>
    public static FullscreenMonitor Fullscreen() =>
        new(OwnProcessName, ForegroundProcessName, NotificationState, ForegroundWindowBounds, ForegroundScreen);

    /// <summary>
    /// <c>Movez.exe --probe-signals</c>: five readings a second apart, then the consent store's live
    /// entries, so a real call can be checked against what was read.
    /// </summary>
    public static int Probe(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var microphone = Microphone();
        var capture = Capture();
        var code = SignalProbe.Run(Idle(), microphone, capture, Fullscreen(), output, wait => Thread.Sleep(wait));
        using (var store = RegistryNode.OpenCurrentUser(ConsentStore.MicrophonePath))
        {
            var live = store is null ? [] : ConsentStore.LiveEntries(store);
            output.WriteLine($"consent-store={(store is null ? "absent" : "read")} live={(live.Count == 0 ? "-" : string.Join(",", live))}");
        }
        var sessions = CoreAudioSessions.CaptureSessions();
        output.WriteLine($"core-audio={(sessions is null ? "unreadable" : $"{sessions.Count} capture sessions, {sessions.Count(session => session.IsRunningInput)} active")}");
        output.WriteLine($"capture-signatures={capture.SignatureCount} enabled={capture.EnabledSignatureCount} matched={capture.MatchedSignature()?.Name ?? "-"}");
        output.Flush();
        return code;
    }

    private static uint? LastInputTick()
    {
        var info = new NativeSignals.LastInputInfo { Size = (uint)Marshal.SizeOf<NativeSignals.LastInputInfo>() };
        return NativeSignals.GetLastInputInfo(ref info) ? info.Time : null;
    }

    private static FullscreenMonitor.NotificationState? NotificationState() =>
        NativeSignals.SHQueryUserNotificationState(out var state) == 0 ? (FullscreenMonitor.NotificationState)state : null;

    private static string? ForegroundProcessName()
    {
        var window = NativeSignals.GetForegroundWindow();
        if (window == IntPtr.Zero)
        {
            return null;
        }
        _ = NativeSignals.GetWindowThreadProcessId(window, out var pid);
        if (pid == 0)
        {
            return null;
        }
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // The process ended between the window lookup and the name lookup.
            return null;
        }
    }

    /// <summary>
    /// The foreground window's bounds, in the physical pixels the monitor rects are in too. The
    /// desktop itself fills the screen whenever nothing else is in front, so its windows are left out.
    /// </summary>
    private static IReadOnlyList<FullscreenMonitor.Bounds> ForegroundWindowBounds()
    {
        var window = NativeSignals.GetForegroundWindow();
        if (window == IntPtr.Zero || window == NativeSignals.GetShellWindow() || IsDesktop(window))
        {
            return [];
        }
        return NativeSignals.GetWindowRect(window, out var rect) ? [Bounds(rect)] : [];
    }

    /// <summary>The monitor the foreground window is on: the only one it could be filling.</summary>
    private static IReadOnlyList<FullscreenMonitor.Screen> ForegroundScreen()
    {
        var window = NativeSignals.GetForegroundWindow();
        var monitor = NativeSignals.MonitorFromWindow(window, NativeSignals.MonitorDefaultToNearest);
        var info = new NativeSignals.MonitorInfo { Size = (uint)Marshal.SizeOf<NativeSignals.MonitorInfo>() };
        return monitor != IntPtr.Zero && NativeSignals.GetMonitorInfo(monitor, ref info) ? [new FullscreenMonitor.Screen(Bounds(info.Monitor))] : [];
    }

    private static FullscreenMonitor.Bounds Bounds(NativeSignals.Rect rect) =>
        new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    private static bool IsDesktop(IntPtr window)
    {
        const int capacity = 64;
        var buffer = Marshal.AllocHGlobal(capacity * sizeof(char));
        try
        {
            var length = NativeSignals.GetClassName(window, buffer, capacity);
            var name = length > 0 ? Marshal.PtrToStringUni(buffer, length) : "";
            return name is "Progman" or "WorkerW";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static string CurrentProcessName()
    {
        using var process = Process.GetCurrentProcess();
        return process.ProcessName;
    }
}
