using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.Core.Strength;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// The rep meter: a 64×264 pill that fills from the bottom with each rep, with the rep counter
/// under it. It is handed a pacer state and knows nothing about strength, the library or the
/// clock; the core <see cref="RepMeter"/> decides its look.
/// </summary>
public sealed class RepMeterView : StackView
{
    /// <summary>From the meter to the counter.</summary>
    private const double CounterGap = 18;

    public RepMeterView(RepMeter meter)
        : base(Orientation.Vertical, CounterGap, StackAlignment.Center, Parts(meter))
    {
        Meter = meter;
        Width = Tokens.Metric.RepMeterColumn;
        HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(this, meter.Announcement);
    }

    public RepMeter Meter { get; }

    private static UIElement[] Parts(RepMeter meter)
    {
        ArgumentNullException.ThrowIfNull(meter);
        var counter = new MovezText(meter.State.Counter, MovezType.RepCounter, meter.CounterColour, TextAlignment.Center, lineLimit: 1);
        return [new MeterPill(meter.Look), counter];
    }
}

/// <summary>The pill itself in one of its three looks.</summary>
internal sealed class MeterPill : FrameworkElement
{
    /// <summary>The chevron's top sits this far below the fill's top edge.</summary>
    private const double ChevronInset = 16;

    private readonly RepMeterLook look;

    public MeterPill(RepMeterLook look)
    {
        this.look = look;
        Width = Tokens.Metric.RepMeter.Width;
        Height = Tokens.Metric.RepMeter.Height;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var width = Tokens.Metric.RepMeter.Width;
        var height = Tokens.Metric.RepMeter.Height;
        var tint = TokenBrushes.Brush(Tokens.AccentTint);
        var accent = TokenBrushes.Brush(Tokens.Accent);
        switch (look)
        {
            case RepMeterLook.Smooth smooth:
                Capsule(drawingContext, tint, null, new Rect(0, 0, width, height));
                Capsule(drawingContext, accent, null, new Rect(0, height - smooth.FillHeight, width, smooth.FillHeight));
                var chevronTop = height - smooth.FillHeight + ChevronInset;
                var box = new Rect((width - RepMeterChevron.Size.Width) / 2, chevronTop, RepMeterChevron.Size.Width, RepMeterChevron.Size.Height);
                RepMeterChevron.Draw(drawingContext, smooth.Chevron, box);
                break;
            case RepMeterLook.Stepped stepped:
                Ladder(drawingContext, stepped.Segments, width, height);
                break;
            default:
                Capsule(drawingContext, tint, null, new Rect(0, 0, width, height));
                var glyphBox = new Rect((width - RepMeterChevron.Size.Width) / 2, (height - RepMeterChevron.Size.Height) / 2,
                    RepMeterChevron.Size.Width, RepMeterChevron.Size.Height);
                drawingContext.DrawGeometry(null, ModeGlyphGeometry.Pen(accent, 3), RepMeterChevron.SwitchSides(glyphBox));
                break;
        }
    }

    private static void Capsule(DrawingContext context, Brush? fill, Pen? pen, Rect rect)
    {
        var radius = Math.Min(rect.Width, rect.Height) / 2;
        context.DrawRoundedRectangle(fill, pen, rect, radius, radius);
    }

