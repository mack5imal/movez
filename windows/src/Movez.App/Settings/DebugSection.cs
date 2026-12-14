using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.Signals;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// The debug tools, behind the settings footer's disclosure: a faster clock, the signals on a
/// switch, and a window into the scheduler. The port of Swift's <c>DebugSection</c>.
/// </summary>
public static class DebugSection
{
    /// <summary>Tall enough to read a dozen transitions without swallowing the window.</summary>
    public const double InspectorHeight = 260;

    public static FrameworkElement Build(DebugState state, DebugActions actions, ViewMemory memory)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(memory);
        var parts = new UIElement[]
        {
            new SettingsRow("Time scale", Options.Segmented(DebugState.TimeScaleOptions, state.TimeScale, actions.SetTimeScale)),
            Labelled("Signals", new InjectorGrid(DebugState.SignalInjectors, actions.Fire)),
            Labelled("Scheduler", new InjectorGrid(DebugState.SchedulerActions, actions.Fire)),
            StateInspectorView.Build(state, memory),
        };
        foreach (var part in parts)
        {
            ((FrameworkElement)part).HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        return StackView.V(12, StackAlignment.Start, parts);
    }

    private static StackView Labelled(string label, FrameworkElement content)
    {
        content.HorizontalAlignment = HorizontalAlignment.Stretch;
        return StackView.V(8, StackAlignment.Start, new MovezText(label, MovezType.SettingsRow), content);
    }
}

/// <summary>
/// The injector buttons, wrapped onto as many rows as they need: SwiftUI's adaptive grid of 150 to
/// 220 pt columns, 8 pt apart, each button at the leading edge of its cell.
/// </summary>
public sealed class InjectorGrid : Panel
{
    /// <summary>Wide enough for "Fire full break now" at 13 pt.</summary>
    private const double MinimumColumn = 150;
    private const double MaximumColumn = 220;
    private const double Spacing = 8;

    public InjectorGrid(IReadOnlyList<SignalInjector> injectors, Action<SignalInjector> fire)
    {
        ArgumentNullException.ThrowIfNull(injectors);
        ArgumentNullException.ThrowIfNull(fire);
        foreach (var injector in injectors)
        {
            Children.Add(new MovezButton(injector.Label(), ButtonKind.Secondary, action: () => fire(injector)));
        }
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
    }

    private static (int Count, double Width) Columns(double width)
    {
        var count = Math.Max(1, (int)Math.Floor((width + Spacing) / (MinimumColumn + Spacing)));
        var column = Math.Min(MaximumColumn, (width - Spacing * (count - 1)) / count);
        return (count, column);
    }

    private IEnumerable<IReadOnlyList<UIElement>> Rows(int count) =>
        InternalChildren.Cast<UIElement>().Chunk(count);

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 3 * MinimumColumn + 2 * Spacing : availableSize.Width;
        var (count, column) = Columns(width);
        var height = 0.0;
        var rows = 0;
        foreach (var row in Rows(count))
        {
            var tallest = 0.0;
            foreach (var child in row)
            {
                child.Measure(new Size(column, double.PositiveInfinity));
                tallest = Math.Max(tallest, child.DesiredSize.Height);
            }
            height += tallest;
            rows++;
        }
        height += Math.Max(0, rows - 1) * Spacing;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (count, column) = Columns(finalSize.Width);
        var y = 0.0;
        foreach (var row in Rows(count))
        {
            var tallest = row.Max(child => child.DesiredSize.Height);
            for (var index = 0; index < row.Count; index++)
            {
                var child = row[index];
                var x = index * (column + Spacing);
                child.Arrange(new Rect(x, y + (tallest - child.DesiredSize.Height) / 2, child.DesiredSize.Width, child.DesiredSize.Height));
            }
            y += tallest + Spacing;
        }
        return finalSize;
    }
}

/// <summary>
/// The scheduler, as it stands. A model-driven view, not a log: what it shows is the snapshot the
/// scheduler is actually holding. The port of Swift's <c>StateInspectorView</c>.
/// </summary>
public static class StateInspectorView
{
    /// <summary>
    /// The Mac sets the inspector in SF Mono, which Windows does not have; Consolas is the
    /// monospaced face every Windows install carries.
    /// </summary>
    public static readonly FontFamily Monospaced = new("Consolas");

    /// <summary>SF Mono's line pitch at 11 pt, as the Mac's snapshot measures it.</summary>
    public const double LineHeight = 14;

    public static FrameworkElement Build(DebugState state, ViewMemory memory)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(memory);
        var text = new TextBlock
        {
            Text = state.InspectorText,
            FontFamily = Monospaced,
            FontSize = 11,
            Foreground = TokenBrushes.Brush(Tokens.Text2),
            LineHeight = LineHeight,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Margin = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var scroll = new ScrollArea(text, memory.Offset("inspector"), offset => memory.Remember("inspector", offset));
        var shape = new RoundedClipGrid(Tokens.Radius.Select) { Height = DebugSection.InspectorHeight, HorizontalAlignment = HorizontalAlignment.Stretch };
        shape.Children.Add(new Border
        {
            Background = TokenBrushes.Brush(Tokens.Ink.Opacity(0.45)),
            Child = scroll,
        });
        shape.Children.Add(new Border
        {
            BorderBrush = TokenBrushes.Brush(Tokens.RuleSettings),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Tokens.Radius.Select),
            IsHitTestVisible = false,
        });
        return shape;
    }
}
