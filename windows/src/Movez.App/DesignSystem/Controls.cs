using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// The 38×22 switch used on every settings row. It is drawn rather than a system toggle, so it
/// names itself for screen readers: the setting it changes as its name and the state as its value.
/// </summary>
public sealed class MovezToggle : FrameworkElement
{
    public MovezToggle(string label, bool isOn, bool enabled = true, Action<bool>? changed = null)
    {
        Label = label;
        IsOn = isOn;
        IsEnabled = enabled;
        Changed = changed;
        Width = Tokens.Metric.Togglesize.Width;
        Height = Tokens.Metric.Togglesize.Height;
        Opacity = enabled ? 1 : 0.4;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(this, label);
        AutomationProperties.SetItemStatus(this, isOn ? "On" : "Off");
    }

    /// <summary>What a screen reader calls the switch: the row's label, or the movement it includes.</summary>
    public string Label { get; }

    public bool IsOn { get; private set; }

    public Action<bool>? Changed { get; }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Flip();
    }

    /// <summary>Turns the switch over, as a click, Space or UI Automation's Toggle does.</summary>
    public void Flip()
    {
        if (!IsEnabled)
        {
            return;
        }
        IsOn = !IsOn;
        AutomationProperties.SetItemStatus(this, IsOn ? "On" : "Off");
        InvalidateVisual();
        Changed?.Invoke(IsOn);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == KeyboardAccess.NavigableProperty)
        {
            Focusable = (bool)e.NewValue;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (!e.Handled && KeyboardAccess.Presses(e.Key))
        {
            e.Handled = true;
            Flip();
        }
    }

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new MovezToggleAutomationPeer(this);

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var width = Tokens.Metric.Togglesize.Width;
        var height = Tokens.Metric.Togglesize.Height;
        drawingContext.DrawRoundedRectangle(TokenBrushes.Brush(IsOn ? Tokens.Accent : Tokens.ToggleOffTrack), null,
            new Rect(0, 0, width, height), height / 2, height / 2);
        var knob = (height - 6) / 2;
        var centreX = IsOn ? width - 3 - knob : 3 + knob;
        drawingContext.DrawEllipse(TokenBrushes.Brush(IsOn ? Tokens.Ink : Tokens.Text2), null, new Point(centreX, height / 2), knob, knob);
    }
}

/// <summary>The preset and difficulty pickers: capsule segments on a tinted capsule.</summary>
public sealed class SegmentedControl : CapsuleBorder
{
    public SegmentedControl(IReadOnlyList<(string Value, string Label)> options, string selection, Action<string>? select = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        Background = TokenBrushes.Brush(Tokens.AccentTintSegmented);
        Padding = new Thickness(3);
        var segments = options.Select(option =>
        {
            var selected = option.Value == selection;
            var segment = new PressableCapsule(() => select?.Invoke(option.Value))
            {
                Background = selected ? TokenBrushes.Brush(Tokens.Accent) : Brushes.Transparent,
                Padding = new Thickness(14, 6, 14, 6),
                Child = new MovezText(option.Label, MovezType.Segment, selected ? Tokens.Ink : Tokens.Text2, TextAlignment.Center),
            };
            AutomationProperties.SetName(segment, option.Label);
            return (UIElement)segment;
        }).ToArray();
        Child = StackView.H(0, StackAlignment.Center, segments);
    }
}

/// <summary>An equipment chip.</summary>
public sealed class Chip : PressableCapsule
{
    public Chip(string label, bool selected, Action? action = null)
        : base(action)
    {
        Background = selected ? TokenBrushes.Brush(Tokens.Accent) : Brushes.Transparent;
        if (!selected)
        {
            BorderBrush = TokenBrushes.Brush(Tokens.SecondaryBorder);
            BorderThickness = new Thickness(1.5);
        }
        var inset = selected ? 0 : 1.5;
        Padding = new Thickness(14 - inset, 7 - inset, 14 - inset, 7 - inset);
        Child = new MovezText(label, MovezType.SettingsRow, selected ? Tokens.Ink : Tokens.Text2);
        AutomationProperties.SetName(this, label);
    }
}

/// <summary>The outlined select field used for Focus and "Count me away after".</summary>
public sealed class SelectField : Border
{
    public SelectField(
        IReadOnlyList<(string Value, string Label)> options,
        string selection,
        Action<string>? select = null,
        double minWidth = 160,
        string accessibilityName = "")
    {
        ArgumentNullException.ThrowIfNull(options);
        var label = options.FirstOrDefault(option => option.Value == selection).Label ?? "";
        CornerRadius = new CornerRadius(Tokens.Radius.Select);
        BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder);
        BorderThickness = new Thickness(1);
        Width = minWidth;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Background = Brushes.Transparent;

