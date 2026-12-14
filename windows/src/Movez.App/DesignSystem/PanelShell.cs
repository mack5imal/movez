using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>The rounded, bordered card every floating panel sits in. The port of Swift's <c>PanelShell</c>.</summary>
public sealed class PanelShell : Border
{
    public PanelShell(
        IReadOnlyList<UIElement> content,
        double width = Tokens.Metric.PanelWidth,
        MovezColor? fill = null,
        double cornerRadius = Tokens.Radius.Panel,
        Thickness? padding = null,
        double spacing = 14)
    {
        ArgumentNullException.ThrowIfNull(content);
        Width = width;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Effect = TokenBrushes.Shadow(Tokens.Shadow.Panel);
        var body = StackView.V(spacing, StackAlignment.Start, [.. content]);
        body.HorizontalAlignment = HorizontalAlignment.Stretch;
        Child = Card.Make(body, fill ?? Tokens.PanelSmall, cornerRadius, padding ?? Layout.Insets(18, 20, 16, 20));
    }
}

/// <summary>The away toast: a small panel with a hairline that shrinks away over its time on screen.</summary>
public sealed class ToastShell : Border
{
    /// <param name="content">What the toast says.</param>
    /// <param name="remaining">1 when the toast appears, 0 as it leaves.</param>
    /// <param name="width">The toast's width.</param>
    public ToastShell(UIElement content, double remaining = 1, double width = Tokens.Metric.ToastWidth)
    {
        Width = width;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Effect = TokenBrushes.Shadow(Tokens.Shadow.Panel);

        var share = Math.Max(0, Math.Min(1, remaining));
        var hairline = new Grid { Height = 2, Background = TokenBrushes.Brush(Tokens.Rule) };
        hairline.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        hairline.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        hairline.Children.Add(new Rectangle { Fill = TokenBrushes.Brush(Tokens.Accent) });

        var padded = Layout.Pad(content, Layout.Insets(14, 16, 12, 16));
        padded.HorizontalAlignment = HorizontalAlignment.Stretch;
        var body = StackView.V(0, StackAlignment.Start, padded, hairline);
        hairline.Width = width;
        Child = Card.Make(body, Tokens.PanelSmall, Tokens.Radius.Toast, new Thickness(0));
    }
}

/// <summary>
/// The fill, hairline border and rounded clip the panels share. The border is drawn over the
/// content, inside the edge, as SwiftUI's strokeBorder overlay is, and everything is clipped to
/// the rounded shape.
/// </summary>
internal static class Card
{
    public static Grid Make(UIElement content, MovezColor fill, double cornerRadius, Thickness padding)
    {
        var grid = new RoundedClipGrid(cornerRadius) { HorizontalAlignment = HorizontalAlignment.Stretch };
        grid.Children.Add(new Border
        {
            Background = TokenBrushes.Brush(fill),
            Padding = padding,
            Child = content,
        });
        grid.Children.Add(new Border
        {
            BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(cornerRadius),
            IsHitTestVisible = false,
        });
        return grid;
    }
}

/// <summary>A grid clipped to a rounded rectangle of its own arranged size.</summary>
internal sealed class RoundedClipGrid(double cornerRadius) : Grid
{
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        Clip = new RectangleGeometry(new Rect(size), cornerRadius, cornerRadius);
        return size;
    }
}
