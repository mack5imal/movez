using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.App.MenuBar;

/// <summary>
/// The tray flyout: a header that repeats what the icon says, the actions for whatever the
/// scheduler is currently doing, today's numbers, and the two rows every app is expected to have.
/// The port of Swift's <c>MenuBarView</c>.
/// </summary>
/// <remarks>
/// "Make due in" and "Pause for" expand inline instead of flying out, and the mode row is a plain
/// inline control rather than a menu, as on the Mac. Every mode shares this view; what differs by
/// mode arrives as plain values in the state (the header subtitle, the selected segment, the
/// icon's glyph). The measurements are the Swift view's, which follow the handoff's "Menu-bar
/// dropdown" section.
/// </remarks>
public static class MenuBarView
{
    /// <summary>The dropdown's padding inside its rounded panel.</summary>
    public const double Inset = 6;

    public static FrameworkElement Build(MenuBarState state, MenuBarActions? actions = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var act = actions ?? new MenuBarActions();
        var content = StackView.V(0, StackAlignment.Start);
        content.Children.Add(Header(state));
        content.Children.Add(Stretched(MovezDivider.Make(), new Thickness(0, 0, 0, 6)));
        content.Children.Add(ModeRow(state, act));
        content.Children.Add(Divider());
        var rows = state.Rows;
        for (var index = 0; index < rows.Count; index++)
        {
            foreach (var element in Row(state, act, rows[index], index == 0))
            {
                content.Children.Add(element);
            }
        }
        content.Children.Add(Divider());
        content.Children.Add(StatsBlock(state));
        content.Children.Add(Divider());
        content.Children.Add(new MenuRow("Settings…", action: act.OpenSettings, trailing: MenuShortcut.Make(MenuShortcutSpec.Settings.Label)));
        content.Children.Add(new MenuRow("Quit Movez", action: act.Quit, trailing: MenuShortcut.Make(MenuShortcutSpec.Quit.Label)));
        return Shell(content);
    }

    /// <summary>
    /// The dropdown's rounded panel. The border is stroked inside the edge and takes no room from
    /// the content, as SwiftUI's <c>strokeBorder</c> overlay does, so the padding is measured from
    /// the panel's edge.
    /// </summary>
    public static FrameworkElement Shell(UIElement content)
    {
        var shell = new Grid
        {
            Width = Tokens.Metric.MenuWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        shell.Children.Add(new Border
        {
            Background = TokenBrushes.Brush(Tokens.PanelMenu),
            BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Tokens.Radius.Menu),
        });
        shell.Children.Add(new Border { Padding = new Thickness(Inset), Child = content });
        return shell;
    }

    private static Border Header(MenuBarState state)
    {
        var disc = new TimerDiscView(new TimerDisc(
            Tokens.Metric.MenuDisc,
            state.DiscProgress,
            state.DiscNumerals,
            null,
            state.DiscMode,
            NumeralStyle: MovezType.MenuDisc))
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        var words = StackView.V(2, StackAlignment.Start, new MovezText(state.Title, MovezType.MenuTitle));
        if (state.Subtitle.Length > 0)
        {
            words.Children.Add(new MovezText(state.Subtitle, MovezType.MenuSecondary, Tokens.Text2));
        }
        words.VerticalAlignment = VerticalAlignment.Center;
        // SwiftUI's HStack puts its 12 pt spacing before the trailing Spacer as well, even at the
        // spacer's zero minimum length, so the words are offered 12 pt less than the row has left.
        words.Margin = new Thickness(0, 0, 12, 0);
        // A dock rather than a horizontal stack, so the words are offered only the width the disc
        // leaves and the subtitle wraps there, as it does in SwiftUI's HStack.
        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(disc, Dock.Left);
        dock.Children.Add(disc);
        dock.Children.Add(words);
        return Stretched(dock, Layout.Insets(10, 10, 12, 10));
    }

