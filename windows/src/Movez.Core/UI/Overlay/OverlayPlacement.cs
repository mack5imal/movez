using Movez.Core.UI.Panels;

namespace Movez.Core.UI.Overlay;

/// <summary>
/// Where the full-break overlay goes: one window per display, each covering that display, and
/// which of them takes the keyboard. The pure half of the app's <c>OverlayWindowController</c>,
/// kept in the core so the placement can be tested against faked monitor layouts on the Mac.
/// </summary>
/// <remarks>
/// <para>
/// Every display shows the whole break, all driven by the one view model (DECISIONS 49), so a user
/// who looks at either screen can follow it and use its buttons. The display with the pointer only
/// decides which window is asked for the keyboard, as on the Mac, where that display is
/// <c>PanelWindowController.activeScreen()</c>; Windows has no <c>NSScreen.main</c>, so the
/// primary display stands in for it.
/// </para>
/// <para>
/// Each frame is its display's whole bounds in physical pixels. A window on Windows takes the DPI of
/// the display it is mostly on, so one window per display, each exactly covering it, is also what
/// keeps a mixed-DPI desk drawn sharply. Unlike the Mac's, the dim does not stop short of the
/// taskbar (DECISIONS 114).
/// </para>
/// </remarks>
public static class OverlayPlacement
{
    /// <summary>One overlay window: the display it covers, and where.</summary>
    /// <param name="MonitorIndex">The display's index in the layout the placement was made from.</param>
    /// <param name="Bounds">The window's frame in physical pixels: the display's bounds.</param>
    /// <param name="Dpi">The display's DPI, which the window's content is drawn at.</param>
    public readonly record struct Frame(int MonitorIndex, ScreenRect Bounds, double Dpi);

    /// <summary>A whole placement: one frame per display, and the one asked for the keyboard (-1 with no display).</summary>
    public sealed record Placement(IReadOnlyList<Frame> Frames, int ActiveIndex)
    {
        /// <summary>The frame of the window asked for the keyboard, if there is a display at all.</summary>
        public Frame? Active => ActiveIndex >= 0 && ActiveIndex < Frames.Count ? Frames[ActiveIndex] : null;
    }

    /// <summary>
    /// The overlay for this layout. Called on every presentation and again whenever the layout
    /// changes while a break is up, so a display plugged in mid-break gets its own copy of the
    /// break rather than a gap, and one unplugged leaves nothing behind.
    /// </summary>
    public static Placement Place(IReadOnlyList<MonitorLayout> monitors, ScreenPoint cursor)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        var frames = new List<Frame>(monitors.Count);
        for (var index = 0; index < monitors.Count; index++)
        {
            frames.Add(new Frame(index, monitors[index].Bounds, monitors[index].Dpi));
        }
        return new Placement(frames, PanelPlacement.ActiveScreenIndex(monitors, cursor));
    }

    /// <summary>
    /// Whether <paramref name="placement"/> still fits <paramref name="monitors"/>: one frame per
    /// display, each on its display's current bounds and DPI. A display-change notification that
    /// changed nothing the overlay depends on (a wallpaper change, say) then needs no rebuild.
    /// </summary>
    public static bool Fits(Placement placement, IReadOnlyList<MonitorLayout> monitors)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(monitors);
        if (placement.Frames.Count != monitors.Count)
        {
            return false;
        }
        for (var index = 0; index < monitors.Count; index++)
        {
            var frame = placement.Frames[index];
            if (frame.Bounds != monitors[index].Bounds || frame.Dpi != monitors[index].Dpi)
            {
                return false;
            }
        }
        return true;
    }
}
