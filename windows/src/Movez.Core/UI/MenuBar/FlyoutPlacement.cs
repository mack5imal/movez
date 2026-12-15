namespace Movez.Core.UI.MenuBar;

/// <summary>
/// Where the tray flyout goes: the Windows counterpart of the Mac dropdown hanging under its
/// menu-bar item (DECISIONS 116). Kept in the core, in physical pixels like
/// <see cref="Panels.PanelPlacement"/>, so the maths runs in the Mac-side tests.
/// </summary>
/// <remarks>
/// The flyout sits against the tray icon on the taskbar's side of the screen, centred on the icon
/// along the taskbar, and is then clamped into the working area of the display the icon is on, so
/// an icon near a screen edge never pushes the flyout off it. When Windows cannot say where the icon
/// is (it is in the overflow area, or the shell is restarting), the flyout goes in the taskbar's
/// corner of the working area, the corner the notification area lives in.
/// </remarks>
public static class FlyoutPlacement
{
    /// <summary>The gap between the flyout and the taskbar or screen edge, in device-independent pixels.</summary>
    public const double Gap = 8;

    /// <summary>Which edge of a display the taskbar is docked to.</summary>
    public enum TaskbarEdge
    {
        Bottom,
        Top,
        Left,
        Right,
    }

    /// <summary>
    /// The flyout's frame in physical pixels. <paramref name="icon"/> is the tray icon's rectangle,
    /// or null when it is unknown; <paramref name="size"/> is the flyout's size in
    /// device-independent pixels, which is scaled by the chosen display's DPI. Null when no display
    /// is attached.
    /// </summary>
    public static ScreenRect? Place(ScreenRect? icon, IReadOnlyList<MonitorLayout> monitors, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (Screen(icon, monitors) is not { } monitor)
        {
            return null;
        }
        var scale = monitor.Scale;
        var flyoutWidth = Math.Round(width * scale, MidpointRounding.AwayFromZero);
        var flyoutHeight = Math.Round(height * scale, MidpointRounding.AwayFromZero);
        var gap = Math.Round(Gap * scale, MidpointRounding.AwayFromZero);
        var work = monitor.WorkArea;
        var edge = Edge(monitor);

        double x;
        double y;
        if (icon is { } anchor)
        {
            (x, y) = edge switch
            {
                TaskbarEdge.Top => (anchor.MidX - (flyoutWidth / 2), work.MinY + gap),
                TaskbarEdge.Left => (work.MinX + gap, anchor.MidY - (flyoutHeight / 2)),
                TaskbarEdge.Right => (work.MaxX - flyoutWidth - gap, anchor.MidY - (flyoutHeight / 2)),
                _ => (anchor.MidX - (flyoutWidth / 2), work.MaxY - flyoutHeight - gap),
            };
        }
        else
        {
            x = edge == TaskbarEdge.Left ? work.MinX + gap : work.MaxX - flyoutWidth - gap;
            y = edge == TaskbarEdge.Top ? work.MinY + gap : work.MaxY - flyoutHeight - gap;
        }

        x = Clamp(x, work.MinX + gap, work.MaxX - flyoutWidth - gap);
        y = Clamp(y, work.MinY + gap, work.MaxY - flyoutHeight - gap);
        return new ScreenRect(
            Math.Round(x, MidpointRounding.AwayFromZero),
            Math.Round(y, MidpointRounding.AwayFromZero),
            flyoutWidth,
            flyoutHeight);
    }

    /// <summary>
    /// The display the icon is on: the one holding the icon's centre, else the primary display
    /// (where the notification area is unless the user moved the taskbar), else the first.
    /// </summary>
    public static MonitorLayout? Screen(ScreenRect? icon, IReadOnlyList<MonitorLayout> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (monitors.Count == 0)
        {
            return null;
        }
        if (icon is { } anchor)
        {
            var centre = new ScreenPoint(anchor.MidX, anchor.MidY);
            foreach (var monitor in monitors)
            {
                if (monitor.Bounds.Contains(centre))
                {
                    return monitor;
                }
            }
        }
        foreach (var monitor in monitors)
        {
            if (monitor.IsPrimary)
            {
                return monitor;
            }
        }
        return monitors[0];
    }

    /// <summary>
    /// The taskbar's edge, read from the gap between the display's bounds and its working area. A
    /// display with no gap (an auto-hiding taskbar, or a second display without one) is taken to
    /// have it at the bottom, Windows' default.
    /// </summary>
    public static TaskbarEdge Edge(MonitorLayout monitor)
    {
        var bounds = monitor.Bounds;
        var work = monitor.WorkArea;
        var gaps = new (TaskbarEdge Edge, double Size)[]
        {
            (TaskbarEdge.Bottom, bounds.MaxY - work.MaxY),
            (TaskbarEdge.Top, work.MinY - bounds.MinY),
            (TaskbarEdge.Left, work.MinX - bounds.MinX),
            (TaskbarEdge.Right, bounds.MaxX - work.MaxX),
        };
        var best = gaps[0];
        foreach (var gap in gaps)
        {
            if (gap.Size > best.Size)
            {
                best = gap;
            }
        }
        return best.Size > 0 ? best.Edge : TaskbarEdge.Bottom;
    }

    /// <summary>Pins <paramref name="value"/> between the bounds, preferring the lower one when the flyout is wider than the room.</summary>
    private static double Clamp(double value, double lower, double upper) =>
        upper < lower ? lower : Math.Min(Math.Max(value, lower), upper);
}
