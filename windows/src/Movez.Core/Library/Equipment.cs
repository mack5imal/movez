namespace Movez.Core.Library;

/// <summary>Optional equipment. Every movement tagged with equipment has a bodyweight peer — see <see cref="Substitutions"/>.</summary>
public enum Equipment
{
    [RawValue("band")] Band,
    [RawValue("kettlebell_or_dumbbell")] KettlebellOrDumbbell,
    [RawValue("foam_roller")] FoamRoller,
    [RawValue("ball")] Ball,
}

public static class EquipmentExtensions
{
    public static IReadOnlyList<Equipment> AllCases => RawValues.AllCases<Equipment>();

    public static string RawValue(this Equipment equipment) => RawValues.Of(equipment);

    public static string DisplayName(this Equipment equipment) => equipment switch
    {
        Equipment.Band => "Band",
        Equipment.KettlebellOrDumbbell => "Kettlebell or dumbbell",
        Equipment.FoamRoller => "Roller",
        Equipment.Ball => "Ball",
        _ => throw new ArgumentOutOfRangeException(nameof(equipment), equipment, null),
    };
}
