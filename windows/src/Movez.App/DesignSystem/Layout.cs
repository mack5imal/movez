using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// SwiftUI's frame and padding modifiers as WPF wrappers, so a surface reads as its Swift twin
/// does: a child in a fixed or stretching box, placed by an alignment.
/// </summary>
public static class Layout
{
    /// <summary>
    /// A box of the given width and height (either may be left to the child) with the child
    /// placed inside by the alignments. With <paramref name="stretch"/> the box takes all the width
    /// it is offered, as <c>.frame(maxWidth: .infinity)</c> does.
    /// </summary>
    public static Border Frame(
        UIElement child,
        double? width = null,
        double? height = null,
        HorizontalAlignment horizontal = HorizontalAlignment.Left,
        VerticalAlignment vertical = VerticalAlignment.Top,
        bool stretch = false)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (child is FrameworkElement element)
        {
            element.HorizontalAlignment = horizontal;
            element.VerticalAlignment = vertical;
        }
        var frame = new Border
        {
            Child = child,
            HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        if (width is { } fixedWidth)
        {
            frame.Width = fixedWidth;
        }
        if (height is { } fixedHeight)
        {
            frame.Height = fixedHeight;
        }
        return frame;
    }

    /// <summary>Padding around a child, with an optional fill behind both.</summary>
    public static Border Pad(UIElement child, Thickness padding, Brush? background = null) => new()
    {
        Child = child,
        Padding = padding,
        Background = background,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
    };

    /// <summary>SwiftUI's <c>EdgeInsets(top:leading:bottom:trailing:)</c> in WPF's order.</summary>
    public static Thickness Insets(double top, double leading, double bottom, double trailing) => new(leading, top, trailing, bottom);
}

/// <summary>
/// A rounded box whose corners follow its height, for every capsule in the design: buttons, chips,
/// segments and the toggle. A WPF border's corner radius is fixed, so this one recomputes it when
/// its size changes.
/// </summary>
public class CapsuleBorder : Border
{
    public CapsuleBorder()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    /// <summary>False for a pressable shape that keeps the corners it was given, such as a menu row.</summary>
    protected virtual bool FollowsHeight => true;

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (FollowsHeight)
        {
            var radius = Math.Min(finalSize.Height, finalSize.Width) / 2;
            var corners = new CornerRadius(Math.Min(radius, Tokens.Radius.Pill));
            if (CornerRadius != corners)
            {
                CornerRadius = corners;
            }
        }
        return base.ArrangeOverride(finalSize);
    }
}

/// <summary>
/// A capsule that acts as a button: it runs its action on a click and dims while pressed. The
/// design's buttons are drawn shapes rather than system buttons, as on the Mac, where every button
/// style draws its own label.
/// </summary>
public class PressableCapsule : CapsuleBorder
{
    private readonly double pressedOpacity;
    private readonly double restingOpacity;

    public PressableCapsule(Action? action, double restingOpacity = 1, double pressedOpacity = 0.7)
    {
        Action = action;
        this.restingOpacity = restingOpacity;
        this.pressedOpacity = pressedOpacity;
        Opacity = restingOpacity;
        Focusable = false;
        Cursor = Cursors.Arrow;
    }

    public Action? Action { get; }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonDown(e);
        if (IsEnabled)
        {
            Opacity = restingOpacity * pressedOpacity;
            CaptureMouse();
            e.Handled = true;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured)
        {
            return;
        }
        ReleaseMouseCapture();
        Opacity = restingOpacity;
        var inside = new Rect(RenderSize).Contains(e.GetPosition(this));
        if (inside && IsEnabled)
        {
            Action?.Invoke();
        }
        e.Handled = true;
    }
}
