using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Movez.App.DesignSystem;
using Movez.App.Settings;
using Movez.Core.Notice;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Notice;

namespace Movez.App.Notice;

/// <summary>
/// The health and safety notice in a window of its own: the full text scrolling between a title
/// bar and a footer with the buttons, in the settings window's palette. The port of Swift's
/// <c>NoticeScreen</c>.
/// </summary>
public sealed class NoticeScreen : Border
{
    public const double ScreenWidth = 720;
    public const double DefaultHeight = 760;

    /// <summary>How far the disabled agree button's label is dimmed inside its faded capsule.</summary>
    private const double DisabledLabelOpacity = 0.5;

    private readonly NoticeViewModel viewModel;
    private readonly ViewMemory memory = new();

    /// <param name="viewModel">The notice and what has been done with it.</param>
    /// <param name="height">
    /// The design's height, or less on a display too short for it: the text scrolls, and the
    /// footer with its buttons must always be on screen, because nothing else in the app works
    /// until the notice is accepted.
    /// </param>
    public NoticeScreen(NoticeViewModel viewModel, double height = DefaultHeight)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        this.viewModel = viewModel;
        Width = ScreenWidth;
        Height = height;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Background = TokenBrushes.Brush(Tokens.PanelSolid);
        Rebuild();
        viewModel.PropertyChanged += OnChanged;
    }

    /// <summary>How tall the window can be on a display whose working area is <paramref name="visible"/> tall.</summary>
    public static double HeightFitting(double? visible) =>
        visible is { } working ? Math.Max(360, Math.Min(DefaultHeight, working - 40)) : DefaultHeight;

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Rebuild);

    private void Rebuild()
    {
        var column = new Grid();
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var title = SettingsScreen.TitleBar("Health, safety and terms");
        var text = Layout.Pad(NoticeText.Build(viewModel.Notice, viewModel.VersionLine), new Thickness(40, 28, 40, 28));
        text.HorizontalAlignment = HorizontalAlignment.Stretch;
        var scroll = new ScrollArea(text, memory.Offset("notice"), offset =>
        {
            memory.Remember("notice", offset);
            ReportEnd();
        });
        // The end is reported once it has scrolled into view, as the Mac's lazy stack makes its
        // sentinel appear; a notice short enough to fit is read as soon as it is laid out.
        scroll.LayoutUpdated += (_, _) => ReportEnd();
        this.scroll = scroll;
        var footer = Footer();
        Grid.SetRow(scroll, 1);
        Grid.SetRow(footer, 2);
        column.Children.Add(title);
        column.Children.Add(scroll);
        column.Children.Add(footer);
        Child = column;
    }

    private ScrollArea? scroll;

    private void ReportEnd()
    {
        if (viewModel.ReachedEnd || scroll is null || scroll.Viewport <= 0)
        {
            return;
        }
        if (scroll.Offset + scroll.Viewport >= scroll.Extent - 1)
        {
            viewModel.EndReached();
        }
    }

    private Grid Footer()
    {
        var buttons = new List<UIElement>();
        if (viewModel.Mode == NoticeViewModel.NoticeMode.Accept)
        {
            buttons.Add(new MovezButton("Quit", ButtonKind.Secondary, action: viewModel.Quit));
            var agree = new MovezButton("I understand and agree", ButtonKind.Primary, action: viewModel.Agree)
            {
                IsEnabled = viewModel.CanAgree,
                Opacity = viewModel.CanAgree ? 1 : 0.4,
            };
            if (!viewModel.CanAgree && agree.Child is UIElement label)
            {
                // A disabled button's label is dimmed again inside the faded button on the Mac, to
                // about half, as its snapshots show.
                label.Opacity = DisabledLabelOpacity;
            }
            buttons.Add(agree);
        }
        else
        {
            buttons.Add(new MovezButton("Close", ButtonKind.Primary, action: viewModel.Close));
        }
        UIElement accepted = viewModel.AcceptedLine is { } line
            ? new MovezText(line, MovezType.Version, Tokens.Text3)
            : new Border();
        var row = new SpacedRow(12, accepted, Row.Make(12, [.. buttons]), minimumGap: 16);
        var parts = new List<UIElement> { row };
        if (viewModel.Hint is { } hint)
        {
            parts.Add(new MovezText(hint, MovezType.Version, Tokens.Text3) { HorizontalAlignment = HorizontalAlignment.Right });
        }
        var stack = StackView.V(8, StackAlignment.End, [.. parts]);
        stack.HorizontalAlignment = HorizontalAlignment.Stretch;
        var padded = Layout.Pad(stack, new Thickness(32, 16, 32, 16));
        padded.HorizontalAlignment = HorizontalAlignment.Stretch;
        var footer = new Grid();
        footer.Children.Add(padded);
        var rule = MovezDivider.Make(Tokens.RuleSettings);
        rule.VerticalAlignment = VerticalAlignment.Top;
        footer.Children.Add(rule);
        return footer;
    }
}

/// <summary>
/// The notice's blocks, set in the app's type, 10 pt apart. The port of Swift's <c>NoticeText</c>.
/// </summary>
public static class NoticeText
{
    public static FrameworkElement Build(HealthNotice notice, string versionLine)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var parts = new List<UIElement>
        {
            new MovezText(notice.Title, MovezType.PanelTitle),
            new MovezText(versionLine, MovezType.Version, Tokens.Text2) { Margin = new Thickness(0, 0, 0, 6) },
        };
        parts.AddRange(notice.Blocks.Select(Block));
        foreach (var part in parts)
        {
            if (part is FrameworkElement element && part is not MovezText)
            {
                element.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        }
        var stack = StackView.V(10, StackAlignment.Start, [.. parts]);
        stack.HorizontalAlignment = HorizontalAlignment.Stretch;
        return stack;
    }

    private static UIElement Block(HealthNotice.Block block) => block switch
    {
        HealthNotice.Block.Heading heading => new MovezText(heading.Text, MovezType.SettingsTitle) { Margin = new Thickness(0, 12, 0, 0) },
        HealthNotice.Block.Paragraph paragraph => Styled(paragraph.Text),
        HealthNotice.Block.Bullet bullet => Bullet(bullet.Text),
        HealthNotice.Block.Note note => Styled(note.Text, italic: true),
        _ => Rule(),
    };

    private static System.Windows.Shapes.Rectangle Rule()
    {
        var rule = MovezDivider.Make(Tokens.RuleSettings);
        rule.Margin = new Thickness(0, 8, 0, 8);
        return rule;
    }

    private static DockPanel Bullet(string text)
    {
        var row = new DockPanel { LastChildFill = true, Margin = new Thickness(6, 0, 0, 0) };
        var dot = new MovezText("•", MovezType.PanelBody, Tokens.Text2) { Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
        row.Children.Add(Styled(text));
        return row;
    }

    /// <summary>
    /// The block's text with its bold runs, in the body type. The notice italicises only whole
    /// notes, so a block is slanted when it is a note or every run of it is italic.
    /// </summary>
    private static MovezText Styled(string text, bool italic = false)
    {
        var bold = MovezType.PanelBody with { Weight = MovezFontWeight.Bold };
        var runs = HealthNotice.Styled(text);
        var spans = runs
            .Select(run => new TextSpan(run.Text, run.Bold ? bold : MovezType.PanelBody, Tokens.Text))
            .ToList();
        if (spans.Count == 0)
        {
            spans.Add(new TextSpan("", MovezType.PanelBody, Tokens.Text));
        }
        return new MovezText(spans) { Italic = italic || (runs.Count > 0 && runs.All(run => run.Italic)) };
    }
}
