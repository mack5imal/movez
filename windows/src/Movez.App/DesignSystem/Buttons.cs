using System.Windows;
using System.Windows.Media;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>One button system everywhere: the overlay uses the large size, every panel the small one.</summary>
public enum ButtonSize
{
    Overlay,
    Panel,
}

/// <summary>The design's four kinds of button. Swift's four <c>ButtonStyle</c>s.</summary>
public enum ButtonKind
{
    /// <summary>Accent fill, ink text. The one thing the user is meant to do.</summary>
    Primary,

    /// <summary>A 1.5 pt outline. The alternative the user might want.</summary>
    Secondary,

    /// <summary>Snooze and Done in the overlay: a secondary button wearing the accent.</summary>
    AccentOutline,

    /// <summary>
    /// Skip and the like. Never a button, plain underlined text, because the whole point is that
    /// skipping should be quieter than snoozing.
    /// </summary>
    Link,
}

/// <summary>The size's paddings and type. Swift's <c>ButtonSize</c> members.</summary>
public static class ButtonSizes
{
    public static double HorizontalPadding(this ButtonSize size) => size == ButtonSize.Overlay ? 48 : 18;

    public static double VerticalPadding(this ButtonSize size) => size == ButtonSize.Overlay ? 20 : 9;

    public static MovezTextStyle Style(this ButtonSize size) => size == ButtonSize.Overlay ? MovezType.BackToWork : MovezType.PanelButton;
}

/// <summary>A button in one of the design's styles.</summary>
public sealed class MovezButton : PressableCapsule
{
    /// <param name="title">The label.</param>
    /// <param name="kind">Which of the four styles.</param>
    /// <param name="size">Overlay or panel. Ignored by a link, which takes <paramref name="linkStyle"/>.</param>
    /// <param name="action">What a click does.</param>
    /// <param name="linkColor">A link's colour, text-3 unless given.</param>
    /// <param name="linkStyle">A link's type, the panel button's unless given.</param>
    /// <param name="disabled">A link shown at 40% while it cannot be used yet.</param>
    public MovezButton(
        string title,
        ButtonKind kind,
        ButtonSize size = ButtonSize.Panel,
        Action? action = null,
        MovezColor? linkColor = null,
        MovezTextStyle? linkStyle = null,
        bool disabled = false)
        : base(action, restingOpacity: kind == ButtonKind.Link && disabled ? 0.4 : 1, pressedOpacity: kind == ButtonKind.Primary ? 1 : 0.7)
    {
        Kind = kind;
        IsEnabled = !disabled;
        switch (kind)
        {
            case ButtonKind.Primary:
                Background = TokenBrushes.Brush(Tokens.Accent);
                Child = Label(title, size.Style(), Tokens.Ink);
                Padding = new Thickness(size.HorizontalPadding(), size.VerticalPadding(), size.HorizontalPadding(), size.VerticalPadding());
                break;
            case ButtonKind.Secondary:
            case ButtonKind.AccentOutline:
                var accented = kind == ButtonKind.AccentOutline;
                BorderBrush = TokenBrushes.Brush(accented ? Tokens.Accent : Tokens.SecondaryBorder);
                BorderThickness = new Thickness(1.5);
                Child = Label(title, size.Style(), accented ? Tokens.Accent : Tokens.Text2);
                // The outline is drawn inside the padding, as SwiftUI's strokeBorder background is.
                Padding = new Thickness(size.HorizontalPadding() - 1.5, size.VerticalPadding() - 1.5,
                    size.HorizontalPadding() - 1.5, size.VerticalPadding() - 1.5);
                break;
            default:
                Background = Brushes.Transparent;
                Child = new MovezText(title, linkStyle ?? MovezType.PanelButton, linkColor ?? Tokens.Text3) { Underline = true };
                break;
        }
        System.Windows.Automation.AutomationProperties.SetName(this, title);
    }

    public ButtonKind Kind { get; }

    private static MovezText Label(string title, MovezTextStyle style, MovezColor color) => new(title, style, color);

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        // The primary button darkens its fill when pressed rather than fading as a whole.
        if (Kind == ButtonKind.Primary && IsEnabled)
        {
            Background = TokenBrushes.Brush(Tokens.Accent.Opacity(0.82));
        }
    }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (Kind == ButtonKind.Primary)
        {
            Background = TokenBrushes.Brush(Tokens.Accent);
        }
    }
}
