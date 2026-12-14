namespace Movez.Core.Library;

/// <summary>Body regions as normalised by the library generator. Raw values match <c>schema.regions</c> exactly.</summary>
public enum Region
{
    [RawValue("Adductor")] Adductor,
    [RawValue("Arm")] Arm,
    [RawValue("Breath")] Breath,
    [RawValue("Calf/Ankle")] CalfAnkle,
    [RawValue("Chest")] Chest,
    [RawValue("Eyes")] Eyes,
    [RawValue("Foot/Shin")] FootShin,
    [RawValue("Full")] Full,
    [RawValue("Glute")] Glute,
    [RawValue("Ham")] Hamstring,
    [RawValue("Hip")] Hip,
    [RawValue("L-spine/Core")] LumbarCore,
    [RawValue("Neck")] Neck,
    [RawValue("Quad")] Quad,
    [RawValue("Shoulder")] Shoulder,
    [RawValue("T-spine")] Thoracic,
    [RawValue("Wrist/Forearm")] WristForearm,
}

public static class RegionExtensions
{
    public static IReadOnlyList<Region> AllCases => RawValues.AllCases<Region>();

    public static string RawValue(this Region region) => RawValues.Of(region);

    public static string DisplayName(this Region region) => region.RawValue();
}
