using System.Windows;
using System.Windows.Media.Imaging;
using Movez.App.DesignSystem;
using Movez.App.MenuBar;
using Movez.App.Panels;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.App.Tests.DesignSystem;

/// <summary>
/// The parts of the mode design system that draw: the tray icon's pixels, a rendered badge, the
/// dose faces and the one accent every mode wears. The rules that need no drawing are the core's
/// <c>ModeDesignSystemTests</c>.
/// </summary>
public sealed class ModeDesignSystemTests
{
    /// <summary>A mode that exists only here, as the Mac test's is: its definition is not in the standard table.</summary>
    private static readonly ModeDefinition Hundreds = new()
    {
        Id = "hundreds-test",
        DisplayName = "100s",
        EyebrowWord = "100s",
        BadgeGlyph = "mode.hundreds",
        MenuBarGlyph = "mode.pt",
        SettingsGroup = new ModeSettingsGroup("hundreds-test", "100s"),
        IsSetUp = null,
    };

    [Fact]
    public void testTheMenuBarIconDrawsTheGlyphOfTheModeInTheState() => Wpf.Run(() =>
    {
        var movement = new MenuBarState { ElapsedFraction = 0.42, BreakMode = BreakMode.Movement };
        var strength = new MenuBarState { ElapsedFraction = 0.42, BreakMode = BreakMode.Strength };

        var movementPixels = Pixels(MenuBarIconImage.Image(movement));
        var strengthPixels = Pixels(MenuBarIconImage.Image(strength));
        Assert.False(movementPixels.SequenceEqual(strengthPixels), "modes differ by glyph");
    });

    [Fact]
    public void testAThirdTestOnlyDefinitionRendersABadge() => Wpf.Run(() =>
    {
        Assert.Null(ModeDefinitionTable.Standard.Definition(Hundreds.Id));

        var overlay = new ModeBadge(Hundreds, ModeBadge.BadgeSize.Overlay, ModeBadge.Label.BreakEyebrow);
        Assert.Equal("100s BREAK", overlay.Text);
        Assert.False(overlay.ResolvedStyle.Uppercase, "the eyebrow keeps 100s' lowercase s");
        var panel = new ModeBadge(Hundreds, ModeBadge.BadgeSize.Panel, ModeBadge.Label.MicroBreakEyebrow);
        Assert.Equal("100s MICRO-BREAK", panel.Text);
        Assert.NotNull(overlay.Glyph);

        var view = new ModeBadgeView(overlay);
        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        view.Arrange(new Rect(view.DesiredSize));
        Assert.True(view.DesiredSize.Width > ModeBadge.GlyphSize(ModeBadge.BadgeSize.Overlay));
        Assert.True(view.DesiredSize.Height >= ModeBadge.GlyphSize(ModeBadge.BadgeSize.Overlay));
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.DesiredSize.Width), (int)Math.Ceiling(view.DesiredSize.Height), 96, 96,
            System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(view);
        Assert.Contains(Pixels(bitmap).Where((_, index) => index % 4 == 3), alpha => alpha > 0);
    });

    [Fact]
    public void testTheSittingIconDrawsTheSpentArcAtFullStrengthOverTheTrack() => Wpf.Run(() =>
    {
        // Drawn ten times over so a pixel sits squarely on the stroke: ring r 80, stroke 16.
        var image = MenuBarIconImage.Image(MenuBarMode.Sitting, 0.42, size: 180);
        Assert.Equal(1, Alpha(image, 95, 10), 0.05);
        Assert.Equal(0.35, Alpha(image, 10, 90), 0.05);

        var offHours = MenuBarIconImage.Image(MenuBarMode.OffHours, 0.42, size: 180);
        Assert.Equal(0.55, Alpha(offHours, 95, 10), 0.05);
        // The middle of the wave is the glyph's centre.
        Assert.Equal(0.55, Alpha(offHours, 90, 90), 0.05);
        Assert.Equal(1, Alpha(image, 90, 90), 0.05);
    });

    [Fact]
    public void testTheDoseStylesAreBoldAtTheirSizes() => Wpf.Run(() =>
    {
        Assert.Equal(28, MovezType.Dose.Size);
        Assert.Equal(MovezFontWeight.Bold, MovezType.Dose.Weight);
        Assert.Equal(20, MovezType.PanelDose.Size);
        Assert.Equal(MovezFontWeight.Bold, MovezType.PanelDose.Weight);
        Assert.True(MovezFonts.Resolve(MovezType.Dose.Weight).Matches(MovezFontWeight.Bold));
        Assert.True(MovezFonts.Resolve(MovezType.PanelDose.Weight).Matches(MovezFontWeight.Bold));
    });

    /// <summary>
    /// Modes tell themselves apart by glyph and word, so every accent element wears the same
    /// accent whichever mode it shows, and the tray icon is drawn in one template ink for the shell
    /// to tint.
    /// </summary>
    [Fact]
    public void testTheAccentIsTheSameInEveryMode() => Wpf.Run(() =>
    {
        foreach (var mode in BreakModeExtensions.AllCases)
        {
            var badge = new ModeBadge(mode.Definition());
            Assert.Equal(Tokens.Accent, badge.TextColor);
            Assert.Equal(Tokens.Accent, badge.GlyphColor);
            Assert.Equal(Tokens.Accent, new ModeGlyphView(ModeGlyph.Badge(mode.Definition()), 12).Color);
            Assert.True(MenuBarIconImage.IsTemplate);
            var pixels = Pixels(MenuBarIconImage.Image(new MenuBarState { BreakMode = mode }));
            // Premultiplied BGRA: a template image's colour channels are all zero.
            Assert.All(pixels.Where((_, index) => index % 4 != 3), channel => Assert.Equal(0, channel));
        }
        Assert.Equal(Tokens.Accent, PanelHeader.DoseColor);
    });

    private static byte[] Pixels(BitmapSource image)
    {
        var stride = image.PixelWidth * 4;
        var pixels = new byte[stride * image.PixelHeight];
        image.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    /// <summary>The alpha of one pixel, counted from the top-left, with the image drawn at one pixel a point.</summary>
    private static double Alpha(BitmapSource image, int column, int row) =>
        Pixels(image)[row * image.PixelWidth * 4 + column * 4 + 3] / 255.0;
}
