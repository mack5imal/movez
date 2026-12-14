using System.Windows;
using System.Windows.Controls;
using Movez.App.DesignSystem;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.App.Overlay;

// design: overlay

/// <summary>
/// The break itself: a 1000 × 660 card centred on each display, with the timer disc sitting on its
/// top-right corner. The port of Swift's <c>OverlayView</c>.
/// </summary>
/// <remarks>
/// The view is drawn from one <see cref="OverlayState"/> and is rebuilt when the state changes, as
/// SwiftUI rebuilds its body. Every measurement is the Swift view's, which takes them from the
/// handoff's <c>overlay</c> screen (design/HANDOFF.md, "overlay — Movement break" and the
/// <c>strength-set</c> frame it shares).
/// </remarks>
public static class OverlayView
{
    /// <summary>The width of the movement's name and instruction inside the card's 840 pt of content.</summary>
    private const double BodyWidth = 780;

    public static FrameworkElement Build(OverlayState state, OverlayActions? actions = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var act = actions ?? new OverlayActions();
        var disc = new TimerDiscView(
            new TimerDisc(Tokens.Metric.OverlayDisc, state.DiscProgress, state.DiscNumerals, state.DiscLabel, state.DiscMode),
            () => act.Next());
        return OverlayCard.Make(disc, OverlayCard.Column(
            OverlayHeader.Make(state.Mode, state.HeaderTrailing),
            MovementBody(state, act),
            new SequenceStripView(new SequenceStrip(state.Strip)),
            ActionRow(state, act),
            spacerMinimum: 0,
            actionGap: 24));
    }

    private static StackView MovementBody(OverlayState state, OverlayActions actions)
    {
        var parts = new List<UIElement>
        {
            // One line that shrinks to fit. Allowed to wrap, a long name took two lines and the
            // card's fixed height squeezed it down to one with an ellipsis.
            new MovezText(state.MovementName, state.IsSideBlock ? MovezType.OverlayNameSide : MovezType.OverlayName,
                Tokens.Text, TextAlignment.Center, lineLimit: 1, minimumScaleFactor: 0.5),
        };
        if (state.IsSideBlock)
        {
            parts.Add(SideToggle.Make(state.Side, compact: false, side => actions.ChooseSide(side)));
        }
        // Always shown. It used to collapse behind "I know this one", which nobody needs: the
        // instruction is the reason the break has a screen at all.
        parts.Add(new MovezText(state.Instruction, state.IsSideBlock ? MovezType.InstructionSide : MovezType.Instruction,
            Tokens.Text2, TextAlignment.Center));
        var body = StackView.V(state.IsSideBlock ? 20 : 18, StackAlignment.Center, [.. parts]);
        body.Width = BodyWidth;
        body.HorizontalAlignment = HorizontalAlignment.Center;
        return body;
    }

    private static StackView ActionRow(OverlayState state, OverlayActions actions)
    {
        var buttons = new List<UIElement> { new MovezButton(state.PauseLabel, ButtonKind.Secondary, ButtonSize.Panel, () => actions.Pause()) };
        if (state.DoneAvailable)
        {
            buttons.Add(new MovezButton("Done", ButtonKind.AccentOutline, ButtonSize.Panel, () => actions.Done()));
        }
        else if (state.SnoozeAvailable)
        {
            buttons.Add(new MovezButton("Snooze 5 min", ButtonKind.AccentOutline, ButtonSize.Panel, () => actions.Snooze()));
        }
        buttons.Add(new MovezButton(state.SkipLabel, ButtonKind.Link, action: () => actions.Skip(), disabled: !state.SkipEnabled));
        var row = StackView.H(12, StackAlignment.Center, [.. buttons]);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        return row;
    }
}

/// <summary>Measurements the card and the bodies inside it share. Swift's <c>OverlayCardLayout</c>.</summary>
public static class OverlayCardLayout
{
    /// <summary>The card's padding, from the handoff: 56 80 44.</summary>
    public static Thickness ContentInsets => Layout.Insets(56, 80, 44, 80);
}

