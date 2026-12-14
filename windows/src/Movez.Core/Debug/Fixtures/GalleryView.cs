using Movez.Core.UI.DesignSystem;

namespace Movez.Core.Debug.Fixtures;

/// <summary>
/// What the design-system gallery draws that is data rather than layout: its strip rows, its small
/// discs and its swatches. Swift keeps these as statics on <c>GalleryView</c>; they live here so
/// the gallery tests run on any machine, and the app's gallery draws exactly these.
/// </summary>
public static class GalleryView
{
    /// <summary>One sequence-strip row on the page.</summary>
    public sealed record StripSample(string Label, IReadOnlyList<StripItem> Items, bool AllAccent = false);

    /// <summary>One colour swatch: its token name, how the handoff writes it, and the colour.</summary>
    public sealed record Swatch(string Name, string Label, MovezColor Color);

    /// <summary>
    /// Built from explicit lengths of the five-block fixture, so each row draws what its label
    /// says. The fixture grew to five names when every break took the five-block shape (28), and
    /// rows built for four drew five and six columns, one with two items sharing an id.
    /// </summary>
    public static IReadOnlyList<StripSample> StripSamples { get; } =
    [
        new("3 columns", SnapshotFixtures.Strip(currentIndex: 1).Take(3).ToList()),
        new("4 columns · current is a /side block, left half", SnapshotFixtures.Strip(currentIndex: 2, sideIndex: 0).Take(4).ToList()),
        new("5 columns", SnapshotFixtures.Strip(currentIndex: 3)),
        new("all accent · end of break", SnapshotFixtures.Strip(currentIndex: 4), AllAccent: true),
    ];

    /// <summary>The small discs as the heads-up and the menu draw them, with the numeral style each passes.</summary>
    public static TimerDisc PanelDiscSample { get; } = new(
        Tokens.Metric.PanelDisc, Progress: 0.4, Numerals: "1:00", Label: null, NumeralStyle: MovezType.PanelDisc);

    public static TimerDisc MenuDiscSample { get; } = new(
        Tokens.Metric.MenuDisc, Progress: 0.65, Numerals: "32", Label: null, NumeralStyle: MovezType.MenuDisc);

    public static IReadOnlyList<Swatch> Swatches { get; } =
    [
        new("ink", Tokens.Ink.HexString, Tokens.Ink),
        new("accent", Tokens.Accent.HexString, Tokens.Accent),
        new("text", Tokens.Text.HexString, Tokens.Text),
        new("text-2", Tokens.Text2.HexString, Tokens.Text2),
        new("text-3", Tokens.Text3.HexString, Tokens.Text3),
        new("warn", Tokens.Warn.HexString, Tokens.Warn),
        new("panel .92", "rgba(18,42,58,.92)", Tokens.Panel),
        new("panel solid", Tokens.PanelSolid.HexString, Tokens.PanelSolid),
        new("border .28", "rgba(127,200,183,.28)", Tokens.PanelBorder),
        new("dim .86", "rgba(8,22,34,.86)", Tokens.Dim),
    ];

    /// <summary>
    /// The words each type-scale row shows: the eyebrows a real eyebrow, the numerals a time, and
    /// everything else a movement name.
    /// </summary>
    public static string Sample(string styleName) => styleName switch
    {
        "eyebrowOverlay" or "eyebrowPanel" => "Movement break · micro-break",
        "discNumerals" or "panelDisc" or "menuDisc" => "0:42",
        "discLabel" => "Next →",
        _ => "March in place",
    };

    /// <summary>
    /// The display sizes are too tall for a gallery row, so they are shown at a readable size with
    /// their real weight and tracking.
    /// </summary>
    public static MovezTextStyle Capped(MovezTextStyle style) => style.Size > 34 ? style with { Size = 34 } : style;
}
