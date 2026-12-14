using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Movez.App.DesignSystem;
using Movez.Core.Strength;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.App.Overlay;

// design: strength-set
// design: endrange-break

/// <summary>
/// A strength or end-range break in the overlay: the movement break's frame (card, disc, strip,
/// action row) around a body that shows the set, the rest, or the move. The port of Swift's
/// <c>StrengthOverlayView</c>.
/// </summary>
/// <remarks>
/// The disc is Done, so the action row never swaps Snooze for a Done button, and there is no end
/// screen: when the session closes the card fades and the overlay goes. Measurements are the Swift
/// view's, from design/HANDOFF.md "strength-set — Strength break: a working set" (the rep-counted
/// body, the centred body, the rest) and "endrange-break — End-range break".
/// </remarks>
public sealed class StrengthOverlayView
{
    /// <summary>The width of a centred body, from the handoff.</summary>
    private const double CentredWidth = 780;

    /// <summary>The text column beside the meter: 180 + 56 + 604 is the card's 840 pt of content.</summary>
    private const double TextColumn = 604;

    private const double ColumnGap = 56;

    /// <summary>A name longer than this drops from 80 pt to 56 pt in a centred body.</summary>
    private const int LongNameCharacters = 16;

    public StrengthOverlayView(StrengthOverlayState state, StrengthOverlayActions? actions = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        State = state;
        Actions = actions ?? new StrengthOverlayActions();
    }

    public StrengthOverlayState State { get; }

    public StrengthOverlayActions Actions { get; }

    /// <summary>The card is drawn while the session runs; once it closes it fades ahead of the dim.</summary>
    public bool ShowsCard => !State.IsClosed;

    /// <summary>The disc the card hangs from, or null once the session has closed.</summary>
    public TimerDisc? Disc => ShowsCard
        ? new TimerDisc(Tokens.Metric.OverlayDisc, State.DiscProgress, State.DiscNumerals, State.DiscLabel, State.DiscMode)
        : null;

    public FrameworkElement Build()
    {
        var strip = new SequenceStripView(new SequenceStrip(State.Strip) { TruncatesNames = true });
        var actions = Actions;
        return OverlayCard.Make(
            Disc is { } disc ? new TimerDiscView(disc, () => actions.Disc()) : null,
            OverlayCard.Column(
                OverlayHeader.Make(State.Mode, State.HeaderTrailing),
                BodyContent(),
                strip,
                ActionRow(),
                spacerMinimum: 16,
                actionGap: 22));
    }

    private StackView BodyContent()
    {
        if (State.IsRest)
        {
            return RestBody();
        }
        if (State.ShowsMeter && State.Pacer is { } pacer)
        {
            return MeterBody(pacer);
        }
        return CentredBody();
    }

    // Rep-counted set

    /// <summary>The meter column beside a left-aligned text column.</summary>
    private StackView MeterBody(RepPacerState pacer)
    {
        var column = new List<UIElement>
        {
            new MovezText(State.Kicker, MovezType.SetKicker, Tokens.Text2, lineLimit: 1),
            Spaced(new MovezText(State.MovementName, MovezType.SetName, Tokens.Text, lineLimit: 2), 8),
            Spaced(DoseLine(), 5),
        };
        if (State.DoseModifier is { } modifier)
        {
            column.Add(Spaced(new MovezText(modifier, MovezType.DoseModifier, Tokens.Text2, lineLimit: 1), 6));
        }
        column.Add(Spaced(Instruction(MovezType.InstructionSide, TextAlignment.Left), State.DoseModifier is not null || State.IsSideBlock ? 18 : 22));
        var text = new YieldingColumn(StackAlignment.Start, [.. column]);
        text.Width = TextColumn;
        var row = StackView.H(ColumnGap, StackAlignment.Center, new RepMeterView(new RepMeter(pacer, State.ReduceMotion)), text);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        return row;
    }

