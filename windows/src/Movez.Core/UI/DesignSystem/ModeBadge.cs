using Movez.Core.Modes;

namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// The words of the mode badge, which the panels and overlays put in their eyebrows. The badge's
/// drawing lives in the app; what it says is decided here so the view models can be tested
/// without it.
/// </summary>
public static class ModeBadge
{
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

    /// <summary>
    /// The badge's words. In a capitals style the name is the definition's eyebrow word, which is
    /// already cased as the design writes it, because uppercasing the display name would turn
    /// "100s" into "100S".
    /// </summary>
    public static string Text(ModeDefinition definition, Label label, bool inCapitals = false) => label switch
    {
        Label.BreakEyebrow => definition.BreakEyebrow,
        Label.MicroBreakEyebrow => definition.MicroBreakEyebrow,
        Label.Name => inCapitals ? definition.EyebrowWord : definition.DisplayName,
        _ => "",
    };
}
