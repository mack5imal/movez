using Movez.Core.Modes;

namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// The mode badge: the mode's glyph in accent, then its name or eyebrow in the surrounding text
/// style.
/// </summary>
/// <remarks>
/// The port of Swift's <c>ModeBadge</c> without its drawing, which the app does from these values.
/// Every surface that names a break shows one, so the mode is legible by its glyph and its word
/// rather than by colour: the glyph is accent in every mode and nothing about the badge changes
/// colour between modes. Its glyph and words come from the <see cref="ModeDefinition"/>, so a mode
/// added later gets a badge by being defined. Swift's static <c>text(for:label:inCapitals:)</c> is
/// <see cref="TextFor"/> here, because C# cannot give a method and the <see cref="Text"/> property
/// one name.
/// </remarks>
public sealed record ModeBadge(
    ModeDefinition Definition,
    ModeBadge.BadgeSize Size = ModeBadge.BadgeSize.Panel,
    ModeBadge.Label LabelKind = ModeBadge.Label.BreakEyebrow,
    MovezTextStyle? Style = null)
{
    /// <summary>The design's five placements, each with its own glyph size and gap. Swift's <c>ModeBadge.Size</c>.</summary>
    public enum BadgeSize
    {
        Overlay,
        Panel,
        Dropdown,
        Settings,
        WeightGuidance,
    }

    /// <summary>What the badge says after its glyph.</summary>
    public enum Label
    {
        /// <summary>"STRENGTH BREAK"</summary>
        BreakEyebrow,

        /// <summary>"STRENGTH MICRO-BREAK"</summary>
        MicroBreakEyebrow,

        /// <summary>"Strength"</summary>
        Name,

        /// <summary>The glyph alone, for a collapsed mode button.</summary>
        GlyphOnly,
    }

    public MovezColor TextColor { get; init; } = Tokens.Accent;

    /// <summary>Accent everywhere except on a selected segment, where the glyph sits on the accent fill.</summary>
    public MovezColor GlyphColor { get; init; } = Tokens.Accent;

    /// <summary>The glyph the definition names.</summary>
    public ModeGlyph? Glyph => ModeGlyph.Badge(Definition);

    /// <summary>The words the badge shows, exactly as rendered.</summary>
    public string Text => TextFor(Definition, LabelKind, (Style ?? DefaultStyle(Size)).Uppercase);

    /// <summary>
    /// The style the text is drawn in. The style's own uppercasing never touches a mode word: an
    /// eyebrow and a name in capitals are already cased, and that is what keeps the lowercase "s"
    /// in "100s BREAK" and "100s".
    /// </summary>
    public MovezTextStyle ResolvedStyle
    {
        get
        {
            var resolved = Style ?? DefaultStyle(Size);
            return LabelKind == Label.GlyphOnly ? resolved : resolved with { Uppercase = false };
        }
    }

    /// <summary>The glyph's side at each placement.</summary>
    public static double GlyphSize(BadgeSize size) => size switch
    {
        BadgeSize.Overlay => 22,
        BadgeSize.Panel => 13,
        BadgeSize.Dropdown or BadgeSize.Settings => 14,
        _ => 16,
    };

    /// <summary>The gap from the glyph to the words at each placement.</summary>
    public static double Gap(BadgeSize size) => size switch
    {
        BadgeSize.Overlay => 10,
        BadgeSize.Panel or BadgeSize.Dropdown or BadgeSize.Settings => 6,
        _ => 8,
    };

    /// <summary>The text style the badge takes when the caller does not pass the surrounding one.</summary>
    public static MovezTextStyle DefaultStyle(BadgeSize size) => size switch
    {
        BadgeSize.Overlay => MovezType.EyebrowOverlay,
        BadgeSize.Panel => MovezType.EyebrowPanel,
        BadgeSize.Dropdown or BadgeSize.Settings => MovezType.Segment,
        _ => MovezType.GuidanceLead,
    };

    /// <summary>
    /// The badge's words. In a capitals style the name is the definition's eyebrow word, which is
    /// already cased as the design writes it, because uppercasing the display name would turn
    /// "100s" into "100S".
    /// </summary>
    public static string TextFor(ModeDefinition definition, Label label, bool inCapitals = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return label switch
        {
            Label.BreakEyebrow => definition.BreakEyebrow,
            Label.MicroBreakEyebrow => definition.MicroBreakEyebrow,
            Label.Name => inCapitals ? definition.EyebrowWord : definition.DisplayName,
            _ => "",
        };
    }
}
