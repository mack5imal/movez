using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// The accent disc with a draining ring: the overlay's Next button, the heads-up panel's countdown
/// and the tray dropdown's status glyph. It paints what the core <see cref="TimerDisc"/> works out.
/// </summary>
public sealed class TimerDiscView : Grid
{
    public TimerDiscView(TimerDisc disc, Action? action = null)
    {
        ArgumentNullException.ThrowIfNull(disc);
        Disc = disc;
        Action = action;
        Width = disc.Size;
        Height = disc.Size;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;

        Children.Add(DiscBackground(disc));
        if (disc.HasRing)
        {
            Children.Add(new DiscRing(disc));
        }
        if (Labels(disc) is { } labels)
        {
            Children.Add(labels);
        }
        AutomationProperties.SetName(this, disc.Spoken);
        if (action is not null)
        {
            MouseLeftButtonUp += (_, _) => action();
        }
    }

    public TimerDisc Disc { get; }

    public Action? Action { get; }

    private static UIElement DiscBackground(TimerDisc disc)
    {
        switch (disc.DrawnMode)
        {
            case TimerDiscMode.Dashed:
                return new StrokeBorderCircle(Tokens.Text3, Tokens.Metric.PanelRingStroke, dash: 4);
            case TimerDiscMode.Empty:
                return new StrokeBorderCircle(Tokens.EmptyRing, Tokens.Metric.PanelRingStroke);
            case TimerDiscMode.LeadIn:
                var hollow = new Grid { Effect = TokenBrushes.Shadow(disc.Shadow) };
                hollow.Children.Add(new Ellipse { Fill = TokenBrushes.Brush(Tokens.PanelSolid) });
                hollow.Children.Add(new StrokeBorderCircle(Tokens.SecondaryBorder, disc.LeadInBorder));
                return hollow;
            default:
                return new Ellipse { Fill = TokenBrushes.Brush(Tokens.Accent), Effect = TokenBrushes.Shadow(disc.Shadow) };
        }
    }

    private static FrameworkElement? Labels(TimerDisc disc)
    {
        switch (disc.DrawnMode)
        {
            case TimerDiscMode.Empty:
                return null;
            case TimerDiscMode.Dashed:
                return Centred(new MovezText("‖", MovezType.MenuDisc, Tokens.Text3));
            default:
                var numerals = new MovezText(disc.Numerals, disc.ResolvedNumeralStyle, disc.NumeralColour, TextAlignment.Center);
                var stack = disc.ShowsLabel
                    ? StackView.V(disc.LabelSpacing, StackAlignment.Center, numerals,
                        new MovezText(disc.Label!, disc.LabelStyle, disc.LabelColour, TextAlignment.Center))
                    : StackView.V(0, StackAlignment.Center, numerals);
                return Centred(stack);
        }
    }

    private static FrameworkElement Centred(FrameworkElement element)
    {
        element.HorizontalAlignment = HorizontalAlignment.Center;
        element.VerticalAlignment = VerticalAlignment.Center;
        return element;
    }
}

/// <summary>A circle stroked inside its bounds, as SwiftUI's <c>strokeBorder</c> draws one, optionally dashed.</summary>
internal sealed class StrokeBorderCircle(MovezColor color, double lineWidth, double dash = 0) : FrameworkElement
{
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var radius = Math.Min(ActualWidth, ActualHeight) / 2 - lineWidth / 2;
        if (radius <= 0)
        {
            return;
        }
        var pen = new Pen(TokenBrushes.Brush(color), lineWidth);
        if (dash > 0)
        {
            // WPF measures dashes in line widths; the design writes them in points.
            pen.DashStyle = new DashStyle([dash / lineWidth, dash / lineWidth], 0);
            pen.DashCap = PenLineCap.Flat;
        }
        drawingContext.DrawEllipse(null, pen, new Point(ActualWidth / 2, ActualHeight / 2), radius, radius);
    }
}

/// <summary>
/// The ring's track and fill, from twelve o'clock clockwise, stroked with round caps on a circle
/// inset by the disc's ring inset.
/// </summary>
internal sealed class DiscRing(TimerDisc disc) : FrameworkElement
{
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var inset = disc.RingInset;
        var radius = disc.Size / 2 - inset;
        if (radius <= 0)
        {
            return;
        }
        var centre = new Point(disc.Size / 2, disc.Size / 2);
        var (track, fill) = disc.RingColours;
        var (start, span) = disc.Arc;
        DrawArc(drawingContext, centre, radius, start, span, track);
        DrawArc(drawingContext, centre, radius, start, disc.FilledSpan, fill);
    }

    private void DrawArc(DrawingContext context, Point centre, double radius, double start, double span, MovezColor color)
    {
        if (span <= 0)
        {
            return;
        }
        var pen = new Pen(TokenBrushes.Brush(color), disc.RingWidth)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        context.DrawGeometry(null, pen, ArcGeometry.Make(centre, radius, start, span));
    }
}

/// <summary>Arcs measured in fractions of a turn from twelve o'clock, clockwise, as every ring in Movez drains.</summary>
public static class ArcGeometry
{
    public static Geometry Make(Point centre, double radius, double start, double span)
    {
        if (span >= 1)
        {
            var circle = new EllipseGeometry(centre, radius, radius);
            circle.Freeze();
            return circle;
        }
        Point At(double turn)
        {
            var angle = 2 * Math.PI * turn - Math.PI / 2;
            return new Point(centre.X + radius * Math.Cos(angle), centre.Y + radius * Math.Sin(angle));
        }
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(At(start), false, false);
            context.ArcTo(At(start + span), new Size(radius, radius), 0, span > 0.5, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }
}
