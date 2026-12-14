using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>The decoded contents of <c>strength-library-v1.json</c>.</summary>
/// <remarks>
/// Only what the builders read is decoded. The file also carries prose and derived figures
/// (<c>design_notes</c>, <c>coverage</c>, <c>overlap_with_movement_library</c> and so on) for the
/// people editing it; those keys are ignored rather than modelled, so revising them never breaks loading.
/// </remarks>
public sealed record StrengthLibrary
{
    public required string Library { get; init; }
    public required string Mode { get; init; }
    public required string Version { get; init; }
    public required ValueList<StrengthBucketInfo> Buckets { get; init; }

    /// <summary>Every movement, in library file order, which every builder walks.</summary>
    public required ValueList<StrengthMovement> Movements { get; init; }

    /// <summary>Decodes the library without validating it, as Swift's <c>JSONDecoder().decode</c> does.</summary>
    public static StrengthLibrary Decode(ReadOnlyMemory<byte> json) => JsonValues.DecodeRoot(json, Decode);

    private static StrengthLibrary Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        return new StrengthLibrary
        {
            Library = container.String("library"),
            Mode = container.String("mode"),
            Version = container.String("version"),
            Buckets = container.Array("buckets", StrengthBucketInfo.Decode),
            Movements = container.Array("movements", StrengthMovement.Decode),
        };
    }

    // Lookups

    public StrengthMovement? Movement(string id) => Movements.FirstOrDefault(movement => movement.Id == id);

    public IReadOnlyList<StrengthMovement> MovementsIn(StrengthBucket bucket) =>
        Movements.Where(movement => movement.Bucket == bucket).ToList();

    /// <summary>The micro-break pool.</summary>
    public IReadOnlyList<StrengthMovement> MicroEligible => Movements.Where(movement => movement.MicroEligible).ToList();
}

/// <summary>
/// Loads and validates the bundled strength library, failing with the same loud
/// <see cref="LibraryError"/> the movement library uses.
/// </summary>
public static class StrengthLibraryLoader
{
    public const string ResourceName = "strength-library-v1";
    public const string ResourceExtension = "json";

    /// <summary>
    /// The totals the strength builders are written against. Per-bucket counts the JSON declares
    /// for itself, but the total and the micro pool are fixed here so that a file which silently
    /// lost movements, while keeping its own declarations consistent, still fails to load.
    /// </summary>
    public static class Expected
    {
        public const int Movements = 151;
        public const int MicroEligible = 41;
        public const string Mode = "strength";
    }

    /// <summary>
    /// Loads and validates the library bundled with the app, checking its overlaps against the
    /// movement library already loaded.
    /// </summary>
    public static StrengthLibrary LoadBundled(MovementLibrary movementLibrary)
    {
        var data = BundledData()
            ?? throw new LibraryException(LibraryError.ResourceMissing($"{ResourceName}.{ResourceExtension}"));
        return Load(data, movementLibrary);
    }

    /// <summary>Loads and validates a strength library from an arbitrary file.</summary>
    public static StrengthLibrary Load(string path, MovementLibrary movementLibrary) =>
        Load(LibraryLoader.ReadFile(path), movementLibrary);

    /// <summary>The bundled strength library's bytes, found the same way as the movement library's.</summary>
    public static byte[]? BundledData() => LibraryLoader.ReadResource($"{ResourceName}.{ResourceExtension}");

    /// <summary>Throws a <see cref="LibraryException"/> with the validation case on the first structural problem found.</summary>
    public static void Validate(StrengthLibrary library, MovementLibrary movementLibrary)
    {
        if (library.Mode != Expected.Mode)
        {
            throw LibraryLoader.Invalid($"the strength library declares mode {library.Mode}");
        }
        ValidateMovements(library);
        ValidateMicroPool(library);
        ValidateOverlaps(library, movementLibrary);
    }

