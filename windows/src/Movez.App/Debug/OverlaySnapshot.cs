using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Movez.App.DesignSystem;
using Movez.App.Overlay;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.App.Debug;

/// <summary>
/// The overlay as a snapshot: the card over the screen dim, on a placeholder desktop. The port of
/// Swift's <c>OverlaySnapshot</c> and <c>StrengthOverlaySnapshot</c>.
/// </summary>
/// <remarks>
/// The live overlay puts a blur of the desktop behind the dim; a backdrop blur cannot be rendered
/// offscreen faithfully, so the snapshot draws the dim flat over a light placeholder, exactly as the
/// handoff screenshots and the Mac's snapshots do.
/// </remarks>
public static class OverlaySnapshot
{
    /// <summary>The overlay surface drawn from its fixture, or null for a surface of another family.</summary>
    public static FrameworkElement? For(SnapshotSurface surface)
    {
        if (MovementState(surface) is { } movement)
        {
            return Movement(movement);
        }
        return StrengthState(surface) is { } strength ? Strength(strength) : null;
    }

    public static FrameworkElement Movement(OverlayState state) => Screen(OverlayView.Build(state));

    public static FrameworkElement Strength(StrengthOverlayState state) => Screen(new StrengthOverlayView(state).Build());

    private static Grid Screen(FrameworkElement card)
    {
        var screen = SnapshotSurfaceExtensions.Screen;
        var grid = new Grid { Width = screen.Width, Height = screen.Height, ClipToBounds = true };
        grid.Children.Add(new Rectangle { Fill = Desktop(screen) });
        grid.Children.Add(new Rectangle { Fill = TokenBrushes.Brush(Tokens.Dim) });
        grid.Children.Add(card);
        return grid;
    }

    /// <summary>
    /// A stand-in for whatever the user was looking at: SwiftUI's top-leading to bottom-trailing
    /// gradient. SwiftUI draws it between the two corners in the screen's own coordinates, so it is
    /// mapped absolutely here; a relative WPF gradient would tilt its bands on a wide screen.
    /// </summary>
    private static LinearGradientBrush Desktop(SnapshotSize screen) => new(
        new GradientStopCollection
        {
            new(TokenBrushes.ColorOf(Tokens.Backdrop.OverlayDesktopTop), 0),
            new(TokenBrushes.ColorOf(Tokens.Backdrop.OverlayDesktopBottom), 1),
        },
        new Point(0, 0),
        new Point(screen.Width, screen.Height))
    {
        MappingMode = BrushMappingMode.Absolute,
    };

    private static OverlayState? MovementState(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.OverlayFull => SnapshotFixtures.OverlayRunning(),
        SnapshotSurface.OverlayLeadIn => SnapshotFixtures.OverlayLeadIn(),
        SnapshotSurface.OverlayPaused => SnapshotFixtures.OverlayPaused(),
        SnapshotSurface.OverlaySide => SnapshotFixtures.OverlaySide(),
        SnapshotSurface.OverlayLongName => SnapshotFixtures.OverlayLongName(),
        _ => null,
    };

    private static StrengthOverlayState? StrengthState(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.OverlayStrengthSet => SnapshotFixtures.StrengthSet(),
        SnapshotSurface.OverlayStrengthWarmUp => SnapshotFixtures.StrengthWarmUp(),
        SnapshotSurface.OverlayStrengthLeadIn => SnapshotFixtures.StrengthLeadIn(),
        SnapshotSurface.OverlayStrengthRest => SnapshotFixtures.StrengthRest(),
        SnapshotSurface.OverlayStrengthCoolDown => SnapshotFixtures.StrengthCoolDown(),
        SnapshotSurface.OverlayStrengthSide => SnapshotFixtures.StrengthSide(),
        SnapshotSurface.OverlayStrengthHold => SnapshotFixtures.StrengthHold(),
        SnapshotSurface.OverlayStrengthPaused => SnapshotFixtures.StrengthPaused(),
        SnapshotSurface.OverlayStrengthReducedMotion => SnapshotFixtures.StrengthReducedMotion(),
        SnapshotSurface.OverlayStrengthLongDose => SnapshotFixtures.StrengthLongDose(),
        SnapshotSurface.OverlayStrengthRelaxed => SnapshotFixtures.StrengthRelaxed(),
        SnapshotSurface.OverlayEndRange => SnapshotFixtures.EndRange(),
        SnapshotSurface.OverlayEndRangeLeadIn => SnapshotFixtures.EndRangeLeadIn(),
        SnapshotSurface.OverlayEndRangeSide => SnapshotFixtures.EndRangeSide(),
        SnapshotSurface.OverlayEndRangePaused => SnapshotFixtures.EndRangePaused(),
        _ => null,
    };
}
