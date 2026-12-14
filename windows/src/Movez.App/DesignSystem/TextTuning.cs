namespace Movez.App.DesignSystem;

/// <summary>
/// The text-rendering adjustments that bring WPF's type to the Mac's, calibrated against the
/// gallery's SSIM in Windows CI (windows/parity/calibration.md, DECISIONS 101).
/// </summary>
/// <param name="RoundedLines">
/// Lay each line out as Core Text does: the ascent and descent each rounded to a whole point, the
/// baseline at the rounded ascent.
/// </param>
/// <param name="BaselineOffset">A further shift of every glyph down, in device pixels.</param>
/// <param name="Embolden">
/// The width, in device pixels, of an outline stroked around every glyph in its own colour, standing
/// in for the dilation macOS's font smoothing gives text. Zero draws plain glyph runs.
/// </param>
/// <param name="Blur">The radius, in device pixels, of a Gaussian blur over the text; zero for none.</param>
public sealed record TextTuning(bool RoundedLines, double BaselineOffset, double Embolden, double Blur)
{
    /// <summary>
    /// The app on screen: Core Text's line boxes, so every surface lays out as the Mac's does, and
    /// Windows' own crisp glyphs. A blur tuned for a 2x snapshot would only smear text on a 1x
    /// display.
    /// </summary>
    public static TextTuning Screen { get; } = new(RoundedLines: true, BaselineOffset: 0, Embolden: 0, Blur: 0);

    /// <summary>
    /// A snapshot: the same line boxes, plus the 0.8 px outline and 3 px blur that bring
    /// DirectWrite's thinner, sharper glyphs closest to Core Text's smoothed ones at 2x (the
    /// gallery went from 0.9791 to 0.9863).
    /// </summary>
    public static TextTuning Snapshot { get; } = new(RoundedLines: true, BaselineOffset: 0, Embolden: 0.8, Blur: 3);

    /// <summary>The values in force: <see cref="Snapshot"/> while a snapshot is being painted, else <see cref="Screen"/>.</summary>
    public static TextTuning Current =>
        TokenBrushes.Space == TokenBrushes.PaintSpace.GenericRgb ? Snapshot : Screen;
}
