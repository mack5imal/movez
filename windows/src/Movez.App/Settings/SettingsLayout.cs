using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Settings;

/// <summary>
/// A label column and the rows beside it. The port of Swift's <c>SettingsSection</c>: a 160 pt
/// label nudged down 4 pt to sit on the first row's text, and the rows 11 pt apart.
/// </summary>
public static class SettingsSection
{
    public const double LabelWidth = 160;

    public static Grid Make(string label, params UIElement[] rows)
    {
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var title = SectionLabel.Make(label);
        title.Margin = new Thickness(0, 4, 0, 0);
        grid.Children.Add(title);
        foreach (var row in rows)
        {
            if (row is FrameworkElement element)
            {
                element.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        }
        var content = StackView.V(11, StackAlignment.Start, rows);
        content.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        return grid;
    }

    /// <summary>The rule between sections: a divider with 15 pt above and below it.</summary>
    public static FrameworkElement Rule()
    {
        var rule = MovezDivider.Make(Tokens.RuleSettings);
        rule.Margin = new Thickness(0, 15, 0, 15);
        return rule;
    }
}

/// <summary>
/// Label on the left, control on the right: the port of Swift's <c>SettingsRow</c>, an
/// <c>HStack(spacing: 8)</c> of the label, an optional detail and link, a
/// <c>Spacer(minLength: 16)</c> and the control, at least 24 pt tall, every child centred on the
/// row. SwiftUI offers the label whatever the control, the detail, the link, the spacer's minimum
/// and the stack's gaps leave, so a long sub-label wraps short of the control; this panel lays the
/// row out the same way.
/// </summary>
public sealed class SettingsRow : Panel
{
    private const double Spacing = 8;
    private const double SpacerMinimum = 16;
    private const double MinimumHeight = 24;

    private readonly UIElement label;
    private readonly List<UIElement> extras = [];
    private readonly UIElement? control;

    /// <param name="label">The row's label.</param>
    /// <param name="control">The control at the row's trailing edge, if any.</param>
    /// <param name="sub">A quieter line under the label, like "Later breaks that day are end-range breaks."</param>
    /// <param name="detail">Text after the label in text-3, like "· 1 min".</param>
    /// <param name="link">A link after the label, like "2 exceptions".</param>
    public SettingsRow(string label, UIElement? control, string? sub = null, string? detail = null, (string Title, Action Action)? link = null)
        : this(LabelView(label, sub), control, detail, link)
    {
    }

    /// <summary>A row whose leading side is a view of its own rather than a label.</summary>
    public SettingsRow(UIElement leading, UIElement? control, string? detail = null, (string Title, Action Action)? link = null)
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
        label = leading;
        Children.Add(label);
        if (detail is not null)
        {
            extras.Add(new MovezText(detail, MovezType.SettingsRow, Tokens.Text3));
        }
        if (link is { } linked)
        {
            extras.Add(SettingsLinkButton.Make(linked.Title, linked.Action));
        }
        foreach (var extra in extras)
        {
            Children.Add(extra);
        }
        this.control = control;
        if (control is not null)
        {
            Children.Add(control);
        }
    }

    private static UIElement LabelView(string label, string? sub) => sub is null
        ? new MovezText(label, MovezType.SettingsRow)
        : StackView.V(3, StackAlignment.Start,
            new MovezText(label, MovezType.SettingsRow),
            new MovezText(sub, MovezType.SettingsSub, Tokens.Text3));

    /// <summary>How many gaps the stack has: one between each pair of children, the spacer included.</summary>
    private int Gaps => extras.Count + (control is null ? 1 : 2);

    protected override Size MeasureOverride(Size availableSize)
    {
        var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
        control?.Measure(unbounded);
        var controlWidth = control?.DesiredSize.Width ?? 0;
        var extrasWidth = 0.0;
        foreach (var extra in extras)
        {
            extra.Measure(unbounded);
            extrasWidth += extra.DesiredSize.Width;
        }
        var fixedWidth = controlWidth + extrasWidth + SpacerMinimum + Gaps * Spacing;
        var labelWidth = double.IsInfinity(availableSize.Width)
            ? double.PositiveInfinity
            : Math.Max(0, availableSize.Width - fixedWidth);
        label.Measure(new Size(labelWidth, double.PositiveInfinity));
        var height = Math.Max(MinimumHeight, Math.Max(label.DesiredSize.Height, control?.DesiredSize.Height ?? 0));
        foreach (var extra in extras)
        {
            height = Math.Max(height, extra.DesiredSize.Height);
        }
        var width = double.IsInfinity(availableSize.Width) ? label.DesiredSize.Width + fixedWidth : availableSize.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double Centred(UIElement child) => Math.Round((finalSize.Height - child.DesiredSize.Height) / 2 * 2) / 2;
        var x = 0.0;
        label.Arrange(new Rect(x, Centred(label), label.DesiredSize.Width, label.DesiredSize.Height));
        x += label.DesiredSize.Width;
        foreach (var extra in extras)
        {
            x += Spacing;
            extra.Arrange(new Rect(x, Centred(extra), extra.DesiredSize.Width, extra.DesiredSize.Height));
            x += extra.DesiredSize.Width;
        }
        if (control is not null)
        {
            var width = control.DesiredSize.Width;
            control.Arrange(new Rect(finalSize.Width - width, Centred(control), width, control.DesiredSize.Height));
        }
        return finalSize;
    }