    /// <summary>The dose, with the compact side pill pushed to the line's far end on a per-side set.</summary>
    private Grid DoseLine()
    {
        var line = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var dose = new MovezText(State.Dose, MovezType.Dose, Tokens.Text, lineLimit: 1) { VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(dose);
        if (State.IsSideBlock)
        {
            // The timeline changes sides on its own clock; the pill only shows it.
            var pill = SideToggle.Make(State.Side, compact: true);
            pill.VerticalAlignment = VerticalAlignment.Center;
            pill.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(pill, 1);
            line.Children.Add(pill);
        }
        return line;
    }

    // Centred bodies

    /// <summary>
    /// The warm-up, a hold set, the cool-down, a lead-in before the warm-up, and every end-range
    /// block: one centred column with no meter.
    /// </summary>
    private YieldingColumn CentredBody()
    {
        var parts = new List<UIElement>();
        if (State.Kicker.Length > 0)
        {
            var kicker = new MovezText(State.Kicker, MovezType.SetKicker, Tokens.Text2, TextAlignment.Center, lineLimit: 1)
            {
                Margin = new Thickness(0, 0, 0, 8),
            };
            parts.Add(kicker);
        }
        parts.Add(new MovezText(State.MovementName, NameStyle, Tokens.Text, TextAlignment.Center, lineLimit: 2));
        if (State.Dose.Length > 0)
        {
            parts.Add(Spaced(new MovezText(State.Dose, MovezType.Dose, Tokens.Text, TextAlignment.Center, lineLimit: 1), 6));
        }
        if (State.DoseModifier is { } modifier)
        {
            parts.Add(Spaced(new MovezText(modifier, MovezType.DoseModifier, Tokens.Text2, TextAlignment.Center, lineLimit: 1), 6));
        }
        if (State.IsSideBlock)
        {
            parts.Add(Spaced(SideToggle.Make(State.Side, compact: false), 18));
        }
        parts.Add(Spaced(Instruction(InstructionStyle, TextAlignment.Center), State.IsSideBlock ? 18 : 22));
        return Centred(parts);
    }

    /// <summary>The rest: "Rest", what comes next and its set, then the next move's instruction.</summary>
    private YieldingColumn RestBody() => Centred(
    [
        new MovezText(State.Headline, MovezType.OverlayName, Tokens.Text, TextAlignment.Center, lineLimit: 1),
        Spaced(new MovezText(State.UpNext, MovezType.UpNext, Tokens.Text, TextAlignment.Center, lineLimit: 2), 18),
        Spaced(new MovezText(State.Kicker, MovezType.SetKicker, Tokens.Text3, TextAlignment.Center, lineLimit: 1), 6),
        Spaced(Instruction(MovezType.InstructionSide, TextAlignment.Center), 22),
    ]);

    private static YieldingColumn Centred(List<UIElement> parts)
    {
        var column = new YieldingColumn(StackAlignment.Center, [.. parts]);
        column.Width = CentredWidth;
        column.HorizontalAlignment = HorizontalAlignment.Center;
        return column;
    }

    /// <summary>
    /// The library's instruction, always shown in full. It is the one part of the body allowed to
    /// give way: a long instruction under a two-line name shrinks its type to fit the card rather
    /// than pushing the strip and the buttons off it.
    /// </summary>
    private MovezText Instruction(MovezTextStyle style, TextAlignment alignment) =>
        new(State.Instruction, style, Tokens.Text2, alignment, minimumScaleFactor: 0.7);

    private MovezTextStyle NameStyle =>
        State.MovementName.Length > LongNameCharacters ? MovezType.SetName : MovezType.OverlayName;

    /// <summary>
    /// 24 pt on a set and whenever a side toggle shows; 28 pt on the warm-up, the cool-down and an
    /// end-range move.
    /// </summary>
    private MovezTextStyle InstructionStyle
    {
        get
        {
            if (State.IsSideBlock)
            {
                return MovezType.InstructionSide;
            }
            if (State.Segment is { Value: StrengthSessionTimeline.Kind.KindCase.Set })
            {
                return MovezType.InstructionSide;
            }
            return MovezType.Instruction;
        }
    }

    private static T Spaced<T>(T element, double top) where T : FrameworkElement
    {
        element.Margin = new Thickness(0, top, 0, 0);
        return element;
    }

    // Actions

    /// <summary>Pause, Snooze and Skip. Snooze is never swapped for Done: the disc is Done.</summary>
    private StackView ActionRow()
    {
        var actions = Actions;
        var buttons = new List<UIElement> { new MovezButton(State.PauseLabel, ButtonKind.Secondary, ButtonSize.Panel, () => actions.Pause()) };
        if (State.SnoozeAvailable)
        {
            buttons.Add(new MovezButton("Snooze 5 min", ButtonKind.AccentOutline, ButtonSize.Panel, () => actions.Snooze()));
        }
        buttons.Add(new MovezButton(State.SkipLabel, ButtonKind.Link, action: () => actions.Skip(), disabled: !State.SkipEnabled));
        var row = StackView.H(12, StackAlignment.Center, [.. buttons]);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        return row;
    }
}

/// <summary>
/// What the strength overlay can ask the app to do. Defaults do nothing, which is what snapshots
/// want. The port of Swift's <c>StrengthOverlayActions</c>.
/// </summary>
public sealed class StrengthOverlayActions
{
    /// <summary>
    /// The disc, Space, → and Return: Done on a set, Next on the warm-up, the cool-down and an
    /// end-range block, and skip on a rest.
    /// </summary>
    public Action Disc { get; init; } = () => { };

