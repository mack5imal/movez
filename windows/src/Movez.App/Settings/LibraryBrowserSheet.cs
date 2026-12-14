using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.Library;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// Every movement in the library, searchable, with a switch to take any of them out of rotation.
/// The port of Swift's <c>LibraryBrowserSheet</c>.
/// </summary>
/// <remarks>
/// Excluding is deliberately the only thing this sheet does. The library is the app's content and
/// the routine builder owns which movement runs when; the user's say is "not this one".
/// </remarks>
public static class LibraryBrowserSheet
{
    public const double Width = 560;
    public const double Height = 520;

    public static FrameworkElement Build(SettingsViewModel viewModel, ViewMemory memory)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(memory);
        var chips = new List<UIElement> { new Chip("All", viewModel.LibraryBucket is null, () => viewModel.LibraryBucket = null) };
        chips.AddRange(BucketExtensions.AllCases.Select(bucket =>
            (UIElement)new Chip(RawValues.Of(bucket), viewModel.LibraryBucket == bucket, () => viewModel.LibraryBucket = bucket)));
        var matching = viewModel.MatchingMovements();
        var header = new SpacedRow(8,
            new MovezText(viewModel.ExcludedLine, MovezType.SettingsRow, Tokens.Text2),
            new MovezText($"{matching.Count} shown", MovezType.Version, Tokens.Text3),
            minimumGap: 8);
        var top = Top(memory.SearchField(viewModel.LibrarySearch, text => viewModel.LibrarySearch = text), chips, header);

