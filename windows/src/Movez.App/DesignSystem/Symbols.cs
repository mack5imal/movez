using System.Windows;
using System.Windows.Media;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// The SF Symbols the Mac draws, which exist only on Apple platforms. Each is redrawn here as a
/// stroked vector at the proportions SF Symbols gives it, so it reads the same at the sizes the
/// app uses (DECISIONS 100).
/// </summary>
public enum Symbol
{
    /// <summary>"chevron.up.chevron.down": the select field's indicator, 9 pt semibold.</summary>
    ChevronUpChevronDown,

    /// <summary>"chevron.right": the dropdown row's "more behind it" and the closed debug disclosure, 8–9 pt semibold.</summary>
    ChevronRight,

    /// <summary>"chevron.down": the open debug disclosure, 8 pt semibold.</summary>
    ChevronDown,

    /// <summary>"plus": the custom-length stepper's "Longer", 10 pt bold.</summary>
    Plus,

    /// <summary>"minus": the custom-length stepper's "Shorter", 10 pt bold.</summary>
    Minus,

    /// <summary>"magnifyingglass": the library search field, 11 pt semibold.</summary>
    MagnifyingGlass,

    /// <summary>"xmark": removing a fullscreen exception, 10 pt bold.</summary>
    XMark,
}

/// <summary>The symbols' outlines and sizes.</summary>
public static class Symbols
{
    /// <summary>
    /// The box a symbol occupies at a point size, as a fraction of that size. These are SF
    /// Symbols' own proportions for the regular scale: a chevron is about a third of an em across
    /// and two thirds tall.
    /// </summary>
    public static Size Box(Symbol symbol, double pointSize) => symbol switch
    {
        Symbol.ChevronUpChevronDown => new Size(0.52 * pointSize, 0.98 * pointSize),
        Symbol.ChevronRight => new Size(0.38 * pointSize, 0.66 * pointSize),
        Symbol.ChevronDown => new Size(0.66 * pointSize, 0.38 * pointSize),
        Symbol.Plus or Symbol.Minus => new Size(0.72 * pointSize, 0.72 * pointSize),
        Symbol.MagnifyingGlass => new Size(0.82 * pointSize, 0.82 * pointSize),
        _ => new Size(0.6 * pointSize, 0.6 * pointSize),
    };

    /// <summary>SF Symbols thicken with the weight they are set in, as text does.</summary>
    public static double Stroke(double pointSize, MovezFontWeight weight) => pointSize * weight switch
    {
        MovezFontWeight.Bold or MovezFontWeight.Heavy => 0.15,
        MovezFontWeight.Semibold => 0.13,
        _ => 0.10,
    };

    /// <summary>The symbol's centre line in a box of <paramref name="size"/>, to be stroked with round caps.</summary>
    public static Geometry Outline(Symbol symbol, Size size)
    {
        var w = size.Width;
        var h = size.Height;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            void Polyline(params Point[] points)
            {
                context.BeginFigure(points[0], false, false);
                foreach (var point in points.Skip(1))
                {
                    context.LineTo(point, true, true);
                }
            }

            switch (symbol)
            {
                case Symbol.ChevronUpChevronDown:
                    Polyline(new Point(0, h * 0.36), new Point(w / 2, 0), new Point(w, h * 0.36));
                    Polyline(new Point(0, h * 0.64), new Point(w / 2, h), new Point(w, h * 0.64));
                    break;
                case Symbol.ChevronRight:
                    Polyline(new Point(0, 0), new Point(w, h / 2), new Point(0, h));
                    break;
                case Symbol.ChevronDown:
                    Polyline(new Point(0, 0), new Point(w / 2, h), new Point(w, 0));
                    break;
                case Symbol.Plus:
                    Polyline(new Point(0, h / 2), new Point(w, h / 2));
                    Polyline(new Point(w / 2, 0), new Point(w / 2, h));
                    break;
                case Symbol.Minus:
                    Polyline(new Point(0, h / 2), new Point(w, h / 2));
                    break;
                case Symbol.MagnifyingGlass:
                    // A lens two thirds of the box, and a handle out to the bottom-right corner.
                    var radius = w * 0.34;
                    var centre = new Point(radius, radius);
                    context.BeginFigure(new Point(centre.X + radius, centre.Y), false, true);
                    context.ArcTo(new Point(centre.X - radius, centre.Y), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, true);
                    context.ArcTo(new Point(centre.X + radius, centre.Y), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, true);
                    var rim = radius * Math.Sqrt(0.5);
                    Polyline(new Point(centre.X + rim, centre.Y + rim), new Point(w, h));
                    break;
                default:
                    Polyline(new Point(0, 0), new Point(w, h));
                    Polyline(new Point(w, 0), new Point(0, h));
                    break;
            }
        }
        geometry.Freeze();
        return geometry;
    }
}

/// <summary>A redrawn SF Symbol, set like text at a point size and weight, in one colour.</summary>
public sealed class SymbolView : FrameworkElement
{
    public SymbolView(Symbol symbol, double pointSize, MovezFontWeight weight, MovezColor color)
    {
        Symbol = symbol;
        PointSize = pointSize;
        Weight = weight;
        Color = color;
        var box = Symbols.Box(symbol, pointSize);
        var stroke = Symbols.Stroke(pointSize, weight);
        Width = box.Width + stroke;
        Height = box.Height + stroke;
    }

    public Symbol Symbol { get; }

    public double PointSize { get; }

    public MovezFontWeight Weight { get; }

    public MovezColor Color { get; }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var stroke = Symbols.Stroke(PointSize, Weight);
        var pen = new Pen(TokenBrushes.Brush(Color), stroke)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        drawingContext.PushTransform(new TranslateTransform(stroke / 2, stroke / 2));
        drawingContext.DrawGeometry(null, pen, Symbols.Outline(Symbol, Symbols.Box(Symbol, PointSize)));
        drawingContext.Pop();
    }
}
