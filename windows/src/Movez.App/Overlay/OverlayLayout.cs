using System.Windows;
using System.Windows.Controls;
using Movez.App.DesignSystem;

namespace Movez.App.Overlay;

/// <summary>
/// The card's column as SwiftUI lays out the Swift views' <c>VStack</c>: header, a spacer, the body,
/// a second spacer, the strip and the action row.
/// </summary>
/// <remarks>
/// The header, strip and action row take the height they need. The body is offered what is left
/// after them and the first spacer's minimum, so a body that would overflow the card (a two-line
/// name over a long instruction) is told so and its instruction can shrink, as the Mac's does.
/// The spare height is then shared equally by the two spacers, each kept at its minimum.
/// </remarks>
public sealed class OverlayColumn : Panel
{
    private readonly UIElement header;
    private readonly UIElement body;
    private readonly UIElement strip;
    private readonly UIElement actions;
    private readonly double spacerMinimum;

    public OverlayColumn(UIElement header, UIElement body, UIElement strip, UIElement actions, double spacerMinimum, double actionGap)
    {
        ArgumentNullException.ThrowIfNull(strip);
        ArgumentNullException.ThrowIfNull(actions);
        this.header = header;
        this.body = body;
        this.strip = strip;
        this.actions = actions;
        this.spacerMinimum = spacerMinimum;
        if (strip is FrameworkElement stripElement)
        {
            stripElement.Margin = new Thickness(0, 28, 0, 0);
        }
        if (actions is FrameworkElement actionElement)
        {
            actionElement.Margin = new Thickness(0, actionGap, 0, 0);
        }
        Children.Add(header);
        Children.Add(body);
        Children.Add(strip);
        Children.Add(actions);
    }

    private double Fixed => header.DesiredSize.Height + strip.DesiredSize.Height + actions.DesiredSize.Height;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = availableSize.Width;
        var unbounded = new Size(width, double.PositiveInfinity);
        header.Measure(unbounded);
        strip.Measure(unbounded);
        actions.Measure(unbounded);
        var height = double.IsInfinity(availableSize.Height) ? double.PositiveInfinity : Math.Max(0, availableSize.Height - Fixed - spacerMinimum);
        body.Measure(new Size(width, height));
        var natural = Fixed + spacerMinimum + body.DesiredSize.Height;
        return new Size(double.IsInfinity(width) ? 0 : width, double.IsInfinity(availableSize.Height) ? natural : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var spare = Math.Max(0, finalSize.Height - Fixed - body.DesiredSize.Height);
        var first = Math.Max(spacerMinimum, spare / 2);
        var second = Math.Max(0, spare - first);
        var y = 0.0;
        y = Place(header, y, finalSize.Width) + first;
        y = Place(body, y, finalSize.Width) + second;
        y = Place(strip, y, finalSize.Width);
        Place(actions, y, finalSize.Width);
        return finalSize;
    }

    /// <summary>Arranges a child across the column's width at its own height; it places itself by its alignment.</summary>
    private static double Place(UIElement child, double y, double width)
    {
        child.Arrange(new Rect(0, y, width, child.DesiredSize.Height));
        return y + child.DesiredSize.Height;
    }
}

/// <summary>
/// A vertical stack whose last child gives way: it is offered only the height its siblings leave,
/// as SwiftUI offers it to a view of lower layout priority. The strength body's instruction sits
/// in one, so it shrinks its type rather than pushing the strip and the buttons off the card.
/// </summary>
public sealed class YieldingColumn : StackView
{
    public YieldingColumn(StackAlignment alignment, params UIElement[] children)
        : base(Orientation.Vertical, 0, alignment, children)
    {
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed).ToList();
        if (children.Count == 0 || double.IsInfinity(availableSize.Height))
        {
            return base.MeasureOverride(availableSize);
        }
        var yielding = children[^1];
        double used = 0;
        double width = 0;
        foreach (var child in children.Take(children.Count - 1))
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            used += child.DesiredSize.Height;
            width = Math.Max(width, child.DesiredSize.Width);
        }
        yielding.Measure(new Size(availableSize.Width, Math.Max(0, availableSize.Height - used)));
        return new Size(Math.Max(width, yielding.DesiredSize.Width), used + yielding.DesiredSize.Height);
    }
}
