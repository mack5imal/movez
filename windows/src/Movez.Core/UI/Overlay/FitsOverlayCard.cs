using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.Overlay;

/// <summary>
/// How much the break card shrinks to fit a display smaller than the one the handoff draws it for.
/// The port of the arithmetic in Swift's <c>FitsOverlayCard</c> modifier; the WPF overlay applies it.
/// </summary>
/// <remarks>
/// The card is a fixed 1000 × 660 pt with the disc hanging off its top-right corner, so a centred
/// break needs about 1350 × 850 pt. On a smaller display (a projector, a scaled laptop panel) the
/// disc, which is the Next and Done control, would be cut off. Anything that big or bigger is drawn
/// exactly as designed.
/// </remarks>
public static class FitsOverlayCard
{
    public const double Margin = 24;

    /// <summary>The card with the disc's overhang on both sides, so it can sit centred, and a margin.</summary>
    public static MovezSize Footprint
    {
        get
        {
            var card = Tokens.Metric.OverlayCard;
            var disc = Tokens.Metric.OverlayDisc;
            var overhangAbove = disc / 2 - Tokens.Metric.OverlayDiscCentreBelowTop;
            return new MovezSize(card.Width + disc + Margin * 2, card.Height + overhangAbove * 2 + Margin * 2);
        }
    }

    /// <summary>The scale for a display of the given size in points: 1 wherever the footprint fits.</summary>
    public static double Scale(MovezSize available)
    {
        var footprint = Footprint;
        return Math.Min(1, Math.Min(available.Width / footprint.Width, available.Height / footprint.Height));
    }
}
