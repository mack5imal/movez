using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.MenuBar;

/// <summary>
/// The tray icon's measurements and how each mode draws it: an 18 pt circle with the current
/// mode's glyph inside, whose spent arc in a sitting bout is the fraction of the bout already gone.
/// </summary>
/// <remarks>
/// The port of the numbers in Swift's <c>MenuBarIcon</c>. The drawing itself belongs to the app,
/// which paints with these so the icon cannot drift from the Mac's: every mode draws the same
/// circle, and modes differ by glyph only.
/// </remarks>
public static class MenuBarIcon
{
    /// <summary>The full icon height.</summary>
    public const double PointSize = Tokens.Metric.MenuBarIcon;

    // The design's measurements at 18 pt; everything scales with the drawn size.
    public const double RingRadius = 8;
    public const double RingStroke = 1.6;
    public const double GlyphSize = 10;
    public const double GlyphStroke = 1.1;

    /// <summary>The paused ring's dash and gap, in hundredths of the circle's length.</summary>
    public static readonly (double Dash, double Gap) PausedDash = (6, 5);

    /// <summary>The alpha the whole ring is drawn at before any progress goes on top.</summary>
    public static double RingAlpha(MenuBarMode mode) => mode switch
    {
        MenuBarMode.Sitting => Tokens.IconTrackAlpha,
        MenuBarMode.Paused => Tokens.IconPausedAlpha,
        MenuBarMode.OffHours => Tokens.IconOffhoursAlpha,
        _ => Tokens.IconAwayAlpha,
    };

    /// <summary>
    /// Off hours the glyph goes quiet with the ring; otherwise it is the one thing always at full
    /// strength.
    /// </summary>
    public static double GlyphAlpha(MenuBarMode mode) => mode == MenuBarMode.OffHours ? Tokens.IconOffhoursAlpha : 1;

    /// <summary>Only a sitting bout has progress to show.</summary>
    public static bool ShowsProgress(MenuBarMode mode) => mode == MenuBarMode.Sitting;

    /// <summary>The dash pattern of the ring at <paramref name="size"/>, null for a solid ring. Only a pause dashes it.</summary>
    public static IReadOnlyList<double>? DashPattern(MenuBarMode mode, double size = PointSize)
    {
        if (mode != MenuBarMode.Paused)
        {
            return null;
        }
        var unit = 2 * Math.PI * RingRadius * size / PointSize / 100;
        return [PausedDash.Dash * unit, PausedDash.Gap * unit];
    }

    /// <summary>The spent arc's share of the circle, clamped, drawn from twelve o'clock clockwise.</summary>
    public static double SpentFraction(double fraction) => Math.Max(0, Math.Min(1, fraction));
}
