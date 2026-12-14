using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// How to choose a dumbbell, in Strength settings and the first-switch sheet. An info badge
/// variant: the same tinted card, with the mode's glyph where the deferred badge has its dot, a
/// bold lead sentence and the advice after it. It is never on the set screen, so nothing
/// interrupts a set to talk about weights.
/// </summary>
public sealed class WeightGuidanceView : Border
{
    public const string Lead = "Choosing a weight.";

    public const string Advice =
        "Pick a weight you could lift 3–5 more times when the set ends. If the last reps feel easy, step up a size next time; if they feel hard, step down.";

    /// <param name="definition">The mode whose glyph leads the card; Strength's unless given.</param>
    public WeightGuidanceView(ModeDefinition? definition = null)
    {
        var mode = definition ?? ModeDefinition.Strength;
        CornerRadius = new CornerRadius(Tokens.Radius.Badge);
        Background = TokenBrushes.Brush(Tokens.AccentTintBadge);
        Padding = Layout.Insets(10, 12, 10, 12);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;

        var size = ModeBadge.BadgeSize.WeightGuidance;
        var glyph = new ModeGlyphView(ModeGlyph.Badge(mode), ModeBadge.GlyphSize(size));
        var text = new MovezText(
        [
            new TextSpan(Lead, MovezType.GuidanceLead, Tokens.Text),
            new TextSpan(" ", MovezType.Guidance, Tokens.Text2),
            new TextSpan(Advice, MovezType.Guidance, Tokens.Text2),
        ]);
        var row = new DockPanel { LastChildFill = true };
        glyph.Margin = new Thickness(0, 0, ModeBadge.Gap(size), 0);
        DockPanel.SetDock(glyph, Dock.Left);
        row.Children.Add(glyph);
        row.Children.Add(text);
        Child = row;
        AutomationProperties.SetName(this, Lead + " " + Advice);
    }
}
