using System.Windows;
using System.Windows.Controls;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Panels;

namespace Movez.App.Panels;

/// <summary>
/// The disc-and-text row every panel opens with. The port of Swift's <c>PanelHeader</c>.
/// </summary>
/// <remarks>
/// The eyebrow is the mode badge, so every panel names its mode by glyph and word. A running
/// strength micro-break adds its dose under the move's name, in accent like the overlay's.
/// </remarks>
public static partial class PanelHeader
{
    /// <summary>The dose line's colour: accent in every mode, as Swift's <c>PanelHeader.doseColor</c> is.</summary>
    public static readonly MovezColor DoseColor = Tokens.Accent;

    /// <summary>The dose line's look, which the tests hold to the design's <c>panel-dose</c>.</summary>
    public static readonly MovezTextStyle DoseStyle = MovezType.PanelDose;

    /// <summary>The gap between the disc and the text, and before the trailing spacer.</summary>
    private const double Gap = 14;

    public static FrameworkElement Make(PanelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var disc = new TimerDiscView(new TimerDisc(
            Tokens.Metric.PanelDisc,
            viewModel.DiscProgress,
            viewModel.DiscNumerals,
            null,
            viewModel.DiscMode,
            NumeralStyle: MovezType.PanelDisc))
        {
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        var lines = new List<UIElement>();
        if (viewModel.EyebrowLabel is { } label)
        {
            lines.Add(new ModeBadgeView(viewModel.ModeDefinition, ModeBadge.BadgeSize.Panel, label));
        }
        lines.Add(new MovezText(viewModel.Title, MovezType.PanelTitle));
        if (viewModel.MicroDose is { } dose)
        {
            lines.Add(new MovezText(dose.Line, DoseStyle, DoseColor));
            if (dose.Modifier is { } modifier)
            {
                lines.Add(new MovezText(modifier, MovezType.PanelBody, Tokens.Text, lineLimit: 1));
            }
        }
        lines.Add(new MovezText(viewModel.Body, MovezType.PanelBody, Tokens.Text2));
        var column = StackView.V(5, StackAlignment.Start, [.. lines]);
        column.VerticalAlignment = VerticalAlignment.Top;
        column.HorizontalAlignment = HorizontalAlignment.Left;

        // SwiftUI's HStack offers the text what the disc, the two 14 pt gaps and the zero-length
        // spacer leave, and the text wraps inside that. A WPF StackView offers unbounded width
        // along its axis, so the row is a grid whose star column is exactly that remainder.
        var row = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        column.Margin = new Thickness(Gap, 0, Gap, 0);
        Grid.SetColumn(disc, 0);
        Grid.SetColumn(column, 1);
        row.Children.Add(disc);
        row.Children.Add(column);
        return row;
    }
}

/// <summary>Skip is never a button: plain underlined text, inert for the first three seconds. Swift's <c>SkipLink</c>.</summary>
public static class SkipLink
{
    public static MovezButton Make(PanelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return new MovezButton(viewModel.SkipLabel, ButtonKind.Link, action: viewModel.Skip, disabled: !viewModel.SkipEnabled);
    }
}

/// <summary>Primary · secondary · link, in that order, centred across the row, 12 pt apart. Swift's <c>ActionRow</c>.</summary>
public static class ActionRow
{
    public static StackView Make(params UIElement?[] actions)
    {
        // An absent action is SwiftUI's EmptyView: it takes no room and no gap.
        var row = StackView.H(12, StackAlignment.Center, [.. actions.OfType<UIElement>()]);
        row.HorizontalAlignment = HorizontalAlignment.Left;
        return row;
    }
}
