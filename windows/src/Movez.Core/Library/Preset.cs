using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>The identifiers of the shipped cadence presets, plus the user-defined one.</summary>
public enum PresetId
{
    [RawValue("25/5")] TwentyFiveFive,
    [RawValue("55/5")] FiftyFiveFive,
    [RawValue("85/5")] EightyFiveFive,
    [RawValue("custom")] Custom,
}

public static class PresetIdExtensions
{
    public static IReadOnlyList<PresetId> AllCases => RawValues.AllCases<PresetId>();

    public static string RawValue(this PresetId id) => RawValues.Of(id);
}

/// <summary>A sit/break cadence from the library.</summary>
public sealed record Preset
{
    public required PresetId Id { get; init; }
    public required int SitMinutes { get; init; }
    public required int BreakMinutes { get; init; }
    public required int CycleMinutes { get; init; }
    public required ValueList<int> MicroBreaksAtMinutes { get; init; }
    public required bool MicroDefaultOn { get; init; }
    public required string Label { get; init; }

    /// <summary>Swift's <c>summary</c>, the JSON's <c>description</c>.</summary>
    public required string Summary { get; init; }

    /// <summary>The JSON's <c>default</c>; only the default preset carries it, so it is false when absent.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Swift's hand-written <c>init(from:)</c>, in its order.</summary>
    internal static Preset Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new Preset
        {
            Id = container.Enum<PresetId>("id"),
            SitMinutes = container.Int("sit_minutes"),
            BreakMinutes = container.Int("break_minutes"),
            CycleMinutes = container.Int("cycle_minutes"),
            MicroBreaksAtMinutes = container.Array("micro_breaks_at_minutes", JsonValues.Int),
            MicroDefaultOn = container.Bool("micro_default_on"),
            Label = container.String("label"),
            Summary = container.String("description"),
            IsDefault = container.BoolIfPresent("default") ?? false,
        };
    }
}
