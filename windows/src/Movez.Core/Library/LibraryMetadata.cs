using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>
/// The self-describing header of the library JSON: the field glossary and the vocabularies the
/// enums mirror. Kept decoded so the debug inspector can show what the shipped file claims.
/// </summary>
public sealed record LibrarySchema
{
    public required IReadOnlyDictionary<string, string> Movement { get; init; }
    public required ValueList<string> Regions { get; init; }
    public required ValueList<string> Settings { get; init; }
    public required ValueList<string> Equipment { get; init; }

    internal static LibrarySchema Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new LibrarySchema
        {
            Movement = container.Decode("movement", JsonValues.StringDictionary),
            Regions = container.Array("regions", JsonValues.String),
            Settings = container.Array("settings", JsonValues.String),
            Equipment = container.Array("equipment", JsonValues.String),
        };
    }

    // A Swift dictionary is a value, so the glossary compares by its entries, not by reference.
    public bool Equals(LibrarySchema? other) =>
        other is not null
        && Movement.Count == other.Movement.Count
        && Movement.All(entry => other.Movement.TryGetValue(entry.Key, out var value) && value == entry.Value)
        && Regions.Equals(other.Regions)
        && Settings.Equals(other.Settings)
        && Equipment.Equals(other.Equipment);

    public override int GetHashCode() => HashCode.Combine(Movement.Count, Regions, Settings, Equipment);
}

/// <summary>The shape a full break is built to.</summary>
public sealed record DesignRules
{
    public required int FullBreakSeconds { get; init; }
    public required BlocksPerBreak BlocksPerBreak { get; init; }
    public required int MicroBreakSeconds { get; init; }
    public required string Intensity { get; init; }
    public required string Goal { get; init; }

    internal static DesignRules Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new DesignRules
        {
            FullBreakSeconds = container.Int("full_break_seconds"),
            BlocksPerBreak = container.Decode("blocks_per_break", BlocksPerBreak.Decode),
            MicroBreakSeconds = container.Int("micro_break_seconds"),
            Intensity = container.String("intensity"),
            Goal = container.String("goal"),
        };
    }
}

public sealed record BlocksPerBreak
{
    /// <summary>Swift's <c>standard</c>, the JSON's <c>default</c>.</summary>
    public required int Standard { get; init; }
    public required int Min { get; init; }
    public required int Max { get; init; }

    internal static BlocksPerBreak Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new BlocksPerBreak
        {
            Standard = container.Int("default"),
            Min = container.Int("min"),
            Max = container.Int("max"),
        };
    }
}

/// <summary>One documented consequence of prolonged sitting and the buckets that answer it.</summary>
public sealed record SittingEffect(string Effect, string Primary, string Secondary)
{
    internal static SittingEffect Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        var effect = container.String("effect");
        var primary = container.String("primary");
        var secondary = container.String("secondary");
        return new SittingEffect(effect, primary, secondary);
    }
}

/// <summary>A bucket's declared name and movement count, used to cross-check the decoded movements.</summary>
public sealed record BucketInfo(Bucket Id, string Name, int Count)
{
    internal static BucketInfo Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        var id = container.Enum<Bucket>("id");
        var name = container.String("name");
        var count = container.Int("count");
        return new BucketInfo(id, name, count);
    }
}

/// <summary>The micro-break contract from the library document.</summary>
public sealed record MicroBreakSpec
{
    public required int Seconds { get; init; }
    public required string Structure { get; init; }

    /// <summary>How many movements the library tags Micro, so the loader can check the tags against it.</summary>
    public required int EligibleCount { get; init; }

    public required MicroEligibility Eligibility { get; init; }
    public required ValueList<string> Rules { get; init; }

    /// <summary>
    /// The movements tagged Micro, listed for a reader of the JSON. The builders read the tags;
    /// the loader holds this list to them, so the file cannot say two different things.
    /// </summary>
    public required ValueList<string> EligibleIds { get; init; }

    internal static MicroBreakSpec Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new MicroBreakSpec
        {
            Seconds = container.Int("seconds"),
            Structure = container.String("structure"),
            EligibleCount = container.Int("eligible_count"),
            Eligibility = container.Decode("eligibility", MicroEligibility.Decode),
            Rules = container.Array("rules", JsonValues.String),
            EligibleIds = container.Array("eligible_ids", JsonValues.String),
        };
    }
}

public sealed record MicroEligibility(bool NoFloor, bool NoEquipment, bool NoWarmup, bool NoSweat)
{
    internal static MicroEligibility Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        var noFloor = container.Bool("no_floor");
        var noEquipment = container.Bool("no_equipment");
        var noWarmup = container.Bool("no_warmup");
        var noSweat = container.Bool("no_sweat");
        return new MicroEligibility(noFloor, noEquipment, noWarmup, noSweat);
    }
}
