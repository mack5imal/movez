namespace Movez.Core.UI.DesignSystem;

/// <summary>A colour as the design writes it: sRGB channels from 0 to 1, and an alpha.</summary>
/// <remarks>
/// The port of Swift's <c>MovezColor</c>. It lives in the platform-neutral layer so the palette's
/// legibility is checked once, by <see cref="Contrast"/>, for both the tests and the app that
/// paints with it.
/// </remarks>
public readonly record struct MovezColor(double Red, double Green, double Blue, double Alpha = 1)
{
    /// <summary>A colour from its 0xRRGGBB hex.</summary>
    public static MovezColor Hex(uint hex, double alpha = 1) => new(
        ((hex >> 16) & 0xFF) / 255.0,
        ((hex >> 8) & 0xFF) / 255.0,
        (hex & 0xFF) / 255.0,
        alpha);

    public MovezColor Opacity(double alpha) => this with { Alpha = alpha };
}

/// <summary>WCAG 2.1 contrast, so the palette's legibility is a number in a test rather than an opinion.</summary>
public static class Contrast
{
    /// <summary>The minimum ratio WCAG AA asks of body text.</summary>
    public const double Aa = 4.5;

    public static double RelativeLuminance(MovezColor color)
    {
        static double Channel(double value) => value <= 0.039_28 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        return 0.2126 * Channel(color.Red) + 0.7152 * Channel(color.Green) + 0.0722 * Channel(color.Blue);
    }

    public static double Ratio(MovezColor first, MovezColor second)
    {
        var lighter = Math.Max(RelativeLuminance(first), RelativeLuminance(second));
        var darker = Math.Min(RelativeLuminance(first), RelativeLuminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>The panel fills are translucent, so the colour text actually sits on is the composite.</summary>
    public static MovezColor Composite(MovezColor top, MovezColor bottom)
    {
        double Blend(double topValue, double bottomValue) => topValue * top.Alpha + bottomValue * (1 - top.Alpha);
        return new MovezColor(Blend(top.Red, bottom.Red), Blend(top.Green, bottom.Green), Blend(top.Blue, bottom.Blue));
    }
}

/// <summary>The palette, as Swift's <c>Tokens</c> declares it.</summary>
public static partial class Tokens
{
    public static readonly MovezColor Ink = MovezColor.Hex(0x0816_1F);
    public static readonly MovezColor Accent = MovezColor.Hex(0x7FC8_B7);
    public static readonly MovezColor Text = MovezColor.Hex(0xE6F1_EE);
    public static readonly MovezColor Text2 = MovezColor.Hex(0xA9C3_C0);
    public static readonly MovezColor Text3 = MovezColor.Hex(0x5A7A_86);
    public static readonly MovezColor Warn = MovezColor.Hex(0xE2A4_5F);

    /// <summary>The translucent panel the overlay card and the floating panels are drawn on.</summary>
    public static readonly MovezColor Panel = new(18 / 255.0, 42 / 255.0, 58 / 255.0, 0.92);

    /// <summary>The panel colour without its translucency, behind the hollow lead-in disc.</summary>
    public static readonly MovezColor PanelSolid = MovezColor.Hex(0x1228_3A);

    public static readonly MovezColor AccentTintSegmented = Accent.Opacity(0.12);
    public static readonly MovezColor AccentTintBadge = Accent.Opacity(0.10);
}
