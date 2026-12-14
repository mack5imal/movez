using System.Windows;
using System.Windows.Controls;
using Movez.App.DesignSystem;
using Movez.App.MenuBar;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.App.Debug;

/// <summary>
/// The tray dropdown as a snapshot: the menu under a stand-in menu bar, over a placeholder desktop,
/// the framing the handoff's dropdown screenshot uses. The port of Swift's <c>MenuSnapshot</c> and
/// the menu table of its <c>SnapshotRenderer</c>.
/// </summary>
/// <remarks>
/// The bar stays the Mac's light menu bar rather than a taskbar: the snapshot is held against the
/// Mac's, and the framing is the design's, not the platform's.
/// </remarks>
public static class MenuSnapshotView
{
    public const double BarHeight = 26;

    /// <summary>The menu surface drawn from its fixture, or null for a surface of another family.</summary>
    public static FrameworkElement? For(SnapshotSurface surface) =>
        Snapshot(surface) is { } snapshot ? Build(snapshot, surface.Size()) : null;

    /// <summary>The fixture a menu surface is drawn from.</summary>
    public static MenuSnapshot? Snapshot(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.MenuSitting => new MenuSnapshot(SnapshotFixtures.MenuSitting()),
        SnapshotSurface.MenuPaused => new MenuSnapshot(SnapshotFixtures.MenuPaused()),
        SnapshotSurface.MenuOffHours => new MenuSnapshot(SnapshotFixtures.MenuOffHours()),
        SnapshotSurface.MenuAway => new MenuSnapshot(SnapshotFixtures.MenuAway()),
        SnapshotSurface.MenuNotice => new MenuSnapshot(SnapshotFixtures.MenuOffHours(), PendingNotice: true),
        SnapshotSurface.MenuStrength => new MenuSnapshot(SnapshotFixtures.MenuStrength()),
        SnapshotSurface.MenuStrengthPaused => new MenuSnapshot(SnapshotFixtures.MenuStrengthPaused()),
        SnapshotSurface.MenuStrengthOffHours => new MenuSnapshot(SnapshotFixtures.MenuStrengthOffHours()),
        SnapshotSurface.MenuStrengthAway => new MenuSnapshot(SnapshotFixtures.MenuStrengthAway()),
        _ => null,
    };

    public static FrameworkElement Build(MenuSnapshot snapshot, SnapshotSize canvas)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var grid = new Grid
        {
            Width = canvas.Width,
            Height = canvas.Height,
            ClipToBounds = true,
            Background = TokenBrushes.Brush(Tokens.Backdrop.MenuDesktop),
        };
        grid.Children.Add(MenuBar(snapshot.State));
        var menu = snapshot.PendingNotice ? NoticePendingMenu.Build() : MenuBarView.Build(snapshot.State);
        menu.HorizontalAlignment = HorizontalAlignment.Right;
        menu.VerticalAlignment = VerticalAlignment.Top;
        menu.Margin = new Thickness(0, BarHeight + 6, 28, 0);
        grid.Children.Add(menu);
        return grid;
    }

    /// <summary>The system menu bar, only as far as it takes to show where the icon sits.</summary>
    private static Grid MenuBar(MenuBarState state)
    {
        var ink = Tokens.Backdrop.LightBarInk;
        var items = StackView.H(MenuIconSheetView.LabelGap, StackAlignment.Center, new MenuBarIconView(state, ink));
        if (state.LabelText.Length > 0)
        {
            items.Children.Add(new MovezText(state.LabelText, MovezType.MenuSecondary, ink));
        }
        items.HorizontalAlignment = HorizontalAlignment.Right;
        items.VerticalAlignment = VerticalAlignment.Center;
        items.Margin = new Thickness(12, 0, 12, 0);
        var bar = new Grid
        {
            Height = BarHeight,
            VerticalAlignment = VerticalAlignment.Top,
            Background = TokenBrushes.Brush(Tokens.Backdrop.LightBar),
        };
        bar.Children.Add(items);
        return bar;
    }
}

/// <summary>
/// The tray glyph at the moments worth looking at, drawn large enough to judge. The port of Swift's
/// <c>MenuIconStrip</c>.
/// </summary>
public static class MenuIconStripView
{
    public static FrameworkElement Build(MenuIconStrip strip)
    {
        ArgumentNullException.ThrowIfNull(strip);
        var glyph = ModeGlyph.MenuBar(strip.Definition);
        var row = StackView.H(40, StackAlignment.Start);
        foreach (var sample in MenuIconStrip.Samples)
        {
            var column = StackView.V(14, StackAlignment.Center,
                new MenuBarIconView(sample.Mode, sample.Fraction, glyph, MenuIconStrip.DrawSize, Tokens.Text),
                new MovezText(sample.Label, MovezType.MenuRow, Tokens.Text, TextAlignment.Center),
                new MovezText(sample.Caption, MovezType.MenuSecondary, Tokens.Text3, TextAlignment.Center));
            row.Children.Add(Layout.Frame(column, width: 110, horizontal: HorizontalAlignment.Center));
        }
        return Layout.Pad(row, new Thickness(40));
    }
}

/// <summary>Placement shared by the sheets, which SwiftUI's renderer centres on their canvas.</summary>
internal static class SnapshotPlacement
{
    /// <summary>
    /// Centres <paramref name="view"/> on a canvas the way a SwiftUI <c>ZStack</c> does, even when
    /// the view is wider than the canvas and overhangs both edges equally, where WPF would pin an
    /// oversized child to the top left.
    /// </summary>
    public static FrameworkElement Centred(FrameworkElement view, SnapshotSize canvas)
    {
        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = view.DesiredSize;
        var host = new Canvas { Width = canvas.Width, Height = canvas.Height, ClipToBounds = true };
        // Offsets land on whole pixels at 2x, as SwiftUI rounds a centred frame's origin.
        Canvas.SetLeft(view, Math.Round((canvas.Width - size.Width) / 2 * 2) / 2);
        Canvas.SetTop(view, Math.Round((canvas.Height - size.Height) / 2 * 2) / 2);
        host.Children.Add(view);
        return host;
    }
}
