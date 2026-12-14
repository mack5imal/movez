using System.Globalization;

namespace Movez.Core.UI.DesignSystem;

/// <summary>A colour as the design writes it: sRGB channels from 0 to 1, and an alpha.</summary>
/// <remarks>
/// The port of Swift's <c>MovezColor</c>, kept as components so tests can assert the exact values
/// rather than trusting a hex literal that has been retyped four times. It lives in the
/// platform-neutral layer so the palette's legibility is checked once, by <see cref="Contrast"/>,
/// and the app paints with brushes made from these same values.
/// </remarks>
public readonly record struct MovezColor(double Red, double Green, double Blue, double Alpha = 1)
{
    /// <summary>A colour from its 0xRRGGBB hex.</summary>
    public static MovezColor Hex(uint hex, double alpha = 1) => new(
        ((hex >> 16) & 0xFF) / 255.0,
        ((hex >> 8) & 0xFF) / 255.0,
        (hex & 0xFF) / 255.0,
        alpha);

    /// <summary>0–255 components, which is how the handoff writes the rgba() colours.</summary>
    public readonly record struct Components(int Red, int Green, int Blue);

    /// <summary>
    /// The components on the 0–255 scale. Swift's <c>rounded()</c> rounds halves away from zero,
    /// where .NET's default would round them to even.
    /// </summary>
    public Components Rgb255 => new(Channel(Red), Channel(Green), Channel(Blue));

    /// <summary>"#7fc8b7": lower-case, as the Mac formats it.</summary>
    public string HexString
    {
        get
        {
            var components = Rgb255;
            return string.Create(CultureInfo.InvariantCulture, $"#{components.Red:x2}{components.Green:x2}{components.Blue:x2}");
        }
    }

    public MovezColor Opacity(double alpha) => this with { Alpha = alpha };

    private static int Channel(double value) => (int)Math.Round(value * 255, MidpointRounding.AwayFromZero);
}

/// <summary>A shadow from the handoff. The port of Swift's <c>MovezShadow</c>.</summary>
public readonly record struct MovezShadow
{
    /// <summary>The handoff writes blur radius; SwiftUI's <c>radius</c> is roughly half of a CSS blur.</summary>
    public MovezShadow(double cssBlur, double offsetY, double opacity)
    {
        Radius = cssBlur / 2;
        OffsetY = offsetY;
        Opacity = opacity;
    }

    /// <summary>SwiftUI's shadow radius: half the CSS blur the handoff writes.</summary>
    public double Radius { get; }

    public double OffsetY { get; }

    public double Opacity { get; }

    /// <summary>The blur as the handoff writes it, which is what a WPF blur radius is set from.</summary>
    public double CssBlur => Radius * 2;
}

/// <summary>A width and height in points: Swift's <c>CGSize</c> where a token is one.</summary>
public readonly record struct MovezSize(double Width, double Height);

/// <summary>
/// Every colour, radius, shadow and metric in Movez, taken verbatim from the design handoff. The
/// port of Swift's <c>Tokens</c>: the same names, in PascalCase, with the same values, which a
/// test checks against <c>Tokens.swift</c> itself.
/// </summary>
public static class Tokens
{
    // Colours

    public static readonly MovezColor Ink = MovezColor.Hex(0x0816_1F);
    public static readonly MovezColor Accent = MovezColor.Hex(0x7FC8_B7);
    public static readonly MovezColor Text = MovezColor.Hex(0xE6F1_EE);
    public static readonly MovezColor Text2 = MovezColor.Hex(0xA9C3_C0);
    public static readonly MovezColor Text3 = MovezColor.Hex(0x5A7A_86);
    public static readonly MovezColor Warn = MovezColor.Hex(0xE2A4_5F);

    /// <summary>The panel fill at its three weights, plus the solid settings window.</summary>
    public static readonly MovezColor Panel = new(18 / 255.0, 42 / 255.0, 58 / 255.0, 0.92);
    public static readonly MovezColor PanelSmall = Panel.Opacity(0.94);
    public static readonly MovezColor PanelMenu = Panel.Opacity(0.96);
    public static readonly MovezColor PanelSolid = MovezColor.Hex(0x1228_3A);

    public static readonly MovezColor PanelBorder = Accent.Opacity(0.28);
    public static readonly MovezColor AccentTint = Accent.Opacity(0.14);
    public static readonly MovezColor AccentTintSegmented = Accent.Opacity(0.12);
    public static readonly MovezColor AccentTintBadge = Accent.Opacity(0.10);
    public static readonly MovezColor SecondaryBorder = Accent.Opacity(0.35);

    public static readonly MovezColor Rule = Accent.Opacity(0.18);
    public static readonly MovezColor RuleInactive = Accent.Opacity(0.25);
    public static readonly MovezColor RuleSettings = Accent.Opacity(0.14);

    /// <summary>The screen dim behind the overlay, and the lighter dim of the end state.</summary>
    public static readonly MovezColor Dim = new(8 / 255.0, 22 / 255.0, 34 / 255.0, 0.86);

