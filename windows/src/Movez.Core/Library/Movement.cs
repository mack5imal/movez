using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>One movement from <c>movement-library-v4.json</c>.</summary>
public sealed record Movement
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required Bucket Bucket { get; init; }
    public required string BucketName { get; init; }
    public required ValueList<Region> Regions { get; init; }
    public required string Dose { get; init; }
    public required bool PerSide { get; init; }
    public required int Difficulty { get; init; }
    public required ValueList<MovementSetting> Settings { get; init; }

    /// <summary>
    /// What it cannot be done without. Required in the JSON, so an untagged movement fails to load
    /// rather than slipping through as needing nothing.
    /// </summary>
    public required ValueList<Requirement> Requires { get; init; }

    /// <summary>The family of near-duplicates it belongs to, if any (see <see cref="FamilyIndex"/>).</summary>
    public string? Family { get; init; }

    public required ValueList<Equipment> EquipmentOptional { get; init; }
    public required bool MicroEligible { get; init; }
    public required string Counteracts { get; init; }
    public required string Instructions { get; init; }

    /// <summary>
    /// Decodes one movement with the JSON keys of Swift's <c>CodingKeys</c>, in the order Swift's
    /// synthesized initializer decodes the properties.
    /// </summary>
    internal static Movement Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new Movement
        {
            Id = container.String("id"),
            Name = container.String("name"),
            Bucket = container.Enum<Bucket>("bucket"),
            BucketName = container.String("bucket_name"),
            Regions = container.Array("regions", JsonValues.Enum<Region>),
            Dose = container.String("dose"),
            PerSide = container.Bool("per_side"),
            Difficulty = container.Int("difficulty"),
            Settings = container.Array("settings", JsonValues.Enum<MovementSetting>),
            Requires = container.Array("requires", JsonValues.Enum<Requirement>),
            Family = container.StringIfPresent("family"),
            EquipmentOptional = container.Array("equipment_optional", JsonValues.Enum<Equipment>),
            MicroEligible = container.Bool("micro_eligible"),
            Counteracts = container.String("counteracts"),
            Instructions = container.String("instructions"),
        };
    }

    /// <summary>
    /// True when the movement needs the floor, which disqualifies it from micro-breaks whatever the
    /// user has to hand.
    /// </summary>
    public bool RequiresFloor => Requires.Contains(Requirement.Floor);

    /// <summary>True when the movement needs something in <paramref name="unavailable"/>.</summary>
    public bool NeedsAny(IReadOnlySet<Requirement> unavailable) => Requires.Any(unavailable.Contains);

    /// <summary>
    /// What the builders compare to keep near-duplicates apart: the family, or the movement itself
    /// when it has none.
    /// </summary>
    public string FamilyKey => Family ?? Id;

    /// <summary>True when the movement lists optional equipment and therefore needs a peer when the user has none.</summary>
    public bool NeedsEquipment => EquipmentOptional.Count > 0;

    /// <summary>The regions this movement shares with another.</summary>
    public IReadOnlySet<Region> SharedRegions(Movement other)
    {
        var shared = new HashSet<Region>(Regions);
        shared.IntersectWith(other.Regions);
        return shared;
    }
}
