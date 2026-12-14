using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;

namespace Movez.Core.Settings;

/// <summary>
/// The user's settings. So far the values the mode builders and the mode switch read, held in
/// memory with the defaults a fresh install gets on the Mac; the rest of settings and their
/// persistence arrive with the settings port, in this same class, so every caller keeps reading
/// them by the names Swift gives them.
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

    public IReadOnlySet<Equipment> Equipment { get; set; } = new HashSet<Equipment>();

    public int DifficultyCap { get; set; } = 2;

    public IReadOnlySet<string> ExcludedMovementIds { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    public Focus Focus { get; set; } = Focus.None;

    /// <summary>
    /// Whether there is a wall to lean on, floor the user is willing to get down on, and stairs
    /// nearby. All three default to yes, which serves the whole library.
    /// </summary>
    public bool WallAvailable { get; set; } = true;

    public bool FloorAvailable { get; set; } = true;

    public bool StairsAvailable { get; set; } = true;

    /// <summary>
    /// The mode the next break is served in. Change it through <see cref="ModeSwitch"/>, which
    /// holds back a first switch until the mode has been set up.
    /// </summary>
    public BreakMode Mode { get; set; } = BreakModeExtensions.Fallback;

    /// <summary>
    /// Whether the user has confirmed the Strength setup once. Until then a switch to Strength
    /// opens the setup and leaves the mode alone.
    /// </summary>
    public bool StrengthSetUp { get; set; }

    public IReadOnlySet<StrengthEquipment> StrengthEquipment { get; set; } = new HashSet<StrengthEquipment>();

    public bool StrengthSolidWallNearby { get; set; } = true;

    public int StrengthBreaksPerDay { get; set; } = StrengthBreaksDefault;

    public int StrengthDifficultyCap { get; set; } = StrengthDifficultyDefault;

    public StrengthFocus StrengthFocus { get; set; } = StrengthFocus.None;

    public IReadOnlySet<string> StrengthExcludedIds { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>What the user has said they do not have, so no movement that needs it is served.</summary>
    public IReadOnlySet<Requirement> UnavailableRequirements
    {
        get
        {
            var unavailable = new HashSet<Requirement>();
            if (!WallAvailable)
            {
                unavailable.Add(Requirement.Wall);
            }
            if (!FloorAvailable)
            {
                unavailable.Add(Requirement.Floor);
            }
            if (!StairsAvailable)
            {
                unavailable.Add(Requirement.Stairs);
            }
            return unavailable;
        }
    }
}
