using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.DesignSystem;

/// <summary>
/// The four-or-so columns under the overlay body that show where you are in the break. The port
/// of Swift's <c>SequenceStrip</c> view; which column is accent, struck through or quiet is the
/// core <see cref="SequenceStrip"/>'s to say.
/// </summary>
public sealed class SequenceStripView : Grid
{
    public SequenceStripView(SequenceStrip strip)
    {
        ArgumentNullException.ThrowIfNull(strip);
        Strip = strip;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        for (var index = 0; index < strip.Items.Count; index++)
        {
            if (index > 0)
            {
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Tokens.Metric.StripGap) });
            }
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var column = Column(strip, strip.Items[index]);
            SetColumn(column, index * 2);
            Children.Add(column);
        }
    }

    public SequenceStrip Strip { get; }

    private static StackView Column(SequenceStrip strip, StripItem item)
    {
        var colour = strip.NumberColor(item);
        var heading = new MovezText(item.Heading, MovezType.StripNumber, colour, lineLimit: strip.TruncatesNames ? 1 : null);
        // Movement: two lines, then smaller type, and never an ellipsis, since the column is a
        // quarter of the card. Strength: one line and an ellipsis, as its design asks.
        var name = strip.TruncatesNames
            ? new MovezText(item.Name, MovezType.StripName, colour, lineLimit: 1)
            {
                Strikethrough = strip.StrikesThrough(item) ? Tokens.Text3 : null,
            }
            : new MovezText(item.Name, MovezType.StripName, colour, lineLimit: 2, minimumScaleFactor: 0.7)
            {
                Strikethrough = strip.StrikesThrough(item) ? Tokens.Text3 : null,
            };
        var column = StackView.V(8, StackAlignment.Start, Rule(strip.AccentShare(item)), heading, name);
        column.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(column, strip.Announcement(item));
        return column;
    }

    /// <summary>The 3 pt rule above each column. A per-side block in progress fills only its half.</summary>
    private static Grid Rule(double share)
    {
        var rule = new Grid
        {
            Height = Tokens.Metric.StripRule,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = TokenBrushes.Brush(Tokens.RuleInactive),
        };
        rule.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        rule.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        rule.Children.Add(new Rectangle { Fill = TokenBrushes.Brush(Tokens.Accent) });
        return rule;
    }
}