    /// <summary>SwiftUI draws a row's control whole even when it is wider than the row.</summary>
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;
}

/// <summary>"Edit", "Browse library…", "2 exceptions": accent text, underlined, never a button shape.</summary>
public static class SettingsLinkButton
{
    public static MovezButton Make(string title, Action action) =>
        new(title, ButtonKind.Link, action: action, linkColor: Tokens.Accent, linkStyle: MovezType.SettingsRow);
}

/// <summary>A row of views <paramref name="spacing"/> apart, centred on each other: SwiftUI's default <c>HStack</c>.</summary>
public static class Row
{
    public static StackView Make(double spacing, params UIElement[] children) => StackView.H(spacing, StackAlignment.Center, children);
}

/// <summary>The custom preset's "45 min", with a step either side. The port of Swift's <c>StepperField</c>.</summary>
public sealed class StepperField : Border
{
    public StepperField(string value, Action decrement, Action increment)
    {
        CornerRadius = new CornerRadius(Tokens.Radius.Select);
        BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder);
        BorderThickness = new Thickness(1);
        // The outline is drawn inside the 10 × 5 pt padding, as SwiftUI's strokeBorder background is.
        Padding = new Thickness(10 - 1, 5 - 1, 10 - 1, 5 - 1);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Background = Brushes.Transparent;
        var text = Layout.Frame(new MovezText(value, MovezType.SettingsRow, Tokens.Text, TextAlignment.Center),
            width: 62, horizontal: HorizontalAlignment.Center);
        Child = Row.Make(10, Step(Symbol.Minus, "Shorter", decrement), text, Step(Symbol.Plus, "Longer", increment));
    }

    private static PressableCapsule Step(Symbol symbol, string name, Action action)
    {
        var glyph = new SymbolView(symbol, 10, MovezFontWeight.Bold, Tokens.Accent)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new PressableCapsule(action)
        {
            Width = 16,
            Height = 16,
            Background = Brushes.Transparent,
            Child = glyph,
        };
        AutomationProperties.SetName(button, name);
        return button;
    }
}

/// <summary>
/// Option tables of any value as the string-keyed options the segmented control and the select
/// field take: each option is keyed by its position, so any value type round-trips.
/// </summary>
public static class Options
{
    public static IReadOnlyList<(string Value, string Label)> Keyed<T>(IEnumerable<(T Value, string Label)> options) =>
        options.Select((option, index) => (index.ToString(CultureInfo.InvariantCulture), option.Label)).ToList();

    public static string Key<T>(IEnumerable<(T Value, string Label)> options, T selection) =>
        options.Select((option, index) => (option, index))
            .Where(pair => EqualityComparer<T>.Default.Equals(pair.option.Value, selection))
            .Select(pair => pair.index.ToString(CultureInfo.InvariantCulture))
            .FirstOrDefault() ?? "";

    public static Action<string> Select<T>(IReadOnlyList<(T Value, string Label)> options, Action<T> select) =>
        key =>
        {
            if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < options.Count)
            {
                select(options[index].Value);
            }
        };

    /// <summary>A segmented control over typed options.</summary>
    public static SegmentedControl Segmented<T>(IReadOnlyList<(T Value, string Label)> options, T selection, Action<T> select) =>
        new(Keyed(options), Key(options, selection), Select(options, select));

    /// <summary>A select field over typed options.</summary>
    public static SelectField SelectField<T>(IReadOnlyList<(T Value, string Label)> options, T selection, Action<T> select,
        double minWidth = 160, string accessibilityName = "") =>
        new(Keyed(options), Key(options, selection), Select(options, select), minWidth, accessibilityName);
}
