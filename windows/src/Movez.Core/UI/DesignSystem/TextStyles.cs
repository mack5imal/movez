namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// A font weight on Manrope's axis, as the OpenType weight class. The Mac names these by
/// <c>NSFont.Weight</c>; the five the app uses are the five static instances the Windows build
/// cuts from the variable font.
/// </summary>
public enum MovezFontWeight
{
    Regular = 400,
    Medium = 500,
    Semibold = 600,
    Bold = 700,
    Heavy = 800,
}

/// <summary>
/// One line of the handoff's type scale: size, weight, tracking in em, line height and case. The
/// port of Swift's <c>MovezTextStyle</c>; the font-dependent line spacing is the app's, since it
/// needs the font's own metrics.
/// </summary>
public readonly record struct MovezTextStyle(
    double Size,
    MovezFontWeight Weight,
    double TrackingEm = 0,
    double LineHeight = 1,
    bool Uppercase = false)
{
    /// <summary>The handoff writes tracking in em; the drawing wants points.</summary>
    public double Tracking => TrackingEm * Size;
}

/// <summary>The full type scale. Every surface pulls from here so no screen invents its own size.</summary>
public static class MovezType
{
    // Overlay
    public static readonly MovezTextStyle EyebrowOverlay = new(18, MovezFontWeight.Semibold, TrackingEm: 0.1, Uppercase: true);
    public static readonly MovezTextStyle OverlayName = new(80, MovezFontWeight.Bold, TrackingEm: -0.035);
    public static readonly MovezTextStyle OverlayNameSide = new(56, MovezFontWeight.Bold, TrackingEm: -0.035);
    public static readonly MovezTextStyle Instruction = new(28, MovezFontWeight.Regular, LineHeight: 1.45);
    public static readonly MovezTextStyle InstructionSide = new(24, MovezFontWeight.Regular, LineHeight: 1.45);
    public static readonly MovezTextStyle HelperLink = new(18, MovezFontWeight.Semibold);
    public static readonly MovezTextStyle DiscNumerals = new(84, MovezFontWeight.Semibold, TrackingEm: -0.04);
    public static readonly MovezTextStyle DiscLabel = new(16, MovezFontWeight.Bold, TrackingEm: 0.12, Uppercase: true);
    public static readonly MovezTextStyle StripNumber = new(24, MovezFontWeight.Heavy);
    public static readonly MovezTextStyle StripName = new(17, MovezFontWeight.Regular);
    public static readonly MovezTextStyle EndTitle = new(84, MovezFontWeight.Bold, TrackingEm: -0.035);
    public static readonly MovezTextStyle EndBody = new(28, MovezFontWeight.Regular);
    public static readonly MovezTextStyle BackToWork = new(22, MovezFontWeight.Bold);
    public static readonly MovezTextStyle SideToggle = new(30, MovezFontWeight.Bold);

    /// <summary>The movement name on a rep-based set, smaller than <see cref="OverlayName"/> to make room for the meter.</summary>
    public static readonly MovezTextStyle SetName = new(56, MovezFontWeight.Bold, TrackingEm: -0.03);
    public static readonly MovezTextStyle SetKicker = new(20, MovezFontWeight.Semibold);
    public static readonly MovezTextStyle Dose = new(28, MovezFontWeight.Bold, TrackingEm: -0.015);
    public static readonly MovezTextStyle DoseModifier = new(20, MovezFontWeight.Semibold);
    public static readonly MovezTextStyle RepCounter = new(28, MovezFontWeight.Bold, TrackingEm: -0.015);
    public static readonly MovezTextStyle UpNext = new(28, MovezFontWeight.Semibold);

    /// <summary>The compact SideToggle that sits at the end of the dose line.</summary>
    public static readonly MovezTextStyle SidePillCompact = new(22, MovezFontWeight.Bold);

