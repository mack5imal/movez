namespace Movez.App.Overlay;

/// <summary>
/// The full-break windows, one per display. The port of Swift's <c>OverlayWindowController</c>; this
/// part holds the timing the overlay's views share, and the windows themselves are a later part.
/// </summary>
public sealed partial class OverlayWindowController
{
    /// <summary>
    /// How long the dim takes to fade once a break ends. A strength card fades faster
    /// (<see cref="StrengthOverlayScreen.CardFade"/>), so it is gone before the dim is.
    /// </summary>
    public const double DismissFade = 0.3;
}
