using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Movez.App.DesignSystem;

/// <summary>Where a stack places its children across its axis. SwiftUI's stack alignments.</summary>
public enum StackAlignment
{
    /// <summary>Leading in a vertical stack, top in a horizontal one.</summary>
    Start,
    Center,

    /// <summary>Trailing in a vertical stack, bottom in a horizontal one.</summary>
    End,

    /// <summary>A horizontal stack's children share the first text baseline.</summary>
    FirstTextBaseline,
}

/// <summary>
/// SwiftUI's <c>HStack</c> and <c>VStack</c>: children one after another with a fixed gap, each
/// at its own size and placed across the axis by the stack's alignment. A WPF StackPanel
/// stretches its children and knows no spacing or baselines, and every surface is laid out the
/// Mac's way, so the design system has its own.
/// </summary>
public class StackView : Panel
{
    public StackView(Orientation orientation, double spacing, StackAlignment alignment, params UIElement[] children)
    {
        ArgumentNullException.ThrowIfNull(children);
        Orientation = orientation;
        Spacing = spacing;
        Alignment = alignment;
        foreach (var child in children)
        {
            Children.Add(child);
        }
    }

    public Orientation Orientation { get; }

    public double Spacing { get; }

    public StackAlignment Alignment { get; }

    /// <summary>A vertical stack, centred like SwiftUI's unless told otherwise.</summary>
    public static StackView V(double spacing, StackAlignment alignment, params UIElement[] children) =>
        new(Orientation.Vertical, spacing, alignment, children);

    /// <summary>A horizontal stack.</summary>
    public static StackView H(double spacing, StackAlignment alignment, params UIElement[] children) =>
        new(Orientation.Horizontal, spacing, alignment, children);

    private bool Vertical => Orientation == Orientation.Vertical;

    private IEnumerable<UIElement> Visible => InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed);

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Visible.ToList();
        double along = 0;
        double across = 0;
        var available = Vertical
            ? new Size(availableSize.Width, double.PositiveInfinity)
            : new Size(double.PositiveInfinity, availableSize.Height);
        foreach (var child in children)
        {
            child.Measure(available);
            along += Vertical ? child.DesiredSize.Height : child.DesiredSize.Width;
            across = Math.Max(across, Vertical ? child.DesiredSize.Width : child.DesiredSize.Height);
        }
        along += Math.Max(0, children.Count - 1) * Spacing;
        if (!Vertical && Alignment == StackAlignment.FirstTextBaseline)
        {
            across = BaselineExtent(children).Height;
        }
        return Vertical ? new Size(across, along) : new Size(along, across);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = Visible.ToList();
        var (ascent, _) = BaselineExtent(children);
        double offset = 0;
        foreach (var child in children)
        {
            var size = Overhanging(child);
            if (Vertical)
            {
                var x = Alignment switch
                {
                    StackAlignment.Center => (finalSize.Width - size.Width) / 2,
                    StackAlignment.End => finalSize.Width - size.Width,
                    _ => 0,
                };
                // A child that asks to stretch takes the stack's width, as a SwiftUI view framed
                // with an infinite maximum width does; everything else keeps its own width.
                var stretches = child is FrameworkElement { HorizontalAlignment: HorizontalAlignment.Stretch };
                child.Arrange(stretches
                    ? new Rect(0, offset, finalSize.Width, size.Height)
                    : new Rect(x, offset, size.Width, size.Height));
                offset += size.Height + Spacing;
            }
            else
            {
                var y = Alignment switch
                {
                    StackAlignment.Center => (finalSize.Height - size.Height) / 2,
                    StackAlignment.End => finalSize.Height - size.Height,
                    StackAlignment.FirstTextBaseline => ascent - Baseline(child),
                    _ => 0,
                };
                child.Arrange(new Rect(offset, y, size.Width, size.Height));
                offset += size.Width + Spacing;
            }
        }
        return finalSize;
    }

    /// <summary>
    /// A child's size as arranged. WPF trims a desired size to the space offered, so a 190 pt disc
    /// in a 160 pt column would be arranged at 160 and cut off; SwiftUI keeps a view's fixed size
    /// and lets it overhang, placed by the stack's alignment, so a fixed size wins here too.
    /// </summary>
    private static Size Overhanging(UIElement child)
    {
        var size = child.DesiredSize;
        if (child is FrameworkElement element)
        {
            var width = double.IsNaN(element.Width) ? size.Width : Math.Max(size.Width, element.Width);
            var height = double.IsNaN(element.Height) ? size.Height : Math.Max(size.Height, element.Height);
            size = new Size(width, height);
        }
        return size;
    }

    /// <summary>
    /// SwiftUI never clips a view to its frame: a 190 pt disc in a 160 pt column overhangs it. WPF
    /// clips a panel whose children are larger than its slot, so the stack opts out unless asked.
    /// </summary>
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => ClipToBounds ? base.GetLayoutClip(layoutSlotSize) : null;

    /// <summary>The tallest ascent above the shared baseline, and the height the row needs.</summary>
    private static (double Ascent, double Height) BaselineExtent(List<UIElement> children)
    {
        var ascent = children.Count == 0 ? 0 : children.Max(Baseline);
        var descent = children.Count == 0 ? 0 : children.Max(child => child.DesiredSize.Height - Baseline(child));
        return (ascent, ascent + descent);
    }

    /// <summary>
    /// A child's first baseline: its text's, found through any frame it sits in, or its bottom
    /// edge when it has no text, as SwiftUI aligns a shape.
    /// </summary>
    internal static double Baseline(UIElement child) => FindText(child) is { } text
        ? text.FirstBaseline + Offset(text, child)
        : child.DesiredSize.Height;

    private static MovezText? FindText(DependencyObject element)
    {
        if (element is MovezText text)
        {
            return text;
        }
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
        {
            if (FindText(VisualTreeHelper.GetChild(element, index)) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static double Offset(MovezText text, UIElement ancestor)
    {
        if (ReferenceEquals(text, ancestor))
        {
            return 0;
        }
        var margin = 0.0;
        DependencyObject? current = text;
        while (current is not null && !ReferenceEquals(current, ancestor))
        {
            if (current is FrameworkElement element)
            {
                margin += element.Margin.Top;
            }
            if (current is Border border)
            {
                margin += border.Padding.Top + border.BorderThickness.Top;
            }
            current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
        }
        return margin;
    }
}
