namespace Movez.Core.Settings;

/// <summary>
/// The user's settings. So far only the strength defaults the builders and their tests read; the
/// stored values and their persistence arrive with the rest of settings, in this same class, so
/// every caller keeps reading the defaults by the names Swift gives them.
/// </summary>
public sealed partial class SettingsStore
{
    /// <summary>The strength breaks a day the owner chose as the default.</summary>
    public const int StrengthBreaksDefault = 3;

    /// <summary>
    /// Strength starts at Beginner, below the movement cap's Moderate: loaded work is the riskier
    /// place to start too high.
    /// </summary>
    public const int StrengthDifficultyDefault = 1;
}
