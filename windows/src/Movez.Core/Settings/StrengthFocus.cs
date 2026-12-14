using Movez.Core.Library;

namespace Movez.Core.Settings;

/// <summary>
/// The optional emphasis for strength breaks. Separate from the movement <c>Focus</c> because the
/// two modes ask different questions: movement focus is about mobility regions, strength focus
/// about which muscles get the extra sets. The raw value is what the settings store persists.
/// </summary>
public enum StrengthFocus
{
    [RawValue("none")] None,
    [RawValue("moreLegsAndGlutes")] MoreLegsAndGlutes,
    [RawValue("moreBackAndShoulders")] MoreBackAndShoulders,
    [RawValue("moreCore")] MoreCore,
    [RawValue("moreArms")] MoreArms,
}

public static class StrengthFocusExtensions
{
    public static IReadOnlyList<StrengthFocus> AllCases => RawValues.AllCases<StrengthFocus>();

    public static string RawValue(this StrengthFocus focus) => RawValues.Of(focus);

    public static string DisplayName(this StrengthFocus focus) => focus switch
    {
        StrengthFocus.None => "None",
        StrengthFocus.MoreLegsAndGlutes => "More legs and glutes",
        StrengthFocus.MoreBackAndShoulders => "More back and shoulders",
        StrengthFocus.MoreCore => "More core",
        StrengthFocus.MoreArms => "More arms",
        _ => throw new ArgumentOutOfRangeException(nameof(focus), focus, null),
    };

    /// <summary>
    /// The regions this focus weights up, ×3, in every draw of a strength break: the warm-up and
    /// the cool-down as well as the working sets (DECISIONS 63).
    /// </summary>
    public static IReadOnlySet<Region> BoostedRegions(this StrengthFocus focus) => focus switch
    {
        StrengthFocus.None => new HashSet<Region>(),
        StrengthFocus.MoreLegsAndGlutes => new HashSet<Region> { Region.Quad, Region.Glute, Region.Hamstring, Region.Adductor },
        StrengthFocus.MoreBackAndShoulders => new HashSet<Region> { Region.Thoracic, Region.Shoulder },
        StrengthFocus.MoreCore => new HashSet<Region> { Region.LumbarCore },
        StrengthFocus.MoreArms => new HashSet<Region> { Region.Arm, Region.WristForearm },
        _ => throw new ArgumentOutOfRangeException(nameof(focus), focus, null),
    };
}

public static class StrengthEquipmentDisplay
{
    public static string DisplayName(this StrengthEquipment equipment) => equipment switch
    {
        StrengthEquipment.Dumbbells => "Dumbbells",
        StrengthEquipment.Kettlebell => "Kettlebell",
        _ => throw new ArgumentOutOfRangeException(nameof(equipment), equipment, null),
    };
}

/// <summary>What the first-switch setup asks for, saved together when the user confirms it.</summary>
public sealed record StrengthSetupChoices
{
    /// <summary>May be empty: a bodyweight-only setup is allowed (the spec overrides the design here).</summary>
    public IReadOnlySet<StrengthEquipment> Equipment { get; set; } = new HashSet<StrengthEquipment>();

    public bool SolidWallNearby { get; set; } = true;

    public int BreaksPerDay { get; set; } = SettingsStore.StrengthBreaksDefault;

    public int DifficultyCap { get; set; } = SettingsStore.StrengthDifficultyDefault;

    /// <summary>Swift compares the equipment as a set, so this does too.</summary>
    public bool Equals(StrengthSetupChoices? other) =>
        other is not null && Equipment.SetEquals(other.Equipment) && SolidWallNearby == other.SolidWallNearby
        && BreaksPerDay == other.BreaksPerDay && DifficultyCap == other.DifficultyCap;

    public override int GetHashCode() => HashCode.Combine(Equipment.Count, SolidWallNearby, BreaksPerDay, DifficultyCap);
}
