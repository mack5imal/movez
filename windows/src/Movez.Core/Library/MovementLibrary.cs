using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>The decoded contents of <c>movement-library-v4.json</c>.</summary>
/// <remarks>
/// Platform-neutral by design, as the Swift type is Foundation-only: the routine builder, the
/// scheduler and the tests all read the library without the WPF app.
/// </remarks>
public sealed record MovementLibrary
{
    public required string Library { get; init; }
    public required string Version { get; init; }

    /// <summary>The date of the last edit. The JSON is the library itself; nothing generates it.</summary>
    public required string Updated { get; init; }

    public required LibrarySchema Schema { get; init; }
    public required DesignRules DesignRules { get; init; }
    public required ValueList<SittingEffect> SittingEffects { get; init; }
    public required ValueList<BucketInfo> Buckets { get; init; }
    public required ValueList<FamilyInfo> Families { get; init; }
    public required ValueList<Preset> Presets { get; init; }
    public required string CustomPresetRule { get; init; }
    public required MicroBreakSpec MicroBreak { get; init; }
    public required ValueList<string> ChainingRules { get; init; }
    public required ValueList<string> BalanceProgression { get; init; }

    /// <summary>Every movement, in library file order, which every builder walks.</summary>
    public required ValueList<Movement> Movements { get; init; }

    public required ValueList<RoutineTemplate> Routines { get; init; }
    public required ValueList<MicroRoutineTemplate> MicroRoutines { get; init; }
    public required ValueList<string> Notes { get; init; }

    /// <summary>
    /// Decodes the library without validating it, as Swift's <c>JSONDecoder().decode</c> does.
    /// Throws <see cref="DecodingException"/> when the JSON does not have the library's shape.
    /// </summary>
    public static MovementLibrary Decode(ReadOnlyMemory<byte> json) => JsonValues.DecodeRoot(json, Decode);

    private static MovementLibrary Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new MovementLibrary
        {
            Library = container.String("library"),
            Version = container.String("version"),
            Updated = container.String("updated"),
            Schema = container.Decode("schema", LibrarySchema.Decode),
            DesignRules = container.Decode("design_rules", global::Movez.Core.Library.DesignRules.Decode),
            SittingEffects = container.Array("sitting_effects", SittingEffect.Decode),
            Buckets = container.Array("buckets", BucketInfo.Decode),
            Families = container.Array("families", FamilyInfo.Decode),
            Presets = container.Array("presets", Preset.Decode),
            CustomPresetRule = container.String("custom_preset_rule"),
            MicroBreak = container.Decode("micro_break", MicroBreakSpec.Decode),
            ChainingRules = container.Array("chaining_rules", JsonValues.String),
            BalanceProgression = container.Array("balance_progression", JsonValues.String),
            Movements = container.Array("movements", global::Movez.Core.Library.Movement.Decode),
            Routines = container.Array("routines", RoutineTemplate.Decode),
            MicroRoutines = container.Array("micro_routines", MicroRoutineTemplate.Decode),
            Notes = container.Array("notes", JsonValues.String),
        };
    }

    // Lookups

    public Movement? Movement(string id) => Movements.FirstOrDefault(movement => movement.Id == id);

    public IReadOnlyList<Movement> MovementsIn(Bucket bucket) =>
        Movements.Where(movement => movement.Bucket == bucket).ToList();

    public IReadOnlyList<Movement> MovementsIn(Region region) =>
        Movements.Where(movement => movement.Regions.Contains(region)).ToList();

    public IReadOnlyList<Movement> MicroEligible => Movements.Where(movement => movement.MicroEligible).ToList();
}
