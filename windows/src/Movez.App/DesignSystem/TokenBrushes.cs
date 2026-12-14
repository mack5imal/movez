using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Movez.Core.Imaging;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// The tokens as WPF paints them: a frozen brush for every colour, a drop shadow for every shadow,
/// and a resource dictionary keyed by the tokens' Swift names.
/// </summary>
/// <remarks>
/// The values are never written here. Every brush is made from a <see cref="Tokens"/> value in
/// Movez.Core, which a test holds to <c>Tokens.swift</c>, so the two apps paint from one palette.
/// </remarks>
public static class TokenBrushes
{
    private static readonly Dictionary<(MovezColor, PaintSpace), SolidColorBrush> Cache = [];
    private static readonly object CacheLock = new();

    /// <summary>
    /// The colour space the tokens are painted in. The app paints sRGB, which is what the tokens
    /// are written in; a snapshot paints Generic RGB, the space the Mac's snapshots are stored in,
    /// for the duration of <see cref="Painting"/> (DECISIONS 101).
    /// </summary>
    public enum PaintSpace
    {
        Srgb,
        GenericRgb,
    }

    [ThreadStatic]
    private static PaintSpace space;

    /// <summary>The space tokens are being painted in on this thread.</summary>
    public static PaintSpace Space => space;

    /// <summary>Paints every token in <paramref name="paintSpace"/> on this thread until disposed.</summary>
    public static IDisposable Painting(PaintSpace paintSpace)
    {
        var previous = space;
        space = paintSpace;
        return new Restore(previous);
    }

    /// <summary>The WPF colour for a token, in the current space, rounded to 8 bits a channel as any bitmap is.</summary>
    public static Color ColorOf(MovezColor color)
    {
        if (space == PaintSpace.GenericRgb)
        {
            var (red, green, blue) = GenericRgb.FromSrgb(color.Red, color.Green, color.Blue);
            return Color.FromArgb(Byte(color.Alpha), Byte(red), Byte(green), Byte(blue));
        }
        return Color.FromArgb(Byte(color.Alpha), Byte(color.Red), Byte(color.Green), Byte(color.Blue));
    }

    /// <summary>A frozen brush for a token colour, shared between every element that paints it.</summary>
    public static SolidColorBrush Brush(MovezColor color)
    {
        lock (CacheLock)
        {
            if (!Cache.TryGetValue((color, space), out var brush))
            {
                brush = new SolidColorBrush(ColorOf(color));
                brush.Freeze();
                Cache[(color, space)] = brush;
            }
            return brush;
        }
    }

    private sealed class Restore(PaintSpace previous) : IDisposable
    {
        public void Dispose() => space = previous;
    }

    /// <summary>
    /// One of the handoff's shadows. A WPF blur radius is the CSS blur the handoff writes (twice
    /// SwiftUI's radius), and the shadow falls straight down by its offset.
    /// </summary>
    /// <remarks>
    /// The Mac's offscreen snapshots draw every SwiftUI shadow upwards: its renderer caches the view
    /// into a bitmap whose context is flipped relative to the screen, and the shadow's offset is not
    /// flipped with it, so a panel's shadow lies above the panel there and shows through its
    /// translucent fill darkest at the top. A snapshot, painted in Generic RGB, casts its shadows
    /// the same way so it can be held next to the Mac's (DECISIONS 104); on screen they fall down.
    /// </remarks>
    public static DropShadowEffect Shadow(MovezShadow shadow)
    {
        var effect = new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = shadow.CssBlur,
            ShadowDepth = shadow.OffsetY,
            Direction = Space == PaintSpace.GenericRgb ? 90 : 270,
            Opacity = shadow.Opacity,
            RenderingBias = RenderingBias.Quality,
        };
        effect.Freeze();
        return effect;
    }

    /// <summary>
    /// Every colour token as a brush, keyed by its Swift name ("accent", "Backdrop.lightBar"),
    /// and every number token keyed the same way ("Radius.panel", "Metric.panelWidth"). XAML
    /// written later can bind to these with the names the Mac source uses.
    /// </summary>
    public static ResourceDictionary Resources { get; } = BuildResources();

    private static ResourceDictionary BuildResources()
    {
        var dictionary = new ResourceDictionary();
        Add(dictionary, typeof(Tokens), "");
        foreach (var nested in typeof(Tokens).GetNestedTypes(BindingFlags.Public))
        {
            Add(dictionary, nested, nested.Name + ".");
        }
        return dictionary;
    }

    private static void Add(ResourceDictionary dictionary, Type type, string prefix)
    {
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var key = prefix + SwiftName(field.Name);
            switch (field.GetValue(null))
            {
                case MovezColor color:
                    dictionary[key] = Brush(color);
                    break;
                case double number:
                    dictionary[key] = number;
                    break;
                case MovezSize size:
                    dictionary[key] = new Size(size.Width, size.Height);
                    break;
                case MovezShadow shadow:
                    dictionary[key] = Shadow(shadow);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>"PanelBorder" back to Swift's "panelBorder".</summary>
    public static string SwiftName(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];

    private static byte Byte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.AwayFromZero);
}
