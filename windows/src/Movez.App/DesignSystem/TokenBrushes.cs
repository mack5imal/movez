using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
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
    private static readonly Dictionary<MovezColor, SolidColorBrush> Cache = [];
    private static readonly object CacheLock = new();

    /// <summary>The WPF colour for a token, in sRGB, rounded to 8 bits a channel as any bitmap is.</summary>
    public static Color ColorOf(MovezColor color) => Color.FromArgb(
        Byte(color.Alpha), Byte(color.Red), Byte(color.Green), Byte(color.Blue));

    /// <summary>A frozen brush for a token colour, shared between every element that paints it.</summary>
    public static SolidColorBrush Brush(MovezColor color)
    {
        lock (CacheLock)
        {
            if (!Cache.TryGetValue(color, out var brush))
            {
                brush = new SolidColorBrush(ColorOf(color));
                brush.Freeze();
                Cache[color] = brush;
            }
            return brush;
        }
    }

    /// <summary>
    /// One of the handoff's shadows. A WPF blur radius is the CSS blur the handoff writes (twice
    /// SwiftUI's radius), and the shadow falls straight down by its offset.
    /// </summary>
    public static DropShadowEffect Shadow(MovezShadow shadow)
    {
        var effect = new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = shadow.CssBlur,
            ShadowDepth = shadow.OffsetY,
            Direction = 270,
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