    // Panels
    public static readonly MovezTextStyle EyebrowPanel = new(11, MovezFontWeight.Semibold, TrackingEm: 0.1, Uppercase: true);
    public static readonly MovezTextStyle PanelTitle = new(20, MovezFontWeight.Bold, TrackingEm: -0.015);
    public static readonly MovezTextStyle PanelBody = new(13, MovezFontWeight.Regular, LineHeight: 1.45);
    public static readonly MovezTextStyle PanelDisc = new(17, MovezFontWeight.Bold);
    public static readonly MovezTextStyle PanelButton = new(13, MovezFontWeight.Semibold);
    public static readonly MovezTextStyle Badge = new(12.5, MovezFontWeight.Regular);

    /// <summary>The dose line in a micro panel, drawn in accent.</summary>
    public static readonly MovezTextStyle PanelDose = new(20, MovezFontWeight.Bold, TrackingEm: -0.015);

    /// <summary>
    /// Weight guidance is an info badge that runs to several lines, so it sets a real line height,
    /// with its lead sentence in the heavier weight.
    /// </summary>
    public static readonly MovezTextStyle Guidance = new(12.5, MovezFontWeight.Regular, LineHeight: 1.45);
    public static readonly MovezTextStyle GuidanceLead = new(12.5, MovezFontWeight.Semibold, LineHeight: 1.45);
    public static readonly MovezTextStyle ToastTitle = new(14, MovezFontWeight.Bold);
    public static readonly MovezTextStyle ToastBody = new(12, MovezFontWeight.Regular);

    // Menu
    public static readonly MovezTextStyle MenuRow = new(13, MovezFontWeight.Medium);
    public static readonly MovezTextStyle MenuTitle = new(14, MovezFontWeight.Bold);
    public static readonly MovezTextStyle MenuSecondary = new(12, MovezFontWeight.Regular);
    public static readonly MovezTextStyle MenuDisc = new(14, MovezFontWeight.Bold);

    // Settings
    public static readonly MovezTextStyle SettingsRow = new(13, MovezFontWeight.Medium);
    public static readonly MovezTextStyle SectionLabel = new(11, MovezFontWeight.Semibold, TrackingEm: 0.1, Uppercase: true);
    public static readonly MovezTextStyle SettingsTitle = new(13, MovezFontWeight.Bold);
    public static readonly MovezTextStyle Version = new(12, MovezFontWeight.Regular);
    public static readonly MovezTextStyle Segment = new(12, MovezFontWeight.Semibold);

    /// <summary>The sub-label under a Settings row label.</summary>
    public static readonly MovezTextStyle SettingsSub = new(12, MovezFontWeight.Regular, LineHeight: 1.4);

    /// <summary>Every style by its Swift name, in Swift's order, for the gallery and the font checks.</summary>
    public static readonly IReadOnlyList<(string Name, MovezTextStyle Style)> All =
    [
        ("eyebrowOverlay", EyebrowOverlay), ("overlayName", OverlayName), ("overlayNameSide", OverlayNameSide),
        ("instruction", Instruction), ("instructionSide", InstructionSide), ("helperLink", HelperLink),
        ("discNumerals", DiscNumerals), ("discLabel", DiscLabel), ("stripNumber", StripNumber),
        ("stripName", StripName), ("endTitle", EndTitle), ("endBody", EndBody),
        ("backToWork", BackToWork),
        ("sideToggle", SideToggle), ("eyebrowPanel", EyebrowPanel), ("panelTitle", PanelTitle),
        ("panelBody", PanelBody), ("panelDisc", PanelDisc), ("panelButton", PanelButton),
        ("badge", Badge), ("toastTitle", ToastTitle), ("toastBody", ToastBody),
        ("menuRow", MenuRow), ("menuTitle", MenuTitle), ("menuSecondary", MenuSecondary),
        ("menuDisc", MenuDisc), ("settingsRow", SettingsRow), ("sectionLabel", SectionLabel),
        ("settingsTitle", SettingsTitle), ("version", Version), ("segment", Segment),
        ("setName", SetName), ("setKicker", SetKicker), ("dose", Dose), ("doseModifier", DoseModifier),
        ("repCounter", RepCounter), ("upNext", UpNext), ("sidePillCompact", SidePillCompact),
        ("panelDose", PanelDose), ("guidance", Guidance), ("guidanceLead", GuidanceLead),
        ("settingsSub", SettingsSub),
    ];
}