/// <summary>
/// The overlay's frame, shared by every kind of break: the card, its border and shadow, and the
/// timer disc on its top-right corner. The port of Swift's <c>OverlayCard</c>.
/// </summary>
public static class OverlayCard
{
    /// <summary>
    /// The card of the handoff's size with the disc over its corner. On a 1440 × 900 screen the
    /// handoff puts the card at (220, 130) and the disc at (1070, 60), so the disc's centre sits on
    /// the card's right edge, <see cref="Tokens.Metric.OverlayDiscCentreBelowTop"/> below its top.
    /// </summary>
    public static Grid Make(UIElement? disc, UIElement content)
    {
        var card = Tokens.Metric.OverlayCard;
        var face = new Border
        {
            Width = card.Width,
            Height = card.Height,
            Effect = TokenBrushes.Shadow(Tokens.Shadow.Overlay),
            Child = Card.Make(content, Tokens.Panel, Tokens.Radius.Overlay, new Thickness(0)),
        };
        var frame = new Grid
        {
            Width = card.Width,
            Height = card.Height,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        frame.Children.Add(face);
        if (disc is not null)
        {
            // A canvas places the disc by its corner without clipping it, as SwiftUI's offset does:
            // the disc hangs over the card's edge and above its top.
            var discSize = Tokens.Metric.OverlayDisc;
            var hanger = new Canvas();
            Canvas.SetLeft(disc, card.Width - discSize / 2);
            Canvas.SetTop(disc, Tokens.Metric.OverlayDiscCentreBelowTop - discSize / 2);
            hanger.Children.Add(disc);
            frame.Children.Add(hanger);
        }
        return frame;
    }

    /// <summary>
    /// The card's column: the header, a flexible gap, the body, a second flexible gap, then the
    /// strip and the action row, inside the card's padding.
    /// </summary>
    public static OverlayColumn Column(UIElement header, UIElement body, UIElement strip, UIElement actions, double spacerMinimum, double actionGap) =>
        new(header, body, strip, actions, spacerMinimum, actionGap) { Margin = OverlayCardLayout.ContentInsets };
}

/// <summary>
/// The overlay's header row: the mode badge on the left and the time left on the right. The port of
/// Swift's <c>OverlayHeader</c>.
/// </summary>
/// <remarks>
/// The badge comes from the mode the break was built in, so a Movement break says MOVEMENT BREAK
/// behind its glyph and a strength or end-range break says STRENGTH BREAK behind its own.
/// </remarks>
public static class OverlayHeader
{
    /// <summary>Keeps the header clear of the disc sitting on the corner.</summary>
    private const double DiscClearance = 200;

    public static ModeBadge Badge(ModeDefinition mode) => new(mode, ModeBadge.BadgeSize.Overlay, ModeBadge.Label.BreakEyebrow);

    public static FrameworkElement Make(ModeDefinition mode, string trailing)
    {
        var row = new BaselineSpreadRow(
            new ModeBadgeView(Badge(mode)),
            new MovezText(trailing, MovezType.EyebrowOverlay, Tokens.Text2))
        {
            Margin = new Thickness(0, 0, DiscClearance, 0),
        };
        return row;
    }
}

/// <summary>
/// Two views on one first text baseline, the first at the leading edge and the second at the
/// trailing one: SwiftUI's <c>HStack(alignment: .firstTextBaseline) { a; Spacer(); b }</c>.
/// </summary>
internal sealed class BaselineSpreadRow : Panel
{
    public BaselineSpreadRow(UIElement leading, UIElement trailing)
    {
        Children.Add(leading);
        Children.Add(trailing);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = 0.0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width += child.DesiredSize.Width;
        }
        var (_, height) = Extent();
        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (ascent, _) = Extent();
        var leading = InternalChildren[0];
        var trailing = InternalChildren[1];
        leading.Arrange(new Rect(new Point(0, ascent - Baseline(leading)), leading.DesiredSize));
        trailing.Arrange(new Rect(new Point(finalSize.Width - trailing.DesiredSize.Width, ascent - Baseline(trailing)), trailing.DesiredSize));
        return finalSize;
    }

    private (double Ascent, double Height) Extent()
    {
        var children = InternalChildren.Cast<UIElement>().ToList();
        var ascent = children.Max(Baseline);
        var descent = children.Max(child => child.DesiredSize.Height - Baseline(child));
        return (ascent, ascent + descent);
    }

    /// <summary>
    /// A child's first baseline from its top. A badge centres its words against its glyph, so its
    /// baseline sits where the centring puts the words, not at the top of its row.
    /// </summary>
    private static double Baseline(UIElement child)
    {
        if (child is StackView { Orientation: Orientation.Horizontal, Alignment: StackAlignment.Center } stack
            && stack.Children.OfType<MovezText>().FirstOrDefault() is { } text)
        {
            return (stack.DesiredSize.Height - text.DesiredSize.Height) / 2 + text.FirstBaseline;
        }
        return StackView.Baseline(child);
    }
}

/// <summary>
/// One screen's worth of a movement break: the dim, and the card over it, which every display
/// shows (DECISIONS 49). The port of Swift's <c>OverlayScreen</c>.
/// </summary>
/// <remarks>
/// It fills whatever bounds its window gives it, and the card is centred there at the handoff's
/// size, shrunk only on a display too small for it. The backdrop blur behind the dim belongs to the
/// window, which draws it.
/// </remarks>
public sealed class OverlayScreen : Grid
{
    private readonly FitsOverlayCardView holder = new();

    public OverlayScreen(OverlayViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ViewModel = viewModel;
        Children.Add(new System.Windows.Shapes.Rectangle { Fill = TokenBrushes.Brush(Tokens.Dim) });
        Children.Add(holder);
        Redraw();
        viewModel.PropertyChanged += (_, _) => Redraw();
    }

    public OverlayViewModel ViewModel { get; }

    public OverlayActions Actions => new()
    {
        Next = ViewModel.Next,
        Snooze = ViewModel.Snooze,
        Done = ViewModel.Done,
        Skip = ViewModel.Skip,
        Pause = ViewModel.TogglePause,
        ChooseSide = ViewModel.Choose,
    };

    /// <summary>Through the holder, which waits for a click in progress to finish before swapping the card.</summary>
    private void Redraw() => holder.Show(() => holder.Child = OverlayView.Build(ViewModel.State, Actions));
}
