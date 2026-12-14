namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// The accent disc with a draining ring. It is the overlay's Next button, the heads-up panel's
/// countdown and the tray dropdown's status glyph, all from one description.
/// </summary>
/// <remarks>
/// The port of Swift's <c>TimerDisc</c> without its drawing: every measurement and colour the view
/// derives from its inputs is worked out here, so the app's view only paints them and the rules can
/// be tested on any machine.
/// </remarks>
public sealed record TimerDisc(
    double Size,
    double Progress,
    string Numerals,
    string? Label,
    TimerDiscMode? Mode = null,
    double? StrokeWidth = null,
    MovezTextStyle? NumeralStyle = null)
{
    // The handoff specifies the 300 pt overlay disc: a 6 pt ring, 84 pt numerals and a 16 pt label.
    // Every other size is that same disc scaled. Scaling does not land the small discs on their
    // specified numerals (the 64 pt panel disc would get 18 pt, not 17), so the heads-up and the
    // menu pass their own NumeralStyle, panelDisc and menuDisc.
    private const double RingRatio = 6.0 / 300;
    private const double NumeralRatio = 84.0 / 300;
    private const double LabelRatio = 16.0 / 300;

    /// <summary>Below this the disc is a status glyph, not a countdown, and loses its label.</summary>
    public const double LabelThreshold = 120;

    /// <summary>"0:42, NEXT →": what is read when the disc is the button that advances.</summary>
    public static string Announcement(string numerals, string? label) =>
        string.IsNullOrEmpty(label) ? numerals : $"{numerals}, {label}";

    /// <summary>How the disc is drawn, <see cref="TimerDiscMode.Full"/> unless given.</summary>
    public TimerDiscMode DrawnMode => Mode ?? new TimerDiscMode.Full();

    /// <summary>What a screen reader reads for this disc when it is a button.</summary>
    public string Spoken => Announcement(Numerals, Label);

    public double RingWidth => StrokeWidth ?? Math.Max(Tokens.Metric.PanelRingStroke, Size * RingRatio);

    /// <summary>The ring inset so the stroke sits just inside the disc edge.</summary>
    public double RingInset => RingWidth / 2 + Size * 0.033;

    /// <summary>The fraction of the circle the ring may cover, and where it starts.</summary>
    public (double Start, double Span) Arc => DrawnMode is TimerDiscMode.HalfShare half ? (half.SideIndex * 0.5, 0.5) : (0, 1);

    /// <summary>The share of the arc that is filled.</summary>
    public double FilledSpan => Arc.Span * Math.Max(0, Math.Min(1, Progress));

    /// <summary>Whether the disc is solid accent (or the hollow lead-in), with a ring and numerals.</summary>
    public bool HasRing => DrawnMode is TimerDiscMode.Full or TimerDiscMode.HalfShare or TimerDiscMode.LeadIn;

    /// <summary>The shadow under a filled disc: the large disc's on the overlay, the panel's otherwise.</summary>
    public MovezShadow Shadow => Size >= 200 ? Tokens.Shadow.Disc : Tokens.Shadow.Panel;

    /// <summary>The ring's track and fill: ink on the teal disc, teal on the hollow one.</summary>
    public (MovezColor Track, MovezColor Fill) RingColours =>
        DrawnMode is TimerDiscMode.LeadIn ? (Tokens.AccentTint, Tokens.Accent) : (Tokens.RingTrack, Tokens.Ink);

    /// <summary>The numerals' colour: ink on the teal disc, teal on the hollow one.</summary>
    public MovezColor NumeralColour => DrawnMode is TimerDiscMode.LeadIn ? Tokens.Accent : Tokens.Ink;

    /// <summary>The lead-in disc's outline width.</summary>
    public double LeadInBorder => Math.Max(1, RingWidth / 3);

    /// <summary>The numerals' style: the one passed, or the overlay's scaled to this disc.</summary>
    public MovezTextStyle ResolvedNumeralStyle =>
        NumeralStyle ?? Scaled(Size >= LabelThreshold ? MovezType.DiscNumerals : MovezType.PanelDisc, NumeralRatio);

    /// <summary>Whether the label is drawn under the numerals.</summary>
    public bool ShowsLabel => Label is not null && Size >= LabelThreshold;

    public MovezTextStyle LabelStyle => Scaled(MovezType.DiscLabel, LabelRatio);

    public MovezColor LabelColour => NumeralColour.Opacity(0.72);

    /// <summary>The gap between the numerals and the label.</summary>
    public double LabelSpacing => Size * 0.008;

    /// <summary>The style at this disc's size, never smaller than the tray glyph needs.</summary>
    private MovezTextStyle Scaled(MovezTextStyle style, double ratio) =>
        style with { Size = Math.Max(11, Math.Round(Size * ratio, MidpointRounding.AwayFromZero)) };
}
