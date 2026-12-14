using System.Windows;
using System.Windows.Media;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// Manrope, resolved the one way every surface uses. The port of Swift's <c>MovezFont</c>.
/// </summary>
/// <remarks>
/// WPF cannot draw a variable font, so the build cuts five static instances (400 to 800) from the
/// Mac's <c>Manrope[wght].ttf</c> and embeds them as resources under <c>Fonts/</c>. They share the
/// typographic family name "Manrope", so one <see cref="FontFamily"/> holds all five and a
/// <see cref="FontWeight"/> picks the face. A bad pack reference would silently fall back to
/// another font, which is why <see cref="Resolve"/> exists and the font check runs it for every
/// style from the published exe. The base names the assembly explicitly
/// (<c>/Movez;component/</c>) rather than relying on the entry assembly, so the same reference
/// resolves in the exe and in the test host.
/// </remarks>
public static class MovezFonts
{
    public const string FamilyName = "Manrope";

    /// <summary>Where the resource fonts live, relative to <see cref="BaseUri"/>.</summary>
    public const string Location = "./Fonts/#" + FamilyName;

    private static readonly Lazy<FontFamily> LazyFamily = new(() =>
    {
        // The pack scheme and the application's resource package are registered by Application's
        // static constructor; touching Application.Current runs it even where no Application has
        // been made, such as a test host.
        _ = Application.Current;
        return new FontFamily(BaseUri, Location);
    });

    public static Uri BaseUri { get; } = new("pack://application:,,,/Movez;component/", UriKind.Absolute);

    /// <summary>The one Manrope family. Built once and shared, since embedded fonts are not free to load.</summary>
    public static FontFamily Family => LazyFamily.Value;

    public static FontWeight Weight(MovezFontWeight weight) => FontWeight.FromOpenTypeWeight((int)weight);

    public static Typeface Typeface(MovezFontWeight weight) =>
        new(Family, FontStyles.Normal, Weight(weight), FontStretches.Normal);

    public static Typeface Typeface(MovezTextStyle style) => Typeface(style.Weight);

    /// <summary>Manrope's own line box as a multiple of the font size: what a line height of 1 sets.</summary>
    public static double NaturalLineRatio => Family.LineSpacing;

    /// <summary>Manrope's ascent (hhea, 2132 of 2000 units) as a multiple of the font size.</summary>
    public static double AscentRatio => Family.Baseline;

    /// <summary>
    /// The distance from a line's top to its baseline, in points. Core Text rounds the ascent and
    /// the descent to whole points when it sets a line, so a 12 pt line is 13 + 4 = 17 pt tall with
    /// its baseline at 13 pt, not 16.39 with it at 12.79; the Mac's snapshots measure exactly that.
    /// </summary>
    public static double LineAscent(MovezTextStyle style)
    {
        var ascent = style.Size * AscentRatio;
        return TextTuning.Current.RoundedLines ? Math.Round(ascent, MidpointRounding.AwayFromZero) : ascent;
    }

    /// <summary>The font's own line box for a style, in points: rounded ascent plus rounded descent.</summary>
    public static double NaturalBox(MovezTextStyle style)
    {
        if (!TextTuning.Current.RoundedLines)
        {
            return style.Size * NaturalLineRatio;
        }
        var descent = style.Size * (NaturalLineRatio - AscentRatio);
        return LineAscent(style) + Math.Round(descent, MidpointRounding.AwayFromZero);
    }

    /// <summary>The distance from one line's top to the next's, in points.</summary>
    /// <remarks>
    /// The handoff writes line height as a multiple of the size, and a style asks for 1 (the font's
    /// natural line) or for at least that ratio (DECISIONS 83); the extra is the line spacing
    /// SwiftUI adds between lines, so the line box is never tighter than the font's own.
    /// </remarks>
    public static double LineBox(MovezTextStyle style) => NaturalBox(style) + LineSpacing(style);

    /// <summary>
    /// The gap a style adds between line boxes: Swift's <c>lineSpacing</c>, which subtracts the
    /// font's unrounded line box (<c>ascender - descender + leading</c>) from the asked-for height,
    /// so a 28 pt / 1.45 paragraph actually sets at about 1.45.
    /// </summary>
    public static double LineSpacing(MovezTextStyle style) =>
        style.LineHeight > 1 ? Math.Max(0, style.Size * style.LineHeight - style.Size * NaturalLineRatio) : 0;

    /// <summary>What a style's face actually resolved to.</summary>
    /// <param name="Found">Whether WPF found any face at all for the request.</param>
    /// <param name="FamilyNames">The resolved face's family names, joined.</param>
    /// <param name="ResolvedWeight">The resolved face's own weight class.</param>
    /// <param name="Simulations">Any bold or oblique WPF faked on top of the face.</param>
    public sealed record Resolution(bool Found, string FamilyNames, int ResolvedWeight, StyleSimulations Simulations)
    {
        /// <summary>True when the face is a real Manrope at the requested weight with nothing faked.</summary>
        public bool Matches(MovezFontWeight requested) =>
            Found
            && FamilyNames.Contains(FamilyName, StringComparison.Ordinal)
            && ResolvedWeight == (int)requested
            && Simulations == StyleSimulations.None;
    }

    /// <summary>Resolves the face a weight is drawn with, the way the text renderer will.</summary>
    public static Resolution Resolve(MovezFontWeight weight)
    {
        if (!Typeface(weight).TryGetGlyphTypeface(out var glyphTypeface))
        {
            return new Resolution(false, "", 0, StyleSimulations.None);
        }
        var names = string.Join(" / ", glyphTypeface.FamilyNames.Values.Distinct(StringComparer.Ordinal));
        return new Resolution(true, names, glyphTypeface.Weight.ToOpenTypeWeight(), glyphTypeface.StyleSimulations);
    }
}
