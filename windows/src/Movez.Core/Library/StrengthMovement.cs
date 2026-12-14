using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>
/// The strength library's nine movement patterns. Raw values are the id prefixes used in
/// <c>strength-library-v1.json</c>; they are distinct from <see cref="Bucket"/> so both libraries can load together.
/// </summary>
public enum StrengthBucket
{
    [RawValue("SQT")] Sqt,
    [RawValue("HNG")] Hng,
    [RawValue("PSH")] Psh,
    [RawValue("PUL")] Pul,
    [RawValue("BIC")] Bic,
    [RawValue("TRI")] Tri,
    [RawValue("COR")] Cor,
    [RawValue("ACC")] Acc,
    [RawValue("END")] End,
}

/// <summary>
/// Equipment a strength movement can be loaded with. Unlike v4's optional equipment, a strength
/// movement that lists any needs one of them; a bodyweight movement lists none.
/// </summary>
public enum StrengthEquipment
{
    [RawValue("dumbbells")] Dumbbells,
    [RawValue("kettlebell")] Kettlebell,
}

/// <summary>How heavy the weight should feel on a loaded movement.</summary>
public enum StrengthLoad
{
    [RawValue("light")] Light,
    [RawValue("moderate")] Moderate,
    [RawValue("heavy")] Heavy,
}

/// <summary>
/// Swift's <c>StrengthOverlap.Kind</c>. "Same" is the same exercise, so no-repeat rules treat the
/// two ids as one when modes are mixed in a day; "similar" is related but different enough to
/// share a day. It is a top-level type because C# cannot nest a type named <c>Kind</c> beside the
/// property of that name.
/// </summary>
public enum StrengthOverlapKind
{
    [RawValue("same")] Same,
    [RawValue("similar")] Similar,
}

public static class StrengthBucketExtensions
{
    public static IReadOnlyList<StrengthBucket> AllCases => RawValues.AllCases<StrengthBucket>();

    public static string RawValue(this StrengthBucket bucket) => RawValues.Of(bucket);
}

public static class StrengthEquipmentExtensions
{
    public static IReadOnlyList<StrengthEquipment> AllCases => RawValues.AllCases<StrengthEquipment>();

    public static string RawValue(this StrengthEquipment equipment) => RawValues.Of(equipment);
}

public static class StrengthLoadExtensions
{
    public static IReadOnlyList<StrengthLoad> AllCases => RawValues.AllCases<StrengthLoad>();

    public static string RawValue(this StrengthLoad load) => RawValues.Of(load);
}

/// <summary>Where a strength movement repeats, or nearly repeats, a movement-library movement.</summary>
public sealed record StrengthOverlap(string Id, StrengthOverlapKind Kind)
{
    internal static StrengthOverlap Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        var id = container.String("id");
        var kind = container.Enum<StrengthOverlapKind>("kind");
        return new StrengthOverlap(id, kind);
    }
}

/// <summary>One movement from <c>strength-library-v1.json</c>.</summary>
/// <remarks>
/// Kept separate from <see cref="Movement"/> so that movement mode's builders and golden picks
/// cannot change behaviour because a strength field was added; the two share only
/// <see cref="Region"/> and <see cref="MovementSetting"/>, whose raw values both libraries use verbatim.
/// </remarks>
public sealed record StrengthMovement
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required StrengthBucket Bucket { get; init; }
    public required ValueList<Region> Regions { get; init; }

    /// <summary>Display text only, usually a rep target; <see cref="BlockSeconds"/> is what the timer runs.</summary>
    public required string Dose { get; init; }

    public required bool PerSide { get; init; }
    public required int BlockSeconds { get; init; }
    public required int Difficulty { get; init; }
    public required ValueList<MovementSetting> Settings { get; init; }
    public required bool OnFloor { get; init; }
    public required ValueList<StrengthEquipment> Equipment { get; init; }

    /// <summary>
    /// True when the movement can be a working set while the user has equipment selected. Every
    /// equipment movement is; a bodyweight movement is only when it is hard enough to stand beside
    /// a loaded one (DECISIONS 71).
    /// </summary>
    public required bool Vigorous { get; init; }

    public StrengthLoad? Load { get; init; }
    public required bool GripDemand { get; init; }
    public required bool MicroEligible { get; init; }
    public required string Instructions { get; init; }
    public StrengthOverlap? V4Overlap { get; init; }

    /// <summary>True when the movement can be done with no equipment at all.</summary>
    public bool IsBodyweight => Equipment.Count == 0;

    /// <summary>Decodes in the order Swift's synthesized initializer decodes the properties.</summary>
    internal static StrengthMovement Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new StrengthMovement
        {
            Id = container.String("id"),
            Name = container.String("name"),
            Bucket = container.Enum<StrengthBucket>("bucket"),
            Regions = container.Array("regions", JsonValues.Enum<Region>),
            Dose = container.String("dose"),
            PerSide = container.Bool("per_side"),
            BlockSeconds = container.Int("block_seconds"),
            Difficulty = container.Int("difficulty"),
            Settings = container.Array("settings", JsonValues.Enum<MovementSetting>),
            OnFloor = container.Bool("on_floor"),
            Equipment = container.Array("equipment", JsonValues.Enum<StrengthEquipment>),
            Vigorous = container.Bool("vigorous"),
            Load = container.EnumIfPresent<StrengthLoad>("load"),
            GripDemand = container.Bool("grip_demand"),
            MicroEligible = container.Bool("micro_eligible"),
            Instructions = container.String("instructions"),
            V4Overlap = container.DecodeIfPresent("v4_overlap", StrengthOverlap.Decode),
        };
    }
}

/// <summary>A bucket as the strength library declares it, with the count the loader checks against.</summary>
public sealed record StrengthBucketInfo(StrengthBucket Id, string Name, int Count)
{
    internal static StrengthBucketInfo Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        var id = container.Enum<StrengthBucket>("id");
        var name = container.String("name");
        var count = container.Int("count");
        return new StrengthBucketInfo(id, name, count);
    }
}
