using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Tests.App;

/// <summary>
/// The part of Swift's <c>LaunchStateTests</c> that needs the app's embedded font. The rest of the
/// class is the core's, in <c>Movez.Core.Tests.App.LaunchStateTests</c>.
/// </summary>
public sealed class LaunchStateTests
{
    // The font

    /// <summary>
    /// WPF has no registration step to report on: the embedded family either resolves to a real
    /// Manrope face or silently falls back, so the port asserts the face a 13 pt semibold line gets.
    /// </summary>
    [Fact]
    public void testTheFontRegistersAndResolvesToManrope() => Wpf.Run(() =>
    {
        Assert.NotEmpty(MovezFonts.Family.GetTypefaces());
        Assert.True(MovezFonts.Resolve(MovezFontWeight.Semibold).Found);
        Assert.True(MovezFonts.Typeface(new MovezTextStyle(13, MovezFontWeight.Semibold)).TryGetGlyphTypeface(out var face));
        Assert.Contains(MovezFonts.FamilyName, face.FamilyNames.Values);
        Assert.Equal(StyleSimulations.None, face.StyleSimulations);
    });
}
