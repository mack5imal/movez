using System.Windows;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;

namespace Movez.App.Overlay;

/// <summary>
/// The Left / Right pill on a per-side block. The port of Swift's <c>SideToggle</c>; the compact
/// pill sits at the right end of a dose line beside the rep meter.
/// </summary>
public static class SideToggle
{
    public static CapsuleBorder Make(BreakSide side, bool compact, Action<BreakSide>? choose = null)
    {
        var pill = new CapsuleBorder
        {
            Padding = new Thickness(compact ? 4 : 6),
            Background = TokenBrushes.Brush(Tokens.AccentTint),
            Child = StackView.H(0, StackAlignment.Center, Segment(BreakSide.Left, side, compact, choose), Segment(BreakSide.Right, side, compact, choose)),
        };
        System.Windows.Automation.AutomationProperties.SetName(pill, "Side");
        return pill;
    }

    private static PressableCapsule Segment(BreakSide target, BreakSide side, bool compact, Action<BreakSide>? choose)
    {
        var selected = side == target;
        var segment = new PressableCapsule(choose is null ? null : () => choose(target))
        {
            Padding = new Thickness(compact ? 22 : 30, 6, compact ? 22 : 30, 6),
            Background = selected ? TokenBrushes.Brush(Tokens.Accent) : Brushes.Transparent,
            Child = new MovezText(target.Label(), compact ? MovezType.SidePillCompact : MovezType.SideToggle,
                selected ? Tokens.Ink : Tokens.Text3, TextAlignment.Center),
            IsHitTestVisible = choose is not null,
        };
        System.Windows.Automation.AutomationProperties.SetName(segment, target.Label());
        return segment;
    }
}
