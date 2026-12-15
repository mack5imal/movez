using System.Windows;
using System.Windows.Input;
using Movez.App.Desktop;
using Movez.Core.UI;
using Movez.Core.UI.MenuBar;

namespace Movez.App.MenuBar;

/// <summary>
/// The tray icon's flyout: the Mac's menu-bar dropdown, in a borderless window anchored to the icon
/// (DECISIONS 116). One window, kept and reused, whose content is rebuilt each time it opens and
/// whenever what it shows changes while it is open, as the Mac's window-style dropdown rebuilds its
/// content on every open.
/// </summary>
/// <remarks>
/// It is placed in physical pixels by <see cref="FlyoutPlacement"/> against the icon's rectangle,
/// clamped into the working area, and falls back to the taskbar's corner when the icon cannot be
/// found. Unlike the panels it does take focus, so it can hear Esc and close when the user clicks
/// anywhere else, which is how the Mac's dropdown closes.
/// </remarks>
public sealed class TrayFlyout : PlacedWindow
{
    private readonly Func<Action, FrameworkElement> build;
    private readonly Func<ScreenRect?> anchor;

    /// <param name="build">Builds the content, given the action that closes the flyout.</param>
    /// <param name="anchor">The tray icon's rectangle in physical pixels, or null when it is unknown.</param>
    public TrayFlyout(Func<Action, FrameworkElement> build, Func<ScreenRect?> anchor)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(anchor);
        this.build = build;
        this.anchor = anchor;
        ShowActivated = true;
        Title = "Movez";
        Deactivated += (_, _) => Dismiss();
        // Tab and the arrow keys walk the rows, as they walk the Mac's menu (DECISIONS 121).
        DesignSystem.KeyboardAccess.SetNavigable(this, true);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Dismiss();
            }
        };
    }

    /// <summary>How many times the flyout was opened; the smoke run reads it.</summary>
    public int OpenCount { get; private set; }

    public bool IsOpen => IsVisible;

    /// <summary>Opens the flyout against the icon, or brings it back to the front if it is already open.</summary>
    public void Open()
    {
        Rebuild();
        OpenCount += 1;
        Show();
        _ = Activate();
    }

    /// <summary>Closes the flyout, keeping the window for the next open.</summary>
    public void Dismiss()
    {
        if (IsVisible)
        {
            Hide();
        }
    }

    /// <summary>
    /// Rebuilds the content and places the window to fit it. A keyboard user's place is kept: the
    /// content is rebuilt on every coordinator tick while the flyout is open, and the focused row
    /// would otherwise go with it.
    /// </summary>
    public void Rebuild()
    {
        var focus = DesignSystem.KeyboardAccess.RememberFocus(Content as DependencyObject);
        var content = build(Dismiss);
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = content.DesiredSize;
        Content = content;
        if (FlyoutPlacement.Place(anchor(), Monitors.Current(), size.Width, size.Height) is { } frame)
        {
            Place(frame);
        }
        DesignSystem.KeyboardAccess.RestoreFocus(content, focus);
    }
}
