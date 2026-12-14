namespace Movez.Core.UI.DesignSystem;

/// <summary>How a timer disc is drawn. Swift's enum, one nested record per case.</summary>
public abstract record TimerDiscMode
{
    private TimerDiscMode()
    {
    }

    /// <summary>The ring shows the whole block.</summary>
    public sealed record Full : TimerDiscMode;

    /// <summary>A per-side block: the ring shows only this half's share, offset to the half it belongs to.</summary>
    public sealed record HalfShare(int SideIndex) : TimerDiscMode;

    /// <summary>Paused: a dashed outline with a pause glyph instead of a countdown.</summary>
    public sealed record Dashed : TimerDiscMode;

    /// <summary>Off hours: an empty ring, no fill, no numerals.</summary>
    public sealed record Empty : TimerDiscMode;

    /// <summary>
    /// The lead-in before a movement: a hollow disc, teal on the panel colour, so the seconds to
    /// read what is coming cannot be mistaken for the movement's own countdown. It fills when the
    /// movement starts.
    /// </summary>
    public sealed record LeadIn : TimerDiscMode;
}
