using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.Panels;

/// <summary>
/// Where the floating panels go. The port of the placement half of Swift's
/// <c>PanelWindowController</c> (its constants, <c>activeScreen</c>, <c>panelFrame</c>,
/// <c>toastFrame</c> and <c>windowFrame(forShell:)</c>), kept in the core so the maths runs in the
/// Mac-side tests; the window that uses it is the app's <c>PanelWindowController</c>.
/// </summary>
/// <remarks>
/// The Mac places in points on a y-up desktop, measuring down from the top of
/// <c>visibleFrame</c>. Windows places in physical pixels on a y-down desktop, measuring down from
/// the top of the monitor's working area, so every inset is multiplied by that monitor's scale and
/// "<c>maxY - topInset - height</c>" becomes "<c>top + topInset</c>". Rounding is the Mac's
/// <c>.rounded()</c>, half away from zero.
/// </remarks>
public static class PanelPlacement
{
    /// <summary>How long a panel takes to fade in or out, in seconds.</summary>
    public const double Fade = 0.16;

    /// <summary>The gap between the top of the working area and the top of a panel, in device-independent pixels.</summary>
    public const double TopInset = 12;

    /// <summary>
    /// The toast's inset from the right edge of the working area. It sits <see cref="TopInset"/>
    /// below the top, level with the panels, in the top-right corner.
    /// </summary>
    public const double ToastInset = 20;

    /// <summary>Room around the shell for its drop shadow, which would otherwise clip at the window edge.</summary>
    public const double ShadowMargin = 44;

    /// <summary>Fast enough that the ring drains and the toast's hairline shrinks smoothly, in seconds.</summary>
    public const double TickInterval = 0.1;

    /// <summary>
    /// The display the user is looking at, which is the one the pointer is on; failing that the
    /// main display, and failing that the first. Null when no display is attached at all, which
    /// must not crash.
    /// </summary>
    public static MonitorLayout? ActiveScreen(IReadOnlyList<MonitorLayout> screens, MonitorLayout? main, ScreenPoint cursor)
    {
        ArgumentNullException.ThrowIfNull(screens);
        foreach (var screen in screens)
        {
            if (screen.Bounds.Contains(cursor))
            {
                return screen;
            }
        }
        if (main is { } mainScreen)
        {
            return mainScreen;
        }
        return screens.Count > 0 ? screens[0] : null;
    }

    /// <summary>
    /// <see cref="ActiveScreen(IReadOnlyList{MonitorLayout}, MonitorLayout?, ScreenPoint)"/> as an
    /// index into <paramref name="screens"/>, with the primary display as the main one, which is
    /// what Windows has in place of <c>NSScreen.main</c>. -1 when there is no display.
    /// </summary>
    public static int ActiveScreenIndex(IReadOnlyList<MonitorLayout> screens, ScreenPoint cursor)
    {
        ArgumentNullException.ThrowIfNull(screens);
        for (var index = 0; index < screens.Count; index++)
        {
            if (screens[index].Bounds.Contains(cursor))
            {
                return index;
            }
        }
        for (var index = 0; index < screens.Count; index++)
        {
            if (screens[index].IsPrimary)
            {
                return index;
            }
        }
        return screens.Count > 0 ? 0 : -1;
    }

    /// <summary>
    /// Top-centre of the working area, clear of the top edge by <see cref="TopInset"/>.
    /// <paramref name="shell"/> is the panel's own size in device-independent pixels and
    /// <paramref name="scale"/> the display's (1 at 100%); the result is in physical pixels.
    /// </summary>
    public static ScreenRect PanelFrame(MovezSize shell, ScreenRect visible, double scale = 1)
    {
        var width = Round(shell.Width * scale);
        var height = Round(shell.Height * scale);
        return new ScreenRect(
            Round(visible.MidX - (width / 2)),
            Round(visible.MinY + (TopInset * scale)),
            width,
            height);
    }

    /// <summary>The toast's frame: top-right of the working area, <see cref="ToastInset"/> in from the right.</summary>
    public static ScreenRect ToastFrame(MovezSize shell, ScreenRect visible, double scale = 1)
    {
        var width = Round(shell.Width * scale);
        var height = Round(shell.Height * scale);
        return new ScreenRect(
            Round(visible.MaxX - (ToastInset * scale) - width),
            Round(visible.MinY + (TopInset * scale)),
            width,
            height);
    }

    /// <summary>
    /// The window is the shell plus a margin for the shadow, so the frame the design cares about
    /// is the inset one.
    /// </summary>
    public static ScreenRect WindowFrame(ScreenRect shell, double scale = 1)
    {
        var margin = Round(ShadowMargin * scale);
        return shell.InsetBy(-margin, -margin);
    }

    /// <summary>The shell's own frame inside a window frame: what <c>--panel-hygiene</c> reports.</summary>
    public static ScreenRect ShellFrame(ScreenRect window, double scale = 1)
    {
        var margin = Round(ShadowMargin * scale);
        return window.InsetBy(margin, margin);
    }

    /// <summary>Swift's <c>.rounded()</c>: to the nearest whole number, halves away from zero.</summary>
    public static double Round(double value) => Math.Round(value, MidpointRounding.AwayFromZero);
}
