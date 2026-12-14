namespace Movez.Core.UI.DesignSystem;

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
