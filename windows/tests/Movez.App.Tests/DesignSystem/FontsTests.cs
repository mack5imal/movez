using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Tests.DesignSystem;

/// <summary>
/// Manrope as WPF resolves it. WPF cannot draw the variable font, so the build cuts five static
/// faces, and a broken pack reference falls back to another font without an error: each style is
/// checked for a real Manrope face at its own weight with no faked bold.
/// </summary>
public sealed class FontsTests
{
    [Fact]
    public void testEveryTextStyleResolvesToManrope() => Wpf.Run(() =>
    {
        Assert.Equal(42, MovezType.All.Count);
        foreach (var (name, style) in MovezType.All)
        {
            Assert.True(MovezFonts.Typeface(style).TryGetGlyphTypeface(out var face), $"{name} resolved no face");
            Assert.True(face.FamilyNames.Values.Any(family => family.Contains("Manrope", StringComparison.Ordinal)),
                $"{name} fell back to {string.Join(", ", face.FamilyNames.Values)}");
            Assert.Equal((int)style.Weight, face.Weight.ToOpenTypeWeight());
            Assert.Equal(StyleSimulations.None, face.StyleSimulations);
            Assert.True(MovezFonts.Resolve(style.Weight).Matches(style.Weight), name);
            // The face is set at the style's size: one line is the size times Manrope's line ratio.
            Assert.Equal(style.Size * MovezFonts.NaturalLineRatio, Formatted("0:42", style).Height, 2);
        }
    });

    [Fact]
    public void testWeightsAreDistinct() => Wpf.Run(() =>
    {
        var regular = new MovezTextStyle(40, MovezFontWeight.Regular);
        var bold = new MovezTextStyle(40, MovezFontWeight.Bold);
        Assert.True(MovezFonts.Resolve(regular.Weight).Matches(regular.Weight));
        Assert.True(MovezFonts.Resolve(bold.Weight).Matches(bold.Weight));
        var regularWidth = Formatted("March in place", regular).Width;
        var boldWidth = Formatted("March in place", bold).Width;
        Assert.True(boldWidth > regularWidth, "the weights are not being applied");
    });

    [Fact]
    public void testTrackingAndLineSpacingConvertFromEm() => Wpf.Run(() =>
    {
        // The handoff writes tracking in em; the app needs points.
        Assert.Equal(1.8, MovezType.EyebrowOverlay.Tracking, 3);
        Assert.Equal(-2.8, MovezType.OverlayName.Tracking, 3);
        Assert.Equal(-3.36, MovezType.DiscNumerals.Tracking, 3);
        // Line spacing is the gap between line boxes, so a 28 pt / 1.45 paragraph asks for
        // 40.6 pt of line box and the font already supplies most of it.
        var instruction = MovezType.Instruction;
        var naturalLineBox = instruction.Size * MovezFonts.NaturalLineRatio;
        Assert.Equal(28 * 1.45 - naturalLineBox, MovezFonts.LineSpacing(instruction), 3);
        Assert.True(MovezFonts.LineSpacing(instruction) > 0);
        Assert.True(MovezFonts.LineSpacing(instruction) < 28 * 0.45, "the font's own line box already covers part of it");
        Assert.Equal(0, MovezFonts.LineSpacing(MovezType.OverlayName), 3);
    });

    /// <summary>
    /// Spacing can only be added between lines, so a line height under the font's own line box
    /// would be set at the font's. A style asks for 1 or for at least that ratio, so that every
    /// line height written down is one that is drawn (UI-14, DECISIONS 83).
    /// </summary>
    [Fact]
    public void testEveryLineHeightIsOneOrAtLeastTheFontsNaturalRatio() => Wpf.Run(() =>
    {
        var natural = MovezFonts.NaturalLineRatio;
        Assert.InRange(natural, 1.2, 1.6);
        foreach (var (name, style) in MovezType.All)
        {
            if (style.LineHeight == 1)
            {
                continue;
            }
            Assert.True(style.LineHeight >= natural, $"{name} asks for {style.LineHeight}, tighter than Manrope's {natural}");
        }
    });

    private static FormattedText Formatted(string text, MovezTextStyle style) => new(
        text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MovezFonts.Typeface(style), style.Size, Brushes.Black,
        null, TextFormattingMode.Ideal, 1);
}