    /// <summary>Drawn top to bottom from the last segment, so the ladder fills from the bottom.</summary>
    private static void Ladder(DrawingContext context, IReadOnlyList<RepMeterLook.Segment> segments, double width, double height)
    {
        if (segments.Count == 0)
        {
            return;
        }
        var gap = Tokens.Metric.LadderGap;
        var step = (height - gap * (segments.Count - 1)) / segments.Count;
        var radius = Tokens.Radius.LadderSegment;
        for (var row = 0; row < segments.Count; row++)
        {
            var segment = segments[segments.Count - 1 - row];
            var rect = new Rect(0, row * (step + gap), width, step);
            var fill = TokenBrushes.Brush(segment == RepMeterLook.Segment.Done ? Tokens.Accent : Tokens.AccentTint);
            context.DrawRoundedRectangle(fill, null, rect, radius, radius);
            if (segment == RepMeterLook.Segment.Current)
            {
                // A 2 pt border drawn inside the segment's edge.
                var inner = new Rect(rect.X + 1, rect.Y + 1, Math.Max(0, rect.Width - 2), Math.Max(0, rect.Height - 2));
                context.DrawRoundedRectangle(null, new Pen(TokenBrushes.Brush(Tokens.Accent), 2), inner, radius - 1, radius - 1);
            }
        }
    }
}

/// <summary>
/// The chevron on the fill: up while rising, down while falling, "=" while holding and "‖" while
/// paused, so the direction never depends on colour. And the ⇄ of the switch-sides cue.
/// </summary>
public static class RepMeterChevron
{
    public static readonly Size Size = new(28, 16);

    private const double StrokeWidth = 3.5;

    public static void Draw(DrawingContext context, RepPacerState.DirectionKind direction, Rect rect)
    {
        ArgumentNullException.ThrowIfNull(context);
        var geometry = direction switch
        {
            RepPacerState.DirectionKind.Up => Chevron(rect, pointsUp: true),
            RepPacerState.DirectionKind.Down => Chevron(rect, pointsUp: false),
            RepPacerState.DirectionKind.Hold => Bars(rect, vertical: false),
            RepPacerState.DirectionKind.Paused => Bars(rect, vertical: true),
            _ => null,
        };
        if (geometry is not null)
        {
            context.DrawGeometry(null, ModeGlyphGeometry.Pen(TokenBrushes.Brush(Tokens.Ink), StrokeWidth), geometry);
        }
    }

    private static StreamGeometry Chevron(Rect rect, bool pointsUp)
    {
        const double inset = 2;
        var tip = pointsUp ? rect.Top + inset : rect.Bottom - inset;
        var baseline = pointsUp ? rect.Bottom - inset : rect.Top + inset;
        return Lines([[new Point(rect.Left + inset, baseline), new Point(rect.Left + rect.Width / 2, tip), new Point(rect.Right - inset, baseline)]]);
    }

    /// <summary>Two 18 pt bars: side by side for the pause, one above the other for the hold.</summary>
    private static StreamGeometry Bars(Rect rect, bool vertical)
    {
        const double half = 9;
        const double apart = 3.5;
        var midX = rect.Left + rect.Width / 2;
        var midY = rect.Top + rect.Height / 2;
        return vertical
            ? Lines([.. new[] { midX - apart, midX + apart }.Select(x => new[] { new Point(x, midY - half + 2), new Point(x, midY + half - 2) })])
            : Lines([.. new[] { midY - apart, midY + apart }.Select(y => new[] { new Point(midX - half, y), new Point(midX + half, y) })]);
    }

    /// <summary>The ⇄ of the switch-sides cue: an arrow each way, drawn on a 28×16 grid.</summary>
    public static Geometry SwitchSides(Rect rect)
    {
        Point P(double x, double y) => new(rect.Left + x / 28 * rect.Width, rect.Top + y / 16 * rect.Height);
        return Lines(
        [
            [P(3, 4.5), P(25, 4.5)],
            [P(21, 1.5), P(25, 4.5), P(21, 7.5)],
            [P(25, 11.5), P(3, 11.5)],
            [P(7, 8.5), P(3, 11.5), P(7, 14.5)],
        ]);
    }

    private static StreamGeometry Lines(IReadOnlyList<Point[]> polylines)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            foreach (var points in polylines)
            {
                context.BeginFigure(points[0], false, false);
                foreach (var point in points.Skip(1))
                {
                    context.LineTo(point, true, true);
                }
            }
        }
        geometry.Freeze();
        return geometry;
    }
}