    /// <summary>
    /// One click switches mode. The selection is the state's, never the control's own, so the row
    /// keeps showing the mode actually in use until a first switch to Strength is confirmed.
    /// </summary>
    private static Border ModeRow(MenuBarState state, MenuBarActions actions) => Stretched(
        new ModeSegmentedControlView(state.Modes, state.BreakMode.RawValue(), ModeSegmentedControl.Variant.Dropdown, actions.SelectMode),
        Layout.Insets(2, 4, 4, 4));

    private static Border Divider() => Stretched(MovezDivider.Make(), new Thickness(6, 4, 6, 4));

    /// <summary>
    /// The first row is the one the eye should land on, except "Take a break now" while paused,
    /// which is quiet but never unavailable: a break the user asks for always happens.
    /// </summary>
    private static IEnumerable<FrameworkElement> Row(MenuBarState state, MenuBarActions actions, MenuBarRow row, bool first)
    {
        switch (row)
        {
            case MenuBarRow.TakeBreak:
                yield return new MenuRow(MenuBarState.TakeBreakLabel, highlighted: first && !state.TakeBreakDimmed,
                    dimmed: state.TakeBreakDimmed, action: actions.TakeBreakNow);
                break;
            case MenuBarRow.MakeDue:
                yield return MakeDueRow(actions);
                break;
            case MenuBarRow.PauseFor:
                yield return new MenuRow("Pause for", highlighted: first, action: actions.TogglePauseOptions, trailing: Chevron.Make());
                if (state.PauseExpanded)
                {
                    yield return PillRow.Make(PauseOptionExtensions.AllCases, actions.Pause);
                }
                break;
            case MenuBarRow.EndSession:
                yield return new MenuRow("End session", highlighted: first, action: actions.EndSession);
                break;
            case MenuBarRow.Resume:
                yield return new MenuRow("Resume now", highlighted: true, action: actions.Resume);
                break;
            case MenuBarRow.ExtendPause:
                yield return new MenuRow("Extend pause", action: actions.ToggleExtendOptions, trailing: Chevron.Make());
                if (state.ExtendExpanded)
                {
                    yield return PillRow.Make(PauseOptionExtensions.Extendable, actions.ExtendPause);
                }
                break;
            case MenuBarRow.StartSession:
                yield return new MenuRow("Start a session now", highlighted: true, action: actions.StartSession);
                break;
        }
    }

    /// <summary>"Make due in    5 · 10 · 15 · 30 min ▸": each number is its own target, because the row as a whole has nothing to do.</summary>
    private static Border MakeDueRow(MenuBarActions actions)
    {
        var minutes = StackView.H(4, StackAlignment.Center);
        for (var index = 0; index < MenuBarState.MakeDueMinutes.Count; index++)
        {
            var value = MenuBarState.MakeDueMinutes[index];
            if (index > 0)
            {
                minutes.Children.Add(new MovezText("·", MovezType.MenuSecondary, Tokens.Text3));
            }
            var label = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // MinuteStepStyle: the number turns the accent while pressed and is Text3 at rest.
            PressableCapsule? step = null;
            step = new PressableCapsule(() => actions.MakeDue(value), pressedOpacity: 1)
            {
                Background = Brushes.Transparent,
                Child = new MovezText(label, MovezType.MenuSecondary, Tokens.Text3),
                PressedChanged = pressed =>
                    step!.Child = new MovezText(label, MovezType.MenuSecondary, pressed ? Tokens.Accent : Tokens.Text3),
            };
            AutomationProperties.SetName(step, $"{value} min");
            minutes.Children.Add(step);
        }
        minutes.Children.Add(new MovezText("min", MovezType.MenuSecondary, Tokens.Text3));

        var chevron = Chevron.Make();
        chevron.Margin = new Thickness(8, 0, 0, 0);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        minutes.Margin = new Thickness(8, 0, 0, 0);
        minutes.VerticalAlignment = VerticalAlignment.Center;
        var title = new MovezText("Make due in", MovezType.MenuRow) { VerticalAlignment = VerticalAlignment.Center };

        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(chevron, Dock.Right);
        DockPanel.SetDock(minutes, Dock.Right);
        dock.Children.Add(chevron);
        dock.Children.Add(minutes);
        dock.Children.Add(title);
        var row = Stretched(dock, new Thickness(10, 7, 10, 7));
        AutomationProperties.SetName(row, $"Make due in {MenuBarState.MakeDueSummary}");
        return row;
    }

