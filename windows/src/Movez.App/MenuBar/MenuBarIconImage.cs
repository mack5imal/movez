using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Movez.App.DesignSystem;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.App.MenuBar;

/// <summary>
/// The tray icon's drawing: an 18 pt circle with the current mode's glyph inside, whose spent arc
/// in a sitting bout is the fraction of the bout already gone. The port of the drawing half of
/// Swift's <c>MenuBarIcon</c>; the numbers it paints with are the core's
/// <see cref="Movez.Core.UI.MenuBar.MenuBarIcon"/>.
/// </summary>
/// <remarks>
/// Like the Mac's template image it is drawn in one ink, <see cref="Tokens.TemplateInk"/>, with
/// everything said by alpha, so whoever shows it can recolour it for a light or dark taskbar.
/// Every mode draws the same circle; modes differ by glyph only, and the glyph comes from the
/// mode's definition.
/// </remarks>
public static class MenuBarIconImage
{
    /// <summary>The icon carries only alpha in one ink, for the shell to tint.</summary>
    public const bool IsTemplate = true;

    public static BitmapSource Image(MenuBarState state, double size = MenuBarIcon.PointSize)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Image(state.Mode, state.ElapsedFraction, ModeGlyph.MenuBar(state.BreakMode.Definition()), size);
    }

    /// <summary>The icon at one pixel a point, <paramref name="size"/> pixels square.</summary>
    public static BitmapSource Image(MenuBarMode mode, double fraction, ModeGlyph? glyph, double size = MenuBarIcon.PointSize)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            Draw(context, mode, fraction, glyph, size);
        }
        var pixels = (int)Math.Round(size);
        var bitmap = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The icon for the fallback mode's glyph, as Swift's default argument draws it.</summary>
    public static BitmapSource Image(MenuBarMode mode, double fraction, double size = MenuBarIcon.PointSize) =>
        Image(mode, fraction, ModeGlyph.MenuBar(BreakModeExtensions.Fallback.Definition()), size);

    public static void Draw(DrawingContext context, MenuBarMode mode, double fraction, ModeGlyph? glyph, double size)
    {
        ArgumentNullException.ThrowIfNull(context);
        var scale = size / MenuBarIcon.PointSize;
        var centre = new Point(size / 2, size / 2);
        var radius = MenuBarIcon.RingRadius * scale;
        var stroke = MenuBarIcon.RingStroke * scale;

        var ring = Pen(Tokens.TemplateInk.Opacity(MenuBarIcon.RingAlpha(mode)), stroke);
        if (MenuBarIcon.DashPattern(mode, size) is { } dashes)
        {
            // WPF measures dashes in line widths; Core Graphics in points.
            ring.DashStyle = new DashStyle(dashes.Select(length => length / stroke), 0);
            ring.DashCap = PenLineCap.Round;
        }
        context.DrawEllipse(null, ring, centre, radius, radius);

        if (MenuBarIcon.ShowsProgress(mode))
        {
            var spent = MenuBarIcon.SpentFraction(fraction);
            if (spent > 0)
            {
                context.DrawGeometry(null, Pen(Tokens.TemplateInk, stroke), ArcGeometry.Make(centre, radius, 0, spent));
            }
        }

        if (glyph is null)
        {
            return;
        }
        var side = MenuBarIcon.GlyphSize * scale;
        var box = new Rect(centre.X - side / 2, centre.Y - side / 2, side, side);
        context.DrawGeometry(null, Pen(Tokens.TemplateInk.Opacity(MenuBarIcon.GlyphAlpha(mode)), MenuBarIcon.GlyphStroke * scale),
            ModeGlyphGeometry.Path(glyph, box));
    }

    private static Pen Pen(MovezColor color, double width) => ModeGlyphGeometry.Pen(TokenBrushes.Brush(color), width);
}
