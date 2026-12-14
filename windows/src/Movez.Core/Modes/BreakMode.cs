using Movez.Core.Library;

namespace Movez.Core.Modes;

/// <summary>
/// The kinds of break the app can serve. The raw value is what <c>SettingsStore</c> persists, so a
/// case is never renamed.
/// </summary>
/// <remarks>
/// Everything a mode looks like or draws from (its name, glyphs, library and settings group) lives
/// in its <see cref="ModeDefinition"/>, not here: a new mode is a new case plus a new definition,
/// and nothing outside <c>Modes/</c> asks which case it is holding.
/// </remarks>
public enum BreakMode
{
    [RawValue("movement")] Movement,
    [RawValue("strength")] Strength,
}

public static class BreakModeExtensions
{
    /// <summary>The mode a fresh install, or a stored value this build does not know, starts in.</summary>
    public const BreakMode Fallback = BreakMode.Movement;

    public static IReadOnlyList<BreakMode> AllCases => RawValues.AllCases<BreakMode>();

    public static string RawValue(this BreakMode mode) => RawValues.Of(mode);

    /// <summary>The mode with this raw value, or null for one this build does not know.</summary>
    public static BreakMode? From(string raw) => RawValues.From<BreakMode>(raw);

    public static ModeDefinition Definition(this BreakMode mode) =>
        // Every case has a definition in the standard table; a missing one is a programming error
        // caught by ModeExtensibilityTests, not something to recover from.
        ModeDefinitionTable.Standard.Definition(mode.RawValue())
            ?? throw new InvalidOperationException($"no mode definition for {mode.RawValue()}");
}