    private static Border StatsBlock(MenuBarState state)
    {
        var stack = StackView.V(3, StackAlignment.Start,
            new MovezText(state.Stats, MovezType.MenuSecondary, Tokens.Text2),
            new MovezText(state.LongestBout, MovezType.MenuSecondary, Tokens.Text3));
        if (state.StorageWarning is { } warning)
        {
            stack.Children.Add(new MovezText(warning, MovezType.MenuSecondary, Tokens.Warn));
        }
        return Stretched(stack, new Thickness(10, 4, 10, 4));
    }

    /// <summary>Padding around a child that spans the dropdown's width, as its rows and dividers do.</summary>
    internal static Border Stretched(UIElement child, Thickness padding) => new()
    {
        Child = child,
        Padding = padding,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Top,
    };
}

/// <summary>The "▸" that says a row has more behind it: SF Symbols' chevron.right at 9 pt semibold.</summary>
/// <remarks>
/// An SF Symbol's image is wider than its ink, by about 2.5 pt before the stroke and 1.5 pt after
/// at this size (measured on the Mac's menu snapshots), and SwiftUI lays the row out with the
/// image's width, so the drawn chevron carries the same side bearings.
/// </remarks>
public static class Chevron
{
    public static Border Make() => new()
    {
        Padding = new Thickness(2.5, 0, 1.5, 0),
        Child = new SymbolView(Symbol.ChevronRight, 9, MovezFontWeight.Semibold, Tokens.Text3),
    };
}

/// <summary>The pause lengths, revealed under the row that offers them.</summary>
public static class PillRow
{
    public static FrameworkElement Make(IReadOnlyList<PauseOption> options, Action<PauseOption> action)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(action);
        var row = StackView.H(6, StackAlignment.Center);
        foreach (var option in options)
        {
            // PausePillStyle: the pill fills with the accent and its label turns ink while pressed.
            PressableCapsule? pill = null;
            pill = new PressableCapsule(() => action(option), pressedOpacity: 1)
            {
                Background = TokenBrushes.Brush(Tokens.AccentTintSegmented),
                Padding = new Thickness(9, 4, 9, 4),
                Child = new MovezText(option.Label(), MovezType.MenuSecondary, Tokens.Text2),
                PressedChanged = pressed =>
                {
                    pill!.Background = TokenBrushes.Brush(pressed ? Tokens.Accent : Tokens.AccentTintSegmented);
                    pill.Child = new MovezText(option.Label(), MovezType.MenuSecondary, pressed ? Tokens.Ink : Tokens.Text2);
                },
            };
            AutomationProperties.SetName(pill, option.Label());
            row.Children.Add(pill);
        }
        return MenuBarView.Stretched(row, new Thickness(10, 4, 10, 4));
    }
}

/// <summary>
/// The dropdown while the health and safety notice waits to be accepted: nothing is running yet,
/// so all it can do is bring the notice back or quit. The port of Swift's <c>NoticePendingMenu</c>.
/// </summary>
public static class NoticePendingMenu
{
    public const string Prompt = "Accept the health and safety notice to start.";

    public static FrameworkElement Build(Action? showNotice = null, Action? quit = null)
    {
        var content = StackView.V(2, StackAlignment.Start,
            MenuBarView.Stretched(new MovezText(Prompt, MovezType.MenuSecondary, Tokens.Text2), new Thickness(10, 8, 10, 8)),
            new MenuRow("Show notice", highlighted: true, action: showNotice),
            new MenuRow("Quit Movez", action: quit, trailing: MenuShortcut.Make(MenuShortcutSpec.Quit.Label)));
        return MenuBarView.Shell(content);
    }
}
