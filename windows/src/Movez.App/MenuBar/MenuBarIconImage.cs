using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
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
/// Like the Mac's template image it is drawn in one ink with everything said by alpha. The Mac's
/// menu bar recolours a template image for its own appearance; a Windows tray icon is a plain
/// bitmap, so the ink is chosen here from the taskbar's theme instead (DECISIONS 105): white on a
/// dark taskbar, dark on a light one. Every mode draws the same circle; modes differ by glyph
/// only, and the glyph comes from the mode's definition.
/// </remarks>
public static class MenuBarIconImage
{
    /// <summary>The icon carries only alpha in one ink, which the caller picks for the taskbar.</summary>
    public const bool IsTemplate = true;

    /// <summary>
    /// The pixel sizes the tray asks for: 16 at 100% scaling, 20 at 125%, 24 at 150% and 32 at
    /// 200%. Each is drawn from the vectors at that size rather than scaled from another, so the
    /// ring and glyph strokes stay crisp at every scale.
    /// </summary>
    public static readonly IReadOnlyList<int> TraySizes = [16, 20, 24, 32];

    /// <summary>The glyph's ink on a dark taskbar.</summary>
    public static readonly MovezColor DarkTaskbarInk = new(1, 1, 1);

    /// <summary>The glyph's ink on a light taskbar: the Mac template's own black.</summary>
    public static readonly MovezColor LightTaskbarInk = Tokens.TemplateInk;

    public static BitmapSource Image(MenuBarState state, double size = MenuBarIcon.PointSize, MovezColor? ink = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Image(state.Mode, state.ElapsedFraction, ModeGlyph.MenuBar(state.BreakMode.Definition()), size, ink);
    }

    /// <summary>The icon at one pixel a point, <paramref name="size"/> pixels square.</summary>
    public static BitmapSource Image(MenuBarMode mode, double fraction, ModeGlyph? glyph, double size = MenuBarIcon.PointSize,
        MovezColor? ink = null)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            Draw(context, mode, fraction, glyph, size, ink);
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

    /// <summary>The glyph's ink for a taskbar of the given theme.</summary>
    public static MovezColor Ink(TaskbarTheme theme) => theme == TaskbarTheme.Light ? LightTaskbarInk : DarkTaskbarInk;

    /// <summary>The tray icon for <paramref name="state"/> at one tray size, inked for the taskbar.</summary>
    public static System.Drawing.Icon TrayIcon(MenuBarState state, int pixels, TaskbarTheme theme)
    {
        ArgumentNullException.ThrowIfNull(state);
        using var stream = new MemoryStream(IconFile(Image(state, pixels, Ink(theme))));
        return new System.Drawing.Icon(stream);
    }

    /// <summary>The tray icon for <paramref name="state"/> at every size in <see cref="TraySizes"/>.</summary>
    public static IReadOnlyDictionary<int, System.Drawing.Icon> TrayIcons(MenuBarState state, TaskbarTheme theme) =>
        TraySizes.ToDictionary(pixels => pixels, pixels => TrayIcon(state, pixels, theme));

    /// <summary>
    /// A single-image .ico file holding <paramref name="bitmap"/> as a PNG, which every Windows
    /// version since Vista reads, so the icon keeps its alpha exactly as drawn.
    /// </summary>
    public static byte[] IconFile(BitmapSource bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var png = new MemoryStream();
        encoder.Save(png);
        var image = png.ToArray();

        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            // ICONDIR: reserved, type 1 (icon), one image.
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)1);
            // ICONDIRENTRY: a width or height of 256 is written as 0.
            writer.Write((byte)(bitmap.PixelWidth >= 256 ? 0 : bitmap.PixelWidth));
            writer.Write((byte)(bitmap.PixelHeight >= 256 ? 0 : bitmap.PixelHeight));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write((uint)image.Length);
            writer.Write((uint)(6 + 16));
            writer.Write(image);
        }
        return file.ToArray();
    }

    public static void Draw(DrawingContext context, MenuBarMode mode, double fraction, ModeGlyph? glyph, double size,
        MovezColor? ink = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var color = ink ?? Tokens.TemplateInk;
        var scale = size / MenuBarIcon.PointSize;
        var centre = new Point(size / 2, size / 2);
        var radius = MenuBarIcon.RingRadius * scale;
        var stroke = MenuBarIcon.RingStroke * scale;

        var ring = Pen(color.Opacity(color.Alpha * MenuBarIcon.RingAlpha(mode)), stroke);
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
                context.DrawGeometry(null, Pen(color, stroke), ArcGeometry.Make(centre, radius, 0, spent));
            }
        }

        if (glyph is null)
        {
            return;
        }
        var side = MenuBarIcon.GlyphSize * scale;
        var box = new Rect(centre.X - side / 2, centre.Y - side / 2, side, side);
        context.DrawGeometry(null, Pen(color.Opacity(color.Alpha * MenuBarIcon.GlyphAlpha(mode)), MenuBarIcon.GlyphStroke * scale),
            ModeGlyphGeometry.Path(glyph, box));
    }

    private static Pen Pen(MovezColor color, double width) => ModeGlyphGeometry.Pen(TokenBrushes.Brush(color), width);
}

/// <summary>Whether the taskbar the tray icon sits on is light or dark.</summary>
public enum TaskbarTheme
{
    Dark,
    Light,
}

/// <summary>Reads the taskbar's theme, which decides the tray icon's ink.</summary>
public static class TaskbarThemes
{
    /// <summary>Where Windows records whether the taskbar and Start use the light theme.</summary>
    public const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public const string SystemUsesLightTheme = "SystemUsesLightTheme";

    /// <summary>
    /// The theme for a <c>SystemUsesLightTheme</c> value: 1 is light, anything else, including a
    /// missing value, is dark, which is Windows' own default for the taskbar.
    /// </summary>
    public static TaskbarTheme FromValue(object? value) => value is int flag && flag == 1 ? TaskbarTheme.Light : TaskbarTheme.Dark;

    /// <summary>The current user's taskbar theme, read from HKCU.</summary>
    public static TaskbarTheme Current()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return FromValue(key?.GetValue(SystemUsesLightTheme));
    }
}

/// <summary>
/// The tray icon drawn as a vector at any size, for the snapshots: the Mac draws its template image
/// with <c>.renderingMode(.template)</c> in an ink, at the screen's scale, so it is never a 1x bitmap
/// scaled up.
/// </summary>
public sealed class MenuBarIconView : FrameworkElement
{
    public MenuBarIconView(MenuBarMode mode, double fraction, ModeGlyph? glyph, double size, MovezColor ink)
    {
        Mode = mode;
        Fraction = fraction;
        Glyph = glyph;
        Size = size;
        Ink = ink;
        Width = size;
        Height = size;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    public MenuBarIconView(MenuBarState state, MovezColor ink, double size = MenuBarIcon.PointSize)
        : this(Checked(state).Mode, state.ElapsedFraction, ModeGlyph.MenuBar(state.BreakMode.Definition()), size, ink)
    {
    }

    public MenuBarMode Mode { get; }

    public double Fraction { get; }

    public ModeGlyph? Glyph { get; }

    public double Size { get; }

    public MovezColor Ink { get; }

    private static MenuBarState Checked(MenuBarState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state;
    }

    protected override void OnRender(DrawingContext drawingContext) =>
        MenuBarIconImage.Draw(drawingContext, Mode, Fraction, Glyph, Size, Ink);
}
