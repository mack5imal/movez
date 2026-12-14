using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Movez.App.DesignSystem;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Debug;

/// <summary>
/// Every primitive in every state, on one page: the port of Swift's <c>GalleryView</c>.
/// </summary>
/// <remarks>
/// It exists so a change to a token or a control can be seen rather than argued about, and so the
/// snapshot comparison has something to prove itself against before any real screen exists. The
/// layout follows the Swift view stack for stack, with the same gaps and paddings; its data (strip
/// rows, small discs, swatches, samples) is the core's <see cref="GalleryView"/>.
/// </remarks>
public static class Gallery
{
    public static FrameworkElement Build(GalleryInputs? inputs = null)
    {
        var state = inputs ?? new GalleryInputs();
        var page = StackView.V(34, StackAlignment.Start,
            new MovezText("Movez design system", MovezType.PanelTitle, Tokens.Text),
            Colours(),
            TypeScale(),
            Buttons(),
            Discs(),
            Strips(),
            Panels(),
            Controls(state));
        return new Border
        {
            Background = TokenBrushes.Brush(Tokens.PanelSolid),
            Child = Layout.Frame(Layout.Pad(page, new Thickness(40)), width: 1400),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
    }

    private static StackView Section(string title, UIElement content) =>
        StackView.V(16, StackAlignment.Start, SectionLabel.Make(title), content);

    private static StackView Colours() => Section("Colours", StackView.H(14, StackAlignment.Start,
        [.. GalleryView.Swatches.Select(swatch => (UIElement)StackView.V(6, StackAlignment.Start,
            new Grid
            {
                Width = 116,
                Height = 60,
                Children =
                {
                    new Rectangle { Fill = TokenBrushes.Brush(swatch.Color), RadiusX = 8, RadiusY = 8 },
                    new Border
                    {
                        BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                    },
                },
            },
            new MovezText(swatch.Name, MovezType.MenuSecondary, Tokens.Text2),
            new MovezText(swatch.Label, MovezType.MenuSecondary, Tokens.Text3)))]));

    private static StackView TypeScale() => Section("Type — Manrope", StackView.V(12, StackAlignment.Start,
        [.. MovezType.All.Take(17).Select(entry => (UIElement)StackView.H(20, StackAlignment.FirstTextBaseline,
            Layout.Frame(new MovezText(entry.Name, MovezType.MenuSecondary, Tokens.Text3), width: 150),
            new MovezText(GalleryView.Sample(entry.Name), GalleryView.Capped(entry.Style), Tokens.Text)))]));

    private static StackView Buttons() => Section("Buttons", StackView.V(22, StackAlignment.Start,
        StackView.H(12, StackAlignment.Center,
            new MovezButton("Back to work", ButtonKind.Primary, ButtonSize.Overlay),
            new MovezButton("Snooze 5 min", ButtonKind.AccentOutline, ButtonSize.Overlay),
            new MovezButton("Secondary", ButtonKind.Secondary, ButtonSize.Overlay),
            new MovezButton("Skip · 1 today", ButtonKind.Link, linkColor: Tokens.Text3, linkStyle: MovezType.HelperLink)),
        StackView.H(12, StackAlignment.Center,
            new MovezButton("Start now", ButtonKind.Primary),
            new MovezButton("Snooze 5 min", ButtonKind.Secondary),
            new MovezButton("Done", ButtonKind.AccentOutline, ButtonSize.Panel),
            new MovezButton("Skip · 1 today", ButtonKind.Link),
            new MovezButton("Skip · disabled 3 s", ButtonKind.Link, disabled: true))));

    private static StackView Discs() => Section("Timer disc", StackView.V(26, StackAlignment.Start,
        StackView.H(26, StackAlignment.Center,
            DiscSample("progress 0", new TimerDisc(190, 0, "1:00", "NEXT →")),
            DiscSample("progress 0.5", new TimerDisc(190, 0.5, "0:30", "NEXT →")),
            DiscSample("progress 1", new TimerDisc(190, 1, "0:00", "NEXT →")),
            DiscSample("half share /side", new TimerDisc(190, 0.6, "0:19", "THEN RIGHT", new TimerDiscMode.HalfShare(0))),
            DiscSample("half share · right", new TimerDisc(190, 0.4, "0:11", null, new TimerDiscMode.HalfShare(1)))),
        StackView.H(40, StackAlignment.Center,
            DiscSample("panel 64", GalleryView.PanelDiscSample),
            DiscSample("menu 40 · sitting", GalleryView.MenuDiscSample),
            DiscSample("menu 40 · paused", new TimerDisc(40, 0, "", null, new TimerDiscMode.Dashed(), NumeralStyle: MovezType.MenuDisc)),
            DiscSample("menu 40 · off hours", new TimerDisc(40, 0, "", null, new TimerDiscMode.Empty(), NumeralStyle: MovezType.MenuDisc)))));

    private static StackView DiscSample(string title, TimerDisc disc)
    {
        var sample = StackView.V(10, StackAlignment.Center, new TimerDiscView(disc), new MovezText(title, MovezType.MenuSecondary, Tokens.Text3));
        sample.Width = 160;
        sample.HorizontalAlignment = HorizontalAlignment.Left;
        return sample;
    }

    private static StackView Strips() => Section("Sequence strip", StackView.V(26, StackAlignment.Start,
        [.. GalleryView.StripSamples.Select(sample => (UIElement)Labelled(sample.Label,
            new SequenceStripView(new SequenceStrip(sample.Items) { AllAccent = sample.AllAccent })))]));

    private static StackView Labelled(string title, UIElement content)
    {
        var stack = StackView.V(8, StackAlignment.Start, new MovezText(title, MovezType.MenuSecondary, Tokens.Text3), content);
        stack.Width = 900;
        stack.HorizontalAlignment = HorizontalAlignment.Left;
        return stack;
    }

    private static StackView Panels()
    {
        var heading = StackView.H(14, StackAlignment.Start,
            new TimerDiscView(new TimerDisc(64, 0.7, "1:00", null)),
            StackView.V(5, StackAlignment.Start,
                new MovezText("MOVEMENT BREAK", MovezType.EyebrowPanel, Tokens.Accent),
                new MovezText("Movement break in a minute", MovezType.PanelTitle),
                new MovezText("Five minutes, five movements.", MovezType.PanelBody, Tokens.Text2)));
        var panel = new PanelShell(
        [
            heading,
            new InfoBadge("Sitting for 1 h 35 m · break waited for your call"),
            StackView.H(12, StackAlignment.Center,
                new MovezButton("Start now", ButtonKind.Primary),
                new MovezButton("Snooze 5 min", ButtonKind.Secondary),
                new MovezButton("Skip · 1 today", ButtonKind.Link)),
        ]);

        var dot = new Ellipse { Width = 10, Height = 10, Fill = TokenBrushes.Brush(Tokens.Accent), Margin = new Thickness(0, 4, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        var button = new MovezButton("I was sitting", ButtonKind.Secondary) { VerticalAlignment = VerticalAlignment.Top };
        // The spacer's 8 pt minimum plus the stack's two 10 pt gaps either side of it.
        button.Margin = new Thickness(28, 0, 0, 0);
        var words = StackView.V(2, StackAlignment.Start,
            new MovezText("Away 7 min · break timer reset", MovezType.ToastTitle),
            new MovezText("Next break at 14:02", MovezType.ToastBody, Tokens.Text2));
        words.HorizontalAlignment = HorizontalAlignment.Stretch;
        var toastRow = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(dot, Dock.Left);
        DockPanel.SetDock(button, Dock.Right);
        toastRow.Children.Add(dot);
        toastRow.Children.Add(button);
        toastRow.Children.Add(words);
        var toast = new ToastShell(toastRow, remaining: 0.5);

        return Section("Panel and toast", StackView.H(28, StackAlignment.Start, panel, toast));
    }

    private static StackView Controls(GalleryInputs state)
    {
        var menu = new Border
        {
            Width = Tokens.Metric.MenuWidth + 12,
            // SwiftUI's 6 pt padding, less the 1 pt border WPF draws inside it.
            Padding = new Thickness(5),
            CornerRadius = new CornerRadius(Tokens.Radius.Menu),
            Background = TokenBrushes.Brush(Tokens.PanelMenu),
            BorderBrush = TokenBrushes.Brush(Tokens.PanelBorder),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = StretchedRows(
                new MenuRow("Take a break now", highlighted: true),
                new MenuRow("Make due in", trailing: MenuShortcut.Make("▸")),
                new MenuRow("Take a break now", dimmed: true),
                new MenuRow("Settings…", trailing: MenuShortcut.Make("⌘,"))),
        };

        return Section("Controls", StackView.V(20, StackAlignment.Start,
            StackView.H(26, StackAlignment.Center,
                new MovezToggle("On", state.ToggleOn),
                new MovezToggle("Off", state.ToggleOff),
                new MovezToggle("Disabled", state.ToggleOff, enabled: false),
                new SegmentedControl([("25/5", "25/5"), ("55/5", "55/5"), ("85/5", "85/5"), ("Custom", "Custom")], state.Preset),
                new SelectField([("None", "None"), ("More upper back", "More upper back")], state.Focus)),
            StackView.H(12, StackAlignment.Center,
                new Chip("Band", selected: true),
                new Chip("Kettlebell or dumbbell", selected: false),
                new Chip("Roller", selected: false),
                new Chip("Ball", selected: true),
                SectionLabel.Make("Schedule")),
            menu));
    }

    /// <summary>A two-point-gapped column whose rows span it, as the menu's rows do.</summary>
    private static StackView StretchedRows(params UIElement[] rows)
    {
        foreach (var row in rows.OfType<FrameworkElement>())
        {
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        var column = StackView.V(2, StackAlignment.Start, rows);
        column.HorizontalAlignment = HorizontalAlignment.Stretch;
        return column;
    }
}