        var chevron = new SymbolView(Symbol.ChevronUpChevronDown, 9, MovezFontWeight.Semibold, Tokens.Text3)
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12 - 1, 0),
            IsHitTestVisible = false,
        };
        // The Mac's menu label is a control 16 pt tall, so the field is 30 pt, not the text's 32.
        FrameworkElement text = TokenBrushes.Space == TokenBrushes.PaintSpace.GenericRgb
            ? SnapshotLabel(label)
            : new MovezText(label, MovezType.SettingsRow, Tokens.Text) { VerticalAlignment = VerticalAlignment.Center };
        text.Margin = new Thickness(12 - 1, 0, 30 - 1, 0);
        text.HorizontalAlignment = HorizontalAlignment.Left;
        var labelBox = new Grid { Height = LabelHeight, Margin = new Thickness(0, 7 - 1, 0, 7 - 1), ClipToBounds = false };
        labelBox.Children.Add(text);
        var grid = new Grid();
        grid.Children.Add(labelBox);
        grid.Children.Add(chevron);
        Child = grid;

        var menu = new ContextMenu();
        foreach (var option in options)
        {
            var item = new MenuItem { Header = option.Label };
            item.Click += (_, _) => select?.Invoke(option.Value);
            menu.Items.Add(item);
        }
        ContextMenu = menu;
        MouseLeftButtonUp += (_, _) => Open();
        // Space, Enter or Alt+Down open the menu from the keyboard, as they open a system combo box;
        // the menu itself then takes the arrow keys.
        KeyDown += (_, e) =>
        {
            if (KeyboardAccess.Presses(e.Key) || (e.Key == Key.System && e.SystemKey == Key.Down))
            {
                e.Handled = true;
                Open();
            }
        };
        AutomationProperties.SetName(this, string.IsNullOrEmpty(accessibilityName) ? label : accessibilityName);
        AutomationProperties.SetItemStatus(this, label);
    }

    private void Open()
    {
        ContextMenu.PlacementTarget = this;
        ContextMenu.IsOpen = true;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == KeyboardAccess.NavigableProperty)
        {
            Focusable = (bool)e.NewValue;
        }
    }

    /// <summary>The height of the menu control that carries the label on the Mac.</summary>
    private const double LabelHeight = 16;

    /// <summary>
    /// The label as the Mac's offscreen snapshots draw it. A menu rendered outside a window keeps
    /// AppKit's light-appearance label, black at 85 % in the 13 pt system face, inset 3 pt further
    /// than its padding; the app on screen shows the label in the design's own text style.
    /// </summary>
    private static TextBlock SnapshotLabel(string label) => new()
    {
        Text = label,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = 13,
        Foreground = new SolidColorBrush(Color.FromArgb(217, 0, 0, 0)),
        Padding = new Thickness(3, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };
}

/// <summary>The deferred-break explanation on the heads-up panel. It spans its panel, so it never reads as another button.</summary>
public sealed class InfoBadge : Border
{
    public InfoBadge(string text)
    {
        CornerRadius = new CornerRadius(Tokens.Radius.Badge);
        Background = TokenBrushes.Brush(Tokens.AccentTintBadge);
        Padding = Layout.Insets(8, 12, 8, 12);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
        var dot = new Ellipse { Width = 7, Height = 7, Fill = TokenBrushes.Brush(Tokens.Warn) };
        Child = StackView.H(8, StackAlignment.Center, dot, new MovezText(text, MovezType.Badge, Tokens.Text2));
    }
}

/// <summary>The uppercase accent label at the head of each settings section.</summary>
public static class SectionLabel
{
    public static MovezText Make(string text) => new(text, MovezType.SectionLabel, Tokens.Accent);
}

/// <summary>One row of the tray dropdown: a title, and an optional shortcut or chevron at its end.</summary>
public sealed class MenuRow : PressableCapsule
{
    public MenuRow(string title, bool highlighted = false, bool dimmed = false, Action? action = null, UIElement? trailing = null)
        : base(action, pressedOpacity: 1)
    {
        CornerRadius = new CornerRadius(Tokens.Radius.Row);
        Background = highlighted ? TokenBrushes.Brush(Tokens.AccentTint) : Brushes.Transparent;
        Padding = new Thickness(10, 7, 10, 7);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        var dock = new DockPanel { LastChildFill = true };
        if (trailing is not null)
        {
            DockPanel.SetDock(trailing, Dock.Right);
            if (trailing is FrameworkElement element)
            {
                element.VerticalAlignment = VerticalAlignment.Center;
                element.Margin = new Thickness(8, 0, 0, 0);
            }
            dock.Children.Add(trailing);
        }
        dock.Children.Add(new MovezText(title, MovezType.MenuRow, dimmed ? Tokens.Text3 : Tokens.Text)
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        });
        Child = dock;
        // The trailing shortcut or chevron is decoration; the row is its title.
        AutomationProperties.SetName(this, title);
    }

    // A row keeps its 7 pt corners rather than becoming a capsule.
    protected override bool FollowsHeight => false;
}

/// <summary>The keyboard shortcut shown at the right of a menu row.</summary>
public static class MenuShortcut
{
    public static MovezText Make(string text) => new(text, MovezType.MenuSecondary, Tokens.Text3);
}

/// <summary>A 1 pt divider.</summary>
public static class MovezDivider
{
    public static Rectangle Make(MovezColor? color = null) => new()
    {
        Height = 1,
        Fill = TokenBrushes.Brush(color ?? Tokens.Rule),
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };
}
