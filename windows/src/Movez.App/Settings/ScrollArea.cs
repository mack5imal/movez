using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Movez.App.Settings;

/// <summary>
/// SwiftUI's <c>ScrollView</c> as the Mac's settings, notice and library windows draw it: the
/// content laid out at the width left beside a 15 pt legacy scroller, clipped to the viewport and
/// moved by the wheel or the scroller's knob.
/// </summary>
/// <remarks>
/// The Mac renders its windows' scroll views with the legacy, always-visible scroller (the
/// snapshot host has no trackpad), a light track with a grey knob, and the snapshots are held
/// against those, so the scroller is drawn rather than left to WPF's own ScrollBar, whose theme
/// differs. The offset is kept by the caller so a view rebuilt after a change keeps its place.
/// </remarks>
public sealed class ScrollArea : Grid
{
    private readonly ScrollContent content;
    private readonly LegacyScroller scroller;

    public ScrollArea(UIElement child, double offset = 0, Action<double>? offsetChanged = null)
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LegacyScroller.TrackWidth) });
        content = new ScrollContent(child, offset);
        scroller = new LegacyScroller(content);
        content.OffsetChanged = value =>
        {
            scroller.InvalidateVisual();
            offsetChanged?.Invoke(value);
        };
        Children.Add(content);
        SetColumn(scroller, 1);
        Children.Add(scroller);
        Background = Brushes.Transparent;
    }

    public double Offset => content.Offset;

    public double Extent => content.Extent;

    public double Viewport => content.Viewport;

    /// <summary>Scrolls by a wheel notch's worth of points per notch, as a Mac mouse wheel line does.</summary>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseWheel(e);
        content.ScrollTo(content.Offset - e.Delta / 120.0 * 40);
        e.Handled = true;
    }
}

/// <summary>The clipped, offset viewport: the content measured to its natural height.</summary>
internal sealed class ScrollContent : Panel
{
    private readonly UIElement child;

    public ScrollContent(UIElement child, double offset)
    {
        this.child = child;
        Offset = offset;
        ClipToBounds = true;
        Children.Add(child);
    }

    public double Offset { get; private set; }

    public double Extent { get; private set; }

    public double Viewport { get; private set; }

    public Action<double>? OffsetChanged { get; set; }

    public void ScrollTo(double offset)
    {
        var clamped = Math.Max(0, Math.Min(offset, Math.Max(0, Extent - Viewport)));
        if (clamped != Offset)
        {
            Offset = clamped;
            InvalidateArrange();
            OffsetChanged?.Invoke(Offset);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        Extent = child.DesiredSize.Height;
        var height = double.IsInfinity(availableSize.Height) ? Extent : availableSize.Height;
        return new Size(double.IsInfinity(availableSize.Width) ? child.DesiredSize.Width : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Viewport = finalSize.Height;
        Offset = Math.Max(0, Math.Min(Offset, Math.Max(0, Extent - Viewport)));
        child.Arrange(new Rect(0, -Offset, finalSize.Width, Extent));
        return finalSize;
    }
}

/// <summary>
/// The Mac's legacy vertical scroller, measured from its snapshots: a 15 pt track shaded from
/// grey at its left edge to near white, and an 8 pt grey knob with round ends, 4 pt in from the
/// track's left and 2.5 pt clear of its ends.
/// </summary>
internal sealed class LegacyScroller : FrameworkElement
{
    public const double TrackWidth = 15;
    private const double KnobInset = 4;
    private const double KnobWidth = 8;
    private const double EndInset = 2.5;
    private const double MinimumKnob = 18;

    /// <summary>The track's grey in each half-point column, left to right, as the Mac's PNGs store it.</summary>
    private static readonly byte[] TrackColumns =
        [226, 228, 244, 246, 247, 248, 248, 249, 249, 249, 249, 249, 249, 249, 249, 249, 249, 249,
         250, 250, 250, 250, 249, 249, 249, 249, 249, 247, 235, 233];

    private static readonly SolidColorBrush[] TrackBrushes = TrackColumns.Select(Gray).ToArray();

    private static readonly SolidColorBrush KnobBrush = Gray(192);

    private readonly ScrollContent content;
    private double? dragStart;
    private double dragOffset;

    public LegacyScroller(ScrollContent content)
    {
        this.content = content;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
    }

    private static SolidColorBrush Gray(byte value)
    {
        var brush = new SolidColorBrush(Color.FromRgb(value, value, value));
        brush.Freeze();
        return brush;
    }

    private bool Scrolls => content.Extent > content.Viewport + 0.5;

    /// <summary>The knob's top and height within a track of the given length.</summary>
    private (double Top, double Height) Knob(double track)
    {
        var slot = track - 2 * EndInset;
        var height = Math.Max(MinimumKnob, slot * content.Viewport / content.Extent);
        var travel = content.Extent - content.Viewport;
        var top = EndInset + (travel <= 0 ? 0 : (slot - height) * content.Offset / travel);
        return (top, height);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (!Scrolls)
        {
            return;
        }
        var height = ActualHeight;
        for (var column = 0; column < TrackBrushes.Length; column++)
        {
            drawingContext.DrawRectangle(TrackBrushes[column], null, new Rect(column * 0.5, 0, 0.5, height));
        }
        var (top, length) = Knob(height);
        drawingContext.DrawRoundedRectangle(KnobBrush, null, new Rect(KnobInset, top, KnobWidth, length), KnobWidth / 2, KnobWidth / 2);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonDown(e);
        if (!Scrolls)
        {
            return;
        }
        var y = e.GetPosition(this).Y;
        var (top, length) = Knob(ActualHeight);
        if (y < top || y > top + length)
        {
            // A click in the track pages towards it, as the Mac's scroller does.
            content.ScrollTo(content.Offset + (y < top ? -content.Viewport : content.Viewport));
            InvalidateVisual();
            return;
        }
        dragStart = y;
        dragOffset = content.Offset;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        if (dragStart is not { } start || !IsMouseCaptured)
        {
            return;
        }
        var (_, length) = Knob(ActualHeight);
        var slot = ActualHeight - 2 * EndInset - length;
        if (slot > 0)
        {
            var travel = content.Extent - content.Viewport;
            content.ScrollTo(dragOffset + (e.GetPosition(this).Y - start) / slot * travel);
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        dragStart = null;
        ReleaseMouseCapture();
    }
}
