using System.Runtime.InteropServices;
using Movez.Core.UI;
using Movez.Core.UI.Panels;

namespace Movez.App.Desktop;

/// <summary>
/// The displays attached right now, as the core's <see cref="MonitorLayout"/>s in physical pixels,
/// and where the pointer is. The app is per-monitor DPI aware (V2, in <c>app.manifest</c>), so
/// Windows reports every rectangle unscaled.
/// </summary>
internal static unsafe class Monitors
{
    /// <summary>Every attached display in the order Windows enumerates them, the primary flagged.</summary>
    public static IReadOnlyList<MonitorLayout> Current()
    {
        var found = new List<MonitorLayout>();
        var handle = GCHandle.Alloc(found);
        try
        {
            _ = NativeWindows.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, &OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }
        return found;
    }

    /// <summary>The pointer's position in physical pixels, or the origin when Windows cannot say (a locked session).</summary>
    public static ScreenPoint Cursor() =>
        NativeWindows.GetCursorPos(out var point) ? new ScreenPoint(point.X, point.Y) : new ScreenPoint(0, 0);

    /// <summary>The display the pointer is on, as the panels and the overlay pick it (<c>PanelWindowController.activeScreen</c>).</summary>
    public static MonitorLayout? Active()
    {
        var monitors = Current();
        var index = PanelPlacement.ActiveScreenIndex(monitors, Cursor());
        return index >= 0 ? monitors[index] : null;
    }

    public static ScreenRect ToScreenRect(NativeWindows.Rect rect) =>
        new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    [UnmanagedCallersOnly]
    private static int OnMonitor(IntPtr monitor, IntPtr dc, NativeWindows.Rect* clip, IntPtr data)
    {
        if (GCHandle.FromIntPtr(data).Target is not List<MonitorLayout> found)
        {
            return 0;
        }
        var info = new NativeWindows.MonitorInfo { Size = (uint)sizeof(NativeWindows.MonitorInfo) };
        if (!NativeWindows.GetMonitorInfo(monitor, ref info))
        {
            return 1;
        }
        // A display whose DPI cannot be read is drawn at 100%, which is what Windows itself assumes.
        var dpi = NativeWindows.GetDpiForMonitor(monitor, NativeWindows.MdtEffectiveDpi, out var dpiX, out _) == 0 && dpiX > 0
            ? dpiX
            : MonitorLayout.StandardDpi;
        found.Add(new MonitorLayout(
            ToScreenRect(info.Monitor),
            ToScreenRect(info.Work),
            dpi,
            (info.Flags & NativeWindows.MonitorInfoFPrimary) != 0));
        return 1;
    }
}
