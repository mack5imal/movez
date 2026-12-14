using Movez.Core.Settings;

namespace Movez.Core.Modes;

/// <summary>The Settings section that holds a mode's own settings, shown in place of the other modes'.</summary>
/// <param name="Id">The section's id, which the Settings window keys its sections on.</param>
/// <param name="Title">The section header, in the design's capitals.</param>
public sealed record ModeSettingsGroup(string Id, string Title)
{
    public static ModeSettingsGroup Movements { get; } = new("movements", "MOVEMENTS");

    public static ModeSettingsGroup Strength { get; } = new("strength", "STRENGTH");
}

/// <summary>Everything that makes one mode look and behave like itself.</summary>
/// <remarks>
/// This is the only place a mode is mapped to its looks: surfaces read the name, eyebrow, glyphs
/// and settings group from here, and its library and builders are wired in
/// <see cref="ModeBuilderTable"/>, so serving a third mode means adding a definition and a builder
/// rather than another branch at every call site.
/// </remarks>
public sealed record ModeDefinition
{
    /// <summary>Matches the <see cref="BreakMode"/> raw value for a real mode.</summary>
    public required string Id { get; init; }

    /// <summary>The name in the mode control and badges: "Movement".</summary>
    public required string DisplayName { get; init; }

    /// <summary>The word in front of BREAK and MICRO-BREAK in an eyebrow: "MOVEMENT".</summary>
    public required string EyebrowWord { get; init; }

    /// <summary>The glyph <c>ModeBadge</c> draws, by identifier; the vectors live with the badge.</summary>
    public required string BadgeGlyph { get; init; }

    /// <summary>
    /// The glyph drawn inside the menu-bar circle. The design uses the badge glyph, but it is kept
    /// separate so the two can diverge without touching the badge.
    /// </summary>
    public required string MenuBarGlyph { get; init; }

    public required ModeSettingsGroup SettingsGroup { get; init; }

    /// <summary>
    /// Whether the mode's setup has been confirmed, so a switch to it can apply straight away. Null
    /// for a mode with nothing to set up; while it reads false, a switch opens the setup instead.
    /// A function rather than a property name because the store is read on the UI thread.
    /// </summary>
    public required Func<SettingsStore, bool>? IsSetUp { get; init; }

    /// <summary>"MOVEMENT BREAK"</summary>
    public string BreakEyebrow => $"{EyebrowWord} BREAK";

    /// <summary>"MOVEMENT MICRO-BREAK"</summary>
    public string MicroBreakEyebrow => $"{EyebrowWord} MICRO-BREAK";

    public static ModeDefinition Movement { get; } = new()
    {
        Id = BreakMode.Movement.RawValue(),
        DisplayName = "Movement",
        EyebrowWord = "MOVEMENT",
        BadgeGlyph = "mode.movement",
        MenuBarGlyph = "mode.movement",
        SettingsGroup = ModeSettingsGroup.Movements,
        IsSetUp = null,
    };

    public static ModeDefinition Strength { get; } = new()
    {
        Id = BreakMode.Strength.RawValue(),
        DisplayName = "Strength",
        EyebrowWord = "STRENGTH",
        BadgeGlyph = "mode.strength",
        MenuBarGlyph = "mode.strength",
        SettingsGroup = ModeSettingsGroup.Strength,
        IsSetUp = settings => settings.StrengthSetUp,
    };

    /// <summary>
    /// Two definitions are the same mode when every value part matches; the set-up check is code,
    /// so it takes no part.
    /// </summary>
    public bool Equals(ModeDefinition? other) =>
        other is not null
        && Id == other.Id && DisplayName == other.DisplayName && EyebrowWord == other.EyebrowWord
        && BadgeGlyph == other.BadgeGlyph && MenuBarGlyph == other.MenuBarGlyph
        && SettingsGroup == other.SettingsGroup;

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);

    /// <summary>Every real mode's definition, in the order the mode controls list them.</summary>
    public static IReadOnlyList<ModeDefinition> All => ModeDefinitionTable.Standard.Definitions;
}

/// <summary>An ordered set of mode definitions with lookup by id.</summary>
/// <remarks>
/// The app uses <see cref="Standard"/>; a test builds its own table with an extra definition to
/// show that a new mode is served by lookup alone.
/// </remarks>
public sealed class ModeDefinitionTable(IReadOnlyList<ModeDefinition> definitions)
{
    public IReadOnlyList<ModeDefinition> Definitions { get; } = definitions;

    public static ModeDefinitionTable Standard { get; } = new([ModeDefinition.Movement, ModeDefinition.Strength]);

    public ModeDefinition? Definition(string id) => Definitions.FirstOrDefault(definition => definition.Id == id);

    public IReadOnlyList<string> Ids => Definitions.Select(definition => definition.Id).ToList();
}