    public Action Pause { get; init; } = () => { };

    public Action Snooze { get; init; } = () => { };

    public Action Skip { get; init; } = () => { };
}

/// <summary>
/// One screen's worth of a strength break: the dim, and the card over it. The port of Swift's
/// <c>StrengthOverlayScreen</c>.
/// </summary>
/// <remarks>
/// It fills whatever bounds its window gives it, and the card is centred there at the handoff's
/// size, shrunk only on a display too small for it. When the session closes the card fades out
/// over 240 ms while the window fades the dim over 300 ms, the way a movement break leaves after
/// Back to work. The backdrop blur behind the dim belongs to the window, which draws it.
/// </remarks>
public sealed class StrengthOverlayScreen : Grid
{
    /// <summary>How long the card takes to fade once the break closes.</summary>
    public const double CardFade = 0.24;

    private readonly FitsOverlayCardView holder = new();

    public StrengthOverlayScreen(StrengthOverlayViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ViewModel = viewModel;
        Children.Add(new Rectangle { Fill = TokenBrushes.Brush(Tokens.Dim) });
        Children.Add(holder);
        Redraw();
        viewModel.PropertyChanged += OnChanged;
    }

    public StrengthOverlayViewModel ViewModel { get; }

    public StrengthOverlayActions Actions => new()
    {
        Disc = ViewModel.Done,
        Pause = ViewModel.TogglePause,
        Snooze = ViewModel.Snooze,
        Skip = ViewModel.Skip,
    };

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        var view = new StrengthOverlayView(ViewModel.State, Actions);
        holder.Child = view.Build();
        holder.Opacity = view.ShowsCard ? 1 : 0;
    }
}

/// <summary>
/// Centres the card in whatever bounds it is given and shrinks it, about its centre, on a display
/// too small for it. The port of Swift's <c>FitsOverlayCard</c> modifier; the scale is the core's
/// <see cref="FitsOverlayCard.Scale"/>, so the card is drawn exactly as designed wherever it fits.
/// </summary>
public sealed class FitsOverlayCardView : Decorator
{
    public FitsOverlayCardView()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        Child?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is not { } child)
        {
            return arrangeSize;
        }
        var size = child.DesiredSize;
        var origin = new Point((arrangeSize.Width - size.Width) / 2, (arrangeSize.Height - size.Height) / 2);
        child.Arrange(new Rect(origin, size));
        var scale = FitsOverlayCard.Scale(new MovezSize(arrangeSize.Width, arrangeSize.Height));
        child.RenderTransformOrigin = new Point(0.5, 0.5);
        child.RenderTransform = scale < 1 ? new ScaleTransform(scale, scale) : Transform.Identity;
        return arrangeSize;
    }
}
