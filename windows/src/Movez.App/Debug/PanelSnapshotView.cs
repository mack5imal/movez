using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Movez.App.DesignSystem;
using Movez.App.Panels;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Panels;

namespace Movez.App.Debug;

/// <summary>
/// A floating panel as a snapshot: the panel where it actually sits, over a placeholder desktop.
/// The port of Swift's <c>PanelSnapshot</c> view and the panel, micro and strength-panel tables of
/// its <c>SnapshotRenderer</c>.
/// </summary>
/// <remarks>
/// The panels are placed rather than centred, top-centre under the menu bar or the toast in the
/// top-right corner, so the PNG carries the placement as well as the contents. The insets are the
/// Mac's <c>PanelWindowController.topInset</c> and <c>toastInset</c>.
/// </remarks>
public static class PanelSnapshotView
{
    /// <summary>How far below the top of the working area a panel or the toast sits.</summary>
    public const double TopInset = 12;

    /// <summary>The toast's inset from the right edge of the working area.</summary>
    public const double ToastInset = 20;

    /// <summary>The panel surface drawn from its fixture, or null for a surface of another family.</summary>
    public static FrameworkElement? For(SnapshotSurface surface) =>
        Snapshot(surface) is { } snapshot ? Build(snapshot, surface.Size()) : null;

    /// <summary>The fixture a panel surface is drawn from, with its placement.</summary>
    public static PanelSnapshot? Snapshot(SnapshotSurface surface)
    {
        if (ViewModel(surface) is not { } model)
        {
            return null;
        }
        var placement = surface == SnapshotSurface.Toast ? PanelSnapshot.PanelPlacement.TopRight : PanelSnapshot.PanelPlacement.TopCentre;
        return new PanelSnapshot(model, placement);
    }

    public static FrameworkElement Build(PanelSnapshot snapshot, SnapshotSize canvas)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var grid = new Grid { Width = canvas.Width, Height = canvas.Height, ClipToBounds = true };
        grid.Children.Add(Desktop());
        FrameworkElement panel;
        if (snapshot.Placement == PanelSnapshot.PanelPlacement.TopCentre)
        {
            panel = PanelHost.Build(snapshot.ViewModel);
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Margin = new Thickness(0, TopInset, 0, 0);
        }
        else
        {
            panel = AwayToastView.Build(snapshot.ViewModel);
            panel.HorizontalAlignment = HorizontalAlignment.Right;
            panel.Margin = new Thickness(0, TopInset, ToastInset, 0);
        }
        panel.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(panel);
        return grid;
    }

    /// <summary>
    /// A stand-in for whatever the user was looking at, with a window-ish card so the panel's
    /// shadow has something to fall on.
    /// </summary>
    private static Grid Desktop()
    {
        var desktop = new Grid { Background = TokenBrushes.Brush(Tokens.Backdrop.PanelDesktop) };
        desktop.Children.Add(new Rectangle
        {
            RadiusX = 10,
            RadiusY = 10,
            Fill = TokenBrushes.Brush(Tokens.Backdrop.PanelDesktopCard),
            Margin = new Thickness(40, 60, 120, 40),
        });
        return desktop;
    }

    private static PanelViewModel? ViewModel(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.HeadsUp => SnapshotFixtures.HeadsUp(),
        SnapshotSurface.HeadsUpDeferred => SnapshotFixtures.HeadsUp(deferred: true),
        SnapshotSurface.Toast => SnapshotFixtures.AwayToast(),
        SnapshotSurface.MicroCountIn => SnapshotFixtures.MicroCountIn(),
        SnapshotSurface.MicroFirstLeadIn => SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroFirstLeadInElapsed),
        SnapshotSurface.MicroRunning => SnapshotFixtures.MicroRunning(),
        SnapshotSurface.MicroLeadIn => SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroLeadInElapsed),
        SnapshotSurface.MicroSecond => SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroSecondElapsed),
        SnapshotSurface.MicroSide =>
            SnapshotFixtures.MicroRunning(SnapshotFixtures.MicroSideElapsed, new MicroPanelBreak(SnapshotFixtures.MicroSideBreak())),
        SnapshotSurface.HeadsUpStrength => SnapshotFixtures.StrengthHeadsUp(),
        SnapshotSurface.HeadsUpStrengthEndRange => SnapshotFixtures.StrengthHeadsUp(HeadsUpAnnouncement.EndRange),
        SnapshotSurface.HeadsUpStrengthDeferred => SnapshotFixtures.StrengthHeadsUp(deferred: true),
        SnapshotSurface.MicroStrengthCountIn => SnapshotFixtures.StrengthMicroCountIn(),
        SnapshotSurface.MicroStrengthLeadIn => SnapshotFixtures.StrengthMicroRunning(SnapshotFixtures.MicroFirstLeadInElapsed),
        SnapshotSurface.MicroStrengthRunning => SnapshotFixtures.StrengthMicroRunning(),
        SnapshotSurface.MicroStrengthSide => SnapshotFixtures.StrengthMicroRunning(SnapshotFixtures.MicroSideElapsed, perSide: true),
        SnapshotSurface.MicroStrengthSecond => SnapshotFixtures.StrengthMicroRunning(SnapshotFixtures.MicroLeadInElapsed),
        SnapshotSurface.MicroStrengthLongText => SnapshotFixtures.StrengthMicroLongText(),
        _ => null,
    };
}