        var unavailable = viewModel.Settings.UnavailableRequirements;
        var rows = new List<UIElement>();
        foreach (var movement in matching)
        {
            rows.Add(new LibraryRow(movement, viewModel.IsExcluded(movement.Id), unavailable,
                excluded => viewModel.SetExcluded(movement.Id, excluded)));
            rows.Add(MovezDivider.Make(Tokens.RuleSettings));
        }
        var list = List(rows, memory, "library");
        return new SheetShell("Movement library", Width, Height,
        [
            top,
            MovezDivider.Make(Tokens.RuleSettings),
            list,
            MovezDivider.Make(Tokens.RuleSettings),
            SheetActions.Make(() => viewModel.OpenSheet = null),
        ], grows: list);
    }

    /// <summary>The search field, the bucket chips and the counts, 10 pt apart in their padding.</summary>
    internal static FrameworkElement Top(UIElement search, IReadOnlyList<UIElement> chips, UIElement header)
    {
        if (search is FrameworkElement field)
        {
            field.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        var stack = StackView.V(10, StackAlignment.Start, search, new ChipRow(6, chips), header);
        stack.HorizontalAlignment = HorizontalAlignment.Stretch;
        var padded = Layout.Pad(stack, Layout.Insets(14, 20, 8, 20));
        padded.HorizontalAlignment = HorizontalAlignment.Stretch;
        return padded;
    }

    /// <summary>The scrolling list of rows, 20 pt in from each side, keeping its place across rebuilds.</summary>
    internal static FrameworkElement List(IReadOnlyList<UIElement> rows, ViewMemory memory, string key)
    {
        foreach (var row in rows)
        {
            if (row is FrameworkElement element)
            {
                element.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        }
        var stack = StackView.V(0, StackAlignment.Start, [.. rows]);
        stack.HorizontalAlignment = HorizontalAlignment.Stretch;
        var padded = Layout.Pad(stack, new Thickness(20, 0, 20, 0));
        padded.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new ScrollArea(padded, memory.Offset(key), offset => memory.Remember(key, offset));
    }
}

/// <summary>
/// What a window's views keep across rebuilds, as SwiftUI keeps a view's own state across updates:
/// where each scroll view was left, and the search field, so typing into it never loses focus to
/// the rebuild its own text causes.
/// </summary>
public sealed class ViewMemory
{
    private readonly Dictionary<string, double> offsets = new(StringComparer.Ordinal);
    private LibrarySearchField? searchField;

    /// <summary>The one search field, taken out of the view it was last in so it can join the new one.</summary>
    public LibrarySearchField SearchField(string text, Action<string> changed)
    {
        if (searchField is null || TokenBrushes.Space == TokenBrushes.PaintSpace.GenericRgb)
        {
            searchField = new LibrarySearchField(text, changed);
        }
        switch (searchField.Parent)
        {
            case Panel panel:
                panel.Children.Remove(searchField);
                break;
            case Decorator decorator:
                decorator.Child = null;
                break;
            default:
                break;
        }
        return searchField;
    }

    public double Offset(string key) => offsets.TryGetValue(key, out var offset) ? offset : 0;

    public void Remember(string key, double offset) => offsets[key] = offset;

    public void Forget(string key) => offsets.Remove(key);
}

/// <summary>One movement: what it is, how hard it is, and whether it is in rotation. The port of Swift's <c>LibraryRow</c>.</summary>
public sealed class LibraryRow : Border
{
    public LibraryRow(Movement movement, bool excluded, IReadOnlySet<Requirement> unavailable, Action<bool> setExcluded)
    {
        ArgumentNullException.ThrowIfNull(movement);
        ArgumentNullException.ThrowIfNull(setExcluded);
        // A movement that needs what the user has said they do not have is shown dimmed: it is out
        // of rotation whatever its switch says.
        var outOfReach = movement.NeedsAny(unavailable);
        var dimmed = excluded || outOfReach;
        Child = MovementRow(
            movement.Id, 56, movement.Name, Subtitle(movement), dimmed,
            new MovezToggle($"Include {movement.Name}", !excluded, changed: on => setExcluded(!on)));
        Padding = new Thickness(0, 9, 0, 9);
        Opacity = dimmed ? 0.75 : 1;
        HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    /// <summary>"Strength · Diff 1 · needs floor", or "Circulation &amp; metabolic · Diff 1 · micro".</summary>
    public static string Subtitle(Movement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        var parts = new List<string> { movement.Bucket.DisplayName(), $"Diff {movement.Difficulty}" };
        if (movement.Requires.Count > 0)
        {
            parts.Add("needs " + string.Join(" and ", movement.Requires.Select(requirement => requirement.DisplayName())));
        }
        if (movement.MicroEligible)
        {
            parts.Add("micro");
        }
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// The id in its column, the name over its meta line, and the switch at the end: the row both
    /// library browsers draw, 12 pt apart with a spacer of at least 12 pt before the switch.
    /// </summary>
    internal static UIElement MovementRow(string id, double idWidth, string name, string meta, bool dimmed, UIElement toggle)
    {
        var code = Layout.Frame(new MovezText(id, MovezType.Version, Tokens.Text3), width: idWidth);
        var text = StackView.V(2, StackAlignment.Start,
            new MovezText(name, MovezType.SettingsRow, dimmed ? Tokens.Text3 : Tokens.Text),
            new MovezText(meta, MovezType.Version, Tokens.Text3));
        return new SpacedRow(12, Row.Make(12, code, text), toggle, minimumGap: 12);
    }
}

/// <summary>
/// The search box at the top of both library browsers. The port of Swift's <c>LibrarySearchField</c>.
/// </summary>
/// <remarks>
/// On screen the words are an editable, borderless text box in the row type. In a snapshot they
/// are drawn as the Mac's field draws a search the window opened with: the whole query selected,
/// on the inactive selection's grey.
/// </remarks>
public sealed class LibrarySearchField : Border
{
    public const string Placeholder = "Search by name or id";

    /// <summary>The grey of an inactive text selection, as the Mac's snapshots store it.</summary>
    private static readonly Color SelectionGray = Color.FromRgb(212, 212, 212);

    public LibrarySearchField(string text, Action<string> changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        CornerRadius = new CornerRadius(Tokens.Radius.Select);
        BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(12 - 1, 7 - 1, 12 - 1, 7 - 1);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
        Background = Brushes.Transparent;

        // SF Symbols' magnifying glass sits in a 12.5 pt box with a point of bearing on its left.
        var glyph = new SymbolView(Symbol.MagnifyingGlass, 11, MovezFontWeight.Semibold, Tokens.Text3)
        {
            Margin = new Thickness(1, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var glyphBox = Layout.Frame(glyph, width: 12.5, vertical: VerticalAlignment.Center);
        UIElement words = TokenBrushes.Space == TokenBrushes.PaintSpace.GenericRgb
            ? Snapshot(text)
            : Editable(text, changed);
        var row = new DockPanel { LastChildFill = true };
        glyphBox.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(glyphBox, Dock.Left);
        row.Children.Add(glyphBox);
        row.Children.Add(words);
        Child = row;
        System.Windows.Automation.AutomationProperties.SetName(this, Placeholder);
    }

    private static UIElement Snapshot(string text)
    {
        if (text.Length == 0)
        {
            return new MovezText(Placeholder, MovezType.SettingsRow, Tokens.Text3);
        }
        return new Border
        {
            Background = new SolidColorBrush(SelectionGray),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new MovezText(text, MovezType.SettingsRow, Tokens.Text),
        };
    }

    private static TextBox Editable(string text, Action<string> changed)
    {
        var box = new TextBox
        {
            Text = text,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = TokenBrushes.Brush(Tokens.Text),
            CaretBrush = TokenBrushes.Brush(Tokens.Text),
            FontFamily = MovezFonts.Family,
            FontSize = MovezType.SettingsRow.Size,
            FontWeight = MovezFonts.Weight(MovezType.SettingsRow.Weight),
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, Placeholder);
        box.TextChanged += (_, _) => changed(box.Text);
        return box;
    }
}

/// <summary>
/// The bucket chips, in a row that shares out its width the way SwiftUI's HStack does when its
/// children do not fit: the least flexible child is offered its share first, and each takes what
/// it needs of the space left. A chip offered less than its label wraps the label onto a second
/// line, so the strength sheet's eleven chips fit as "SQ / T" on the Mac.
/// </summary>
public sealed class ChipRow : Panel
{
    private readonly double spacing;
    private readonly IReadOnlyList<double> flexibility;

    public ChipRow(double spacing, IReadOnlyList<UIElement> chips)
    {
        ArgumentNullException.ThrowIfNull(chips);
        this.spacing = spacing;
        foreach (var chip in chips)
        {
            Children.Add(chip);
        }
        labels = [.. chips.Select(Label)];
        flexibility = [.. labels.Select(Flexibility)];
        HorizontalAlignment = HorizontalAlignment.Left;
    }

    private readonly IReadOnlyList<string> labels;

    private static string Label(UIElement chip) => chip is Border { Child: MovezText text } ? text.Content : "";

    private static double TextWidth(string value)
    {
        var probe = new MovezText(value, MovezType.SettingsRow, Tokens.Text);
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }

    /// <summary>
    /// The label broken a character at a time to fit a width, as SwiftUI breaks a word that is
    /// wider than its line; WPF would cut it short with an ellipsis instead.
    /// </summary>
    private static string Wrapped(string label, double width)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var character in label)
        {
            if (line.Length > 0 && TextWidth(line + character) > width)
            {
                lines.Add(line);
                line = "";
            }
            line += character;
        }
        lines.Add(line);
        return string.Join("\n", lines);
    }

    /// <summary>Sets a chip's label for the width it is offered.</summary>
    private static void Fit(UIElement chip, string label, double offer)
    {
        if (chip is not Border { Child: MovezText current } border || label.Length == 0)
        {
            return;
        }
        var room = offer - border.Padding.Left - border.Padding.Right - border.BorderThickness.Left - border.BorderThickness.Right;
        var text = TextWidth(label) <= room ? label : Wrapped(label, room);
        if (current.Content != text)
        {
            var color = border.Background == Brushes.Transparent ? Tokens.Text2 : Tokens.Ink;
            border.Child = new MovezText(text, MovezType.SettingsRow, color);
        }
    }

    /// <summary>
    /// A chip's width at its ideal size less its width offered nothing, which SwiftUI sets one
    /// character to a line: the label's width less its widest character.
    /// </summary>
    private static double Flexibility(string label) =>
        label.Length == 0 ? 0 : TextWidth(label) - label.Select(character => TextWidth(character.ToString())).Max();

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = Children.Count;
        var total = Math.Max(0, count - 1) * spacing;
        var unbounded = new Size(double.PositiveInfinity, availableSize.Height);
        if (double.IsInfinity(availableSize.Width))
        {
            double width = total;
            double height = 0;
            for (var index = 0; index < count; index++)
            {
                var child = Children[index];
                Fit(child, labels[index], double.PositiveInfinity);
                child.Measure(unbounded);
                width += child.DesiredSize.Width;
                height = Math.Max(height, child.DesiredSize.Height);
            }
            return new Size(width, height);
        }
        var remaining = Math.Max(0, availableSize.Width - total);
        var order = Enumerable.Range(0, count).OrderBy(index => flexibility[index]).ToList();
        var left = count;
        double tallest = 0;
        foreach (var index in order)
        {
            var child = Children[index];
            var offer = remaining / left;
            Fit(child, labels[index], offer);
            child.Measure(new Size(offer, availableSize.Height));
            remaining = Math.Max(0, remaining - child.DesiredSize.Width);
            left -= 1;
            tallest = Math.Max(tallest, child.DesiredSize.Height);
        }
        var used = Children.Cast<UIElement>().Sum(child => child.DesiredSize.Width) + total;
        return new Size(Math.Min(used, availableSize.Width), tallest);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        foreach (UIElement child in Children)
        {
            var size = child.DesiredSize;
            var y = Math.Round((finalSize.Height - size.Height) / 2 * 2) / 2;
            child.Arrange(new Rect(x, y, size.Width, size.Height));
            x += size.Width + spacing;
        }
        return finalSize;
    }
}