    private static StrengthLibrary Load(byte[] data, MovementLibrary movementLibrary)
    {
        StrengthLibrary library;
        try
        {
            library = StrengthLibrary.Decode(data);
        }
        catch (DecodingException error)
        {
            throw new LibraryException(LibraryError.Decoding(error.Message));
        }

        Validate(library, movementLibrary);
        return library;
    }

    private static void ValidateMovements(StrengthLibrary library)
    {
        var movements = library.Movements;
        if (movements.Count != Expected.Movements)
        {
            throw LibraryLoader.Invalid($"expected {Expected.Movements} strength movements, found {movements.Count}");
        }

        var ids = new HashSet<string>(movements.Select(movement => movement.Id), StringComparer.Ordinal);
        if (ids.Count != movements.Count)
        {
            var duplicates = SwiftText.Sorted(movements.GroupBy(movement => movement.Id)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key));
            throw LibraryLoader.Invalid($"duplicate strength movement ids: {string.Join(", ", duplicates)}");
        }

        var declaredBuckets = library.Buckets.Select(info => info.Id).ToList();
        var allBuckets = StrengthBucketExtensions.AllCases;
        if (!new HashSet<StrengthBucket>(declaredBuckets).SetEquals(allBuckets) || declaredBuckets.Count != allBuckets.Count)
        {
            throw LibraryLoader.Invalid($"the strength library must declare each of its {allBuckets.Count} buckets once");
        }
        foreach (var info in library.Buckets)
        {
            var actual = library.MovementsIn(info.Id).Count;
            if (actual != info.Count)
            {
                throw LibraryLoader.Invalid(
                    $"strength bucket {info.Id.RawValue()} declares {info.Count} movements, found {actual}");
            }
        }

        // A loaded movement is always a working set once the user owns its equipment, so a file that
        // marks one as warm-up only disagrees with the vigorous rule the builders apply.
        var light = movements.FirstOrDefault(movement => !movement.IsBodyweight && !movement.Vigorous);
        if (light is not null)
        {
            throw LibraryLoader.Invalid($"{light.Id} lists equipment but is not vigorous");
        }

        // The id prefix is what keeps the two libraries apart when both are loaded, so a movement
        // filed under the wrong bucket would collide with the wrong pattern's no-repeat rules.
        var misfiled = movements.FirstOrDefault(
            movement => !movement.Id.StartsWith(movement.Bucket.RawValue() + "-", StringComparison.Ordinal));
        if (misfiled is not null)
        {
            throw LibraryLoader.Invalid($"{misfiled.Id} is filed under {misfiled.Bucket.RawValue()}");
        }
    }

    /// <summary>
    /// Strength micro-breaks draw from END alone, so a micro-eligible movement anywhere else, or a
    /// pool of the wrong size, means the file and the builders disagree.
    /// </summary>
    private static void ValidateMicroPool(StrengthLibrary library)
    {
        var stray = library.MicroEligible.FirstOrDefault(movement => movement.Bucket != StrengthBucket.End);
        if (stray is not null)
        {
            throw LibraryLoader.Invalid($"{stray.Id} is micro-eligible outside END");
        }
        var count = library.MicroEligible.Count;
        if (count != Expected.MicroEligible)
        {
            throw LibraryLoader.Invalid($"expected {Expected.MicroEligible} micro-eligible END movements, found {count}");
        }
    }

    /// <summary>An overlap names the movement-library twin the no-repeat rules merge with, so it must exist.</summary>
    private static void ValidateOverlaps(StrengthLibrary library, MovementLibrary movementLibrary)
    {
        var known = new HashSet<string>(movementLibrary.Movements.Select(movement => movement.Id), StringComparer.Ordinal);
        foreach (var movement in library.Movements)
        {
            if (movement.V4Overlap is not { } overlap || known.Contains(overlap.Id))
            {
                continue;
            }
            throw LibraryLoader.Invalid($"{movement.Id} overlaps the unknown movement {overlap.Id}");
        }
    }
}
