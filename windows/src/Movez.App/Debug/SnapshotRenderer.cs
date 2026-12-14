using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Movez.App.DesignSystem;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Imaging;

namespace Movez.App.Debug;

/// <summary>
/// Renders a surface's WPF view to a PNG without ever showing it to anyone: the port of Swift's
/// <c>SnapshotRenderer</c>, and the way each Windows screen is produced to be held next to its Mac
/// twin.
/// </summary>
/// <remarks>
/// A surface is drawn from the core's frozen fixtures at the Mac's scale: 192 DPI, so its pixel
/// size is its point size times two, exactly the Mac snapshot's. Nothing in the design system
/// animates, so the first frame is the picture. Text is laid out in Ideal mode with grayscale
/// antialiasing, since macOS has no subpixel antialiasing, and layout rounding is on so edges
/// land on whole points as they do in SwiftUI. Surfaces whose views are not built yet are skipped
/// with a line saying so; they arrive with the overlay, panel, tray and Settings phases.
/// </remarks>
public static class SnapshotRenderer
{
    /// <summary>Snapshots are written at 2× so text can actually be read in the PNG.</summary>
    public const double Scale = 2;

    /// <summary>The surface drawn from its family's fixtures, or null when its view is not built yet.</summary>
    public static FrameworkElement? FixtureView(SnapshotSurface surface) => surface.Family() switch
    {
        SnapshotFamily.Gallery => Gallery.Build(new GalleryInputs()),
        SnapshotFamily.Overlay or SnapshotFamily.StrengthOverlay => OverlaySnapshot.For(surface),
        SnapshotFamily.Panel or SnapshotFamily.Micro or SnapshotFamily.StrengthPanel => PanelSnapshotView.For(surface),
        SnapshotFamily.Menu => MenuSnapshotView.For(surface),
        SnapshotFamily.ModeSheet => ModeSheetSnapshot.For(surface),
        SnapshotFamily.Settings => SettingsSnapshot.For(surface),
        SnapshotFamily.Notice => SettingsSnapshot.Notice(surface),
        _ => null,
    };

    /// <summary>The whole canvas for a surface: its backdrop with the view on it, laid out at its size.</summary>
    public static FrameworkElement? Canvas(SnapshotSurface surface)
    {
        if (FixtureView(surface) is not { } view)
        {
            return null;
        }
        var size = surface.Size();
        var root = new Grid
        {
            Width = size.Width,
            Height = size.Height,
            Background = TokenBrushes.Brush(Movez.Core.UI.DesignSystem.Tokens.PanelSolid),
            UseLayoutRounding = true,
            SnapsToDevicePixels = false,
        };
        // An element outside any window reports 96 DPI, so layout rounding would snap every edge
        // to a whole point and text would be shaped for 1x. The root is told it is at the
        // snapshot's scale, so edges land on whole pixels (half points) as SwiftUI's do at 2x.
        VisualTreeHelper.SetRootDpi(root, new DpiScale(Scale, Scale));
        TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(root, TextRenderingMode.Grayscale);
        RenderOptions.SetBitmapScalingMode(root, BitmapScalingMode.HighQuality);
        root.Children.Add(view);
        root.Measure(new Size(size.Width, size.Height));
        root.Arrange(new Rect(0, 0, size.Width, size.Height));
        root.UpdateLayout();
        return root;
    }

    /// <summary>Renders one surface to a bitmap, or null when its view is not built yet.</summary>
    /// <remarks>
    /// The surface is built and drawn with its tokens in Generic RGB, the space the Mac's snapshots
    /// are stored in, so translucent colours blend as they do there and the pixels come out as the
    /// Mac's bytes rather than as the same colours encoded differently (DECISIONS 101).
    /// </remarks>
    public static BitmapSource? Render(SnapshotSurface surface)
    {
        using var painting = TokenBrushes.Painting(TokenBrushes.PaintSpace.GenericRgb);
        if (Canvas(surface) is not { } root)
        {
            return null;
        }
        var size = surface.Size();
        var bitmap = new RenderTargetBitmap(
            (int)Math.Round(size.Width * Scale),
            (int)Math.Round(size.Height * Scale),
            96 * Scale,
            96 * Scale,
            PixelFormats.Pbgra32);
        bitmap.Render(root);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// Writes a bitmap as a PNG, making its folder first. The core's encoder writes it untagged:
    /// WPF's would label Generic RGB pixels as sRGB, and the comparison reads the bytes either way.
    /// </summary>
    public static void WritePng(BitmapSource bitmap, string path)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }
        var straight = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var width = straight.PixelWidth;
        var height = straight.PixelHeight;
        var pixels = new byte[width * height * 4];
        straight.CopyPixels(pixels, width * 4, 0);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        }
        Png.Write(path, new RgbaImage(width, height, pixels));
    }

    /// <summary>
    /// The <c>--snapshot</c> entry point: <c>list</c> prints the surface names in the Mac's order,
    /// <c>all</c> renders every built surface into a folder, and a name renders one surface to a
    /// folder or a <c>.png</c> path. It returns the process exit code: 0, or 2 for an unknown
    /// surface or a failed render, as the Mac's does.
    /// </summary>
    /// <remarks>The lines written here are the output of a command-line tool, not logging.</remarks>
    public static int RunCli(string name, string? outPath, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (name == "list")
        {
            foreach (var surface in SnapshotSurfaceExtensions.AllCases)
            {
                output.WriteLine(surface.RawValue());
            }
            output.Flush();
            return 0;
        }

        var destination = outPath ?? Path.Combine("build", "snapshots");
        try
        {
            if (name == "all")
            {
                var rendered = 0;
                foreach (var surface in SnapshotSurfaceExtensions.AllCases)
                {
                    if (RenderTo(surface, Path.Combine(destination, surface.RawValue() + ".png"), output))
                    {
                        rendered++;
                    }
                }
                output.WriteLine($"rendered {rendered} of {SnapshotSurfaceExtensions.AllCases.Count} surfaces");
            }
            else
            {
                if (SnapshotSurfaceExtensions.From(name) is not { } surface)
                {
                    var known = string.Join(", ", SnapshotSurfaceExtensions.AllCases.Select(known => known.RawValue()));
                    error.WriteLine($"Unknown surface \"{name}\". Known surfaces: {known}");
                    return 2;
                }
                var target = destination.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                    ? destination
                    : Path.Combine(destination, surface.RawValue() + ".png");
                RenderTo(surface, target, output);
            }
            output.Flush();
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error.WriteLine($"Could not render the surface: {exception.Message}");
            return 2;
        }
    }

    private static bool RenderTo(SnapshotSurface surface, string path, TextWriter output)
    {
        if (Render(surface) is not { } bitmap)
        {
            output.WriteLine($"skipped {surface.RawValue()}: its view is not built yet");
            return false;
        }
        WritePng(bitmap, path);
        output.WriteLine(Path.GetFullPath(path));
        return true;
    }
}
