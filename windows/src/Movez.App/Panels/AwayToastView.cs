using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Panels;

namespace Movez.App.Panels;

/// <summary>
/// "Away 7 min · break timer reset" (or "paused"), top-right, for fifteen seconds. The port of
/// Swift's <c>AwayToastView</c>.
/// </summary>
/// <remarks>
/// The countdowns are reset or paused as soon as the user comes back, and the toast is the only way
/// to undo it. That is why it is a toast and not a dialog: it is nearly always right, and the rare
/// wrong case should cost one click, not an interruption. Dismiss is the other click: what happened
/// stands and the toast goes, without waiting out its fifteen seconds.
/// </remarks>
public static class AwayToastView
{
    /// <summary>The gap between the dot and the words, and before the trailing spacer.</summary>
    private const double Gap = 12;

    public static FrameworkElement Build(PanelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var dot = new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = TokenBrushes.Brush(Tokens.Accent),
            Margin = new Thickness(0, 5, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };

        var words = StackView.V(2, StackAlignment.Start,
            new MovezText(viewModel.ToastTitle, MovezType.ToastTitle),
            new MovezText(viewModel.ToastSubtitle, MovezType.ToastBody, Tokens.Text2));
        var buttons = StackView.H(12, StackAlignment.Center,
            new MovezButton("I was sitting", ButtonKind.Secondary, action: viewModel.Reverse),
            new MovezButton("Dismiss", ButtonKind.Link, action: viewModel.DismissToast));
        var column = StackView.V(10, StackAlignment.Start, words, buttons);
        column.VerticalAlignment = VerticalAlignment.Top;
        column.HorizontalAlignment = HorizontalAlignment.Left;
        column.Margin = new Thickness(Gap, 0, Gap, 0);

        // As in the panel header, the words get what the dot, the gaps and the zero-length spacer
        // leave, and wrap inside it.
        var row = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(dot, 0);
        Grid.SetColumn(column, 1);
        row.Children.Add(dot);
        row.Children.Add(column);
        return new ToastShell(row, viewModel.Progress, Tokens.Metric.ToastWidth);
    }
}