    /// <summary>The unfilled part of a timer ring, drawn on the accent disc.</summary>
    public static readonly MovezColor RingTrack = Ink.Opacity(0.15);
    public static readonly MovezColor ToggleOffTrack = new(1, 1, 1, 0.2);
    public static readonly MovezColor EmptyRing = Accent.Opacity(0.25);

    /// <summary>
    /// The tray icon is drawn as a template: only each pixel's alpha is kept and the shell's own
    /// ink is put back, so its tokens are opacities of one template colour rather than colours
    /// of their own.
    /// </summary>
    public static readonly MovezColor TemplateInk = new(0, 0, 0);

    /// <summary>The unelapsed part of the icon's ring.</summary>
    public static readonly MovezColor IconTrack = TemplateInk.Opacity(IconTrackAlpha);

    /// <summary>The dashed ring while paused.</summary>
    public static readonly MovezColor IconPaused = TemplateInk.Opacity(IconPausedAlpha);

    /// <summary>The ring and the glyph off hours: still there, just quieter.</summary>
    public static readonly MovezColor IconOffhours = TemplateInk.Opacity(IconOffhoursAlpha);

    /// <summary>The ring while away.</summary>
    public static readonly MovezColor IconAway = TemplateInk.Opacity(IconAwayAlpha);

    // The icon's alphas on their own, for the code that needs only the number.
    public const double IconTrackAlpha = 0.35;
    public const double IconPausedAlpha = 0.75;
    public const double IconOffhoursAlpha = 0.55;
    public const double IconAwayAlpha = 0.60;

    /// <summary>The backdrop blur behind the overlay dim, in points.</summary>
    public const double BackdropBlur = 24;

    /// <summary>
    /// The stand-in desktop and menu bars the snapshots frame panels and menus against. They are
    /// context for the reviewer, not part of the design, but they live here so that no colour value
    /// is written anywhere else.
    /// </summary>
    public static class Backdrop
    {
        public static readonly MovezColor MenuDesktop = MovezColor.Hex(0xD9D6_CF);
        public static readonly MovezColor PanelDesktop = MovezColor.Hex(0xEFED_E7);
        public static readonly MovezColor PanelDesktopCard = MovezColor.Hex(0xF7F5_F0);
        public static readonly MovezColor LightBar = MovezColor.Hex(0xF2F0_EA);
        public static readonly MovezColor LightBarInk = MovezColor.Hex(0x2A30_35);
        public static readonly MovezColor DarkBar = MovezColor.Hex(0x1F1F_1F);
        public static readonly MovezColor DarkBarInk = MovezColor.Hex(0xEDED_ED);

        /// <summary>The gradient the overlay snapshots put behind the dim, top-leading to bottom-trailing.</summary>
        public static readonly MovezColor OverlayDesktopTop = new(0.29, 0.36, 0.40);
        public static readonly MovezColor OverlayDesktopBottom = new(0.17, 0.23, 0.28);
    }

    public static class Radius
    {
        public const double Overlay = 36;
        public const double Panel = 20;
        public const double Toast = 16;
        public const double Menu = 12;
        public const double Row = 7;
        public const double Settings = 12;
        public const double Pill = 999;
        public const double Select = 8;
        public const double Badge = 10;

        /// <summary>A segment of the stepped rep meter.</summary>
        public const double LadderSegment = 6;
    }

    public static class Shadow
    {
        public static readonly MovezShadow Overlay = new(cssBlur: 100, offsetY: 40, opacity: 0.5);
        public static readonly MovezShadow Panel = new(cssBlur: 60, offsetY: 24, opacity: 0.45);
        public static readonly MovezShadow Menu = new(cssBlur: 50, offsetY: 18, opacity: 0.45);
        public static readonly MovezShadow Disc = new(cssBlur: 60, offsetY: 30, opacity: 0.5);
    }

    public static class Metric
    {
        public static readonly MovezSize OverlayCard = new(1000, 660);
        public const double OverlayDisc = 300;

        /// <summary>
        /// The disc's centre sits on the card's right edge this far below its top: on a 1440×900
        /// screen the handoff puts the card at (220, 130) and the disc at (1070, 60).
        /// </summary>
        public const double OverlayDiscCentreBelowTop = 80;

        /// <summary>The heads-up, micro-break and toast panels' width, in points.</summary>
        public const double PanelWidth = 400;

        /// <summary>The deferred heads-up widens to fit its badge.</summary>
        public const double PanelWidthDeferred = 420;
        public const double PanelDisc = 64;
        public const double ToastWidth = 380;
        public const double MenuWidth = 264;
        public const double MenuDisc = 40;
        public static readonly MovezSize Settings = new(760, 700);
        public static readonly MovezSize Togglesize = new(38, 22);
        public const double StripGap = 16;
        public const double StripRule = 3;
        public const double PanelRingStroke = 2.5;
        public static readonly MovezSize RepMeter = new(64, 264);

        /// <summary>The fill never drops below one pill's worth, so the meter is never read as empty.</summary>
        public const double RepMeterMinFill = 64;
        public const double RepMeterColumn = 180;
        public const double LadderGap = 4;

        /// <summary>The tray icon's size, in points.</summary>
        public const double MenuBarIcon = 18;
    }
}
