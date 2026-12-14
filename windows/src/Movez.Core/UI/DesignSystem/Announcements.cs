using System.Globalization;
using Movez.Core.Modes;
using Movez.Core.Strength;

namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// What a screen reader says for a timer disc. The Mac's <c>TimerDisc</c> view writes this as its
/// VoiceOver label; the Windows view writes the same words as its UI Automation name.
/// </summary>
public static class TimerDisc
{
    /// <summary>"0:42, NEXT →": what is read when the disc is the button that advances.</summary>
    public static string Announcement(string numerals, string? label) =>
        string.IsNullOrEmpty(label) ? numerals : $"{numerals}, {label}";
}

/// <summary>The sequence strip's spoken names, one per block: the words of Swift's <c>SequenceStrip</c>.</summary>
public sealed record SequenceStrip(IReadOnlyList<StripItem> Items)
{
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
