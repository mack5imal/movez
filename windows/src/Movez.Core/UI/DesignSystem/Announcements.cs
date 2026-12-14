using System.Globalization;
using Movez.Core.Modes;
using Movez.Core.Strength;

namespace Movez.Core.UI.DesignSystem;

/// <summary>The sequence strip's spoken names, one per block: the words of Swift's <c>SequenceStrip</c>.</summary>
public sealed record SequenceStrip(IReadOnlyList<StripItem> Items)
{
    /// <summary>The end state paints every column accent, with nothing struck through.</summary>
    public bool AllAccent { get; init; }

    /// <summary>
    /// One line per name, cut with an ellipsis, as a strength break's strip is drawn. The Movement
    /// strip keeps its two lines that shrink, so its screens stay as they were.
    /// </summary>
    public bool TruncatesNames { get; init; }

    /// <summary>The share of a column's 3 pt rule drawn in accent. A per-side block in progress fills only its half.</summary>
    public double AccentShare(StripItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (AllAccent)
        {
            return 1;
        }
        return item.State switch
        {
            StripItemState.Current => item.SideIndex is { } side ? (side == 0 ? 0.5 : 1) : 1,
            _ => 0,
        };
    }

    /// <summary>The heading's and the name's colour.</summary>
    public MovezColor NumberColor(StripItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (AllAccent)
        {
            return Tokens.Text;
        }
        return item.State == StripItemState.Current ? Tokens.Text : Tokens.Text3;
    }

    /// <summary>A finished block's name is struck through, except in the end state.</summary>
    public bool StrikesThrough(StripItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.State == StripItemState.Done && !AllAccent;
    }

    /// <summary>"March in place, block 1 of 4, current": read from standing distance, or not at all.</summary>
    public string Announcement(StripItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var label = item.Title is { } title ? $"{title}, {item.Name}" : item.Name;
        var parts = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"{label}, block {item.Number} of {Items.Count}"),
            item.State switch
            {
                StripItemState.Current => "current",
                StripItemState.Done => "done",
                _ => "upcoming",
            },
        };
        if (item.SideIndex is { } side)
        {
            parts.Add(side == 0 ? "left side" : "right side");
        }
        return string.Join(", ", parts);
    }
}

/// <summary>The rep meter as a screen reader hears it: Swift's <c>RepMeter</c>'s words.</summary>
public sealed record RepMeter(RepPacerState State, bool ReduceMotion = false)
{
    /// <summary>
    /// What is read for the whole meter: the counter ("Rep 7 of 12", or "Switch sides"), since the
    /// fill itself has no words. The same with or without motion.
    /// </summary>
    public string Announcement => State.Counter;

    /// <summary>What the meter draws for its state.</summary>
    public RepMeterLook Look => RepMeterLook.Make(State, ReduceMotion);

    /// <summary>The counter's colour: accent while it says "Switch sides", text otherwise.</summary>
    public MovezColor CounterColour => State.Stage == RepPacerState.StageKind.SwitchSides ? Tokens.Accent : Tokens.Text;
}

/// <summary>The mode control's rules that do not depend on drawing: Swift's <c>ModeSegmentedControl</c>'s statics.</summary>
public static class ModeSegmentedControl
{
    public enum Variant
    {
        Settings,
        Dropdown,
    }

    /// <summary>A collapsed segment's width.</summary>
    public const double CollapsedWidth = 36;

    /// <summary>
    /// Whether an inactive segment shows its glyph alone: the menu is narrower than Settings, so
    /// past two modes its inactive segments collapse.
    /// </summary>
    public static bool CollapsesInactive(Variant variant, int modeCount) => variant == Variant.Dropdown && modeCount > 2;

    /// <summary>
    /// What a screen reader says for a segment: the mode's name, which matters most when the
    /// segment has collapsed to its glyph and draws no words at all.
    /// </summary>
    public static string Announcement(ModeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.DisplayName;
    }
}
