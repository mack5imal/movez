using Movez.Core.App;

namespace Movez.Core.Library;

/// <summary>The four ways loading a library can fail, Swift's <c>LibraryError</c> cases.</summary>
public enum LibraryErrorKind
{
    ResourceMissing,
    Unreadable,
    Decoding,
    Validation,
}

/// <summary>
/// Everything that can go wrong between the bundled JSON and a validated <see cref="MovementLibrary"/>:
/// Swift's <c>LibraryError</c>, an enum with one string each, as a value that compares equal when
/// the case and the string match.
/// </summary>
/// <remarks>
/// Nothing here is ever swallowed: a corrupt or missing library is a loud, user-visible failure
/// rather than a silently empty app.
/// </remarks>
public sealed record LibraryError(LibraryErrorKind Kind, string Detail)
{
    public static LibraryError ResourceMissing(string name) => new(LibraryErrorKind.ResourceMissing, name);

    public static LibraryError Unreadable(string reason) => new(LibraryErrorKind.Unreadable, reason);

    public static LibraryError Decoding(string reason) => new(LibraryErrorKind.Decoding, reason);

    public static LibraryError Validation(string reason) => new(LibraryErrorKind.Validation, reason);

    public string ErrorDescription => Kind switch
    {
        LibraryErrorKind.ResourceMissing => $"The movement library {Detail} is missing from the app bundle.",
        LibraryErrorKind.Unreadable => $"The movement library could not be read: {Detail}",
        LibraryErrorKind.Decoding => $"The movement library could not be decoded: {Detail}",
        LibraryErrorKind.Validation => $"The movement library failed validation: {Detail}",
        _ => throw new InvalidOperationException($"Unknown library error {Kind}."),
    };
}

/// <summary>Thrown with a <see cref="LibraryError"/>, as Swift throws the error itself.</summary>
public sealed class LibraryException(LibraryError error) : Exception(error.ErrorDescription)
{
    public LibraryError Error { get; } = error;
}

public static class LibraryLoader
{
    public const string ResourceName = "movement-library-v4";
    public const string ResourceExtension = "json";

    /// <summary>Loads and validates the library bundled with the app.</summary>
    public static MovementLibrary LoadBundled()
    {
        var data = BundledData()
            ?? throw new LibraryException(LibraryError.ResourceMissing($"{ResourceName}.{ResourceExtension}"));
        return Load(data);
    }

    /// <summary>Loads and validates a library from an arbitrary file.</summary>
    public static MovementLibrary Load(string path) => Load(ReadFile(path));

    /// <summary>
    /// The bundled library's bytes, embedded into Movez.Core from the repo root (Swift's
    /// <c>bundledURL()</c>), or null when the build left it out.
    /// </summary>
    public static byte[]? BundledData() => ReadResource($"{ResourceName}.{ResourceExtension}");

    /// <summary>Throws a <see cref="LibraryException"/> with the validation case on the first structural problem found.</summary>
    public static void Validate(MovementLibrary library)
    {
        ValidateMovements(library);
        ValidateCollections(library);
        ValidateRoutines(library);
    }

    internal static byte[]? ReadResource(string name)
    {
        try
        {
            return MovezResources.ReadBytes(name);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Swift's <c>Data(contentsOf:)</c> step: any failure to read the file is <c>unreadable</c>.</summary>
    internal static byte[] ReadFile(string path)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException
                                          or ArgumentException or System.Security.SecurityException)
        {
            throw new LibraryException(LibraryError.Unreadable(error.Message));
        }
    }

    private static MovementLibrary Load(byte[] data)
    {
        MovementLibrary library;
        try
        {
            library = MovementLibrary.Decode(data);
        }
        catch (DecodingException error)
        {
            throw new LibraryException(LibraryError.Decoding(error.Message));
        }

        Validate(library);
        return library;
    }

    /// <summary>
    /// A validation failure. The message is formatted in the invariant culture, so the counts it
    /// names read the same whatever culture the PC runs.
    /// </summary>
    internal static LibraryException Invalid(FormattableString reason) =>
        new(LibraryError.Validation(FormattableString.Invariant(reason)));

    private static void ValidateMovements(MovementLibrary library)
    {
        var movements = library.Movements;

        var declared = library.Buckets.Sum(info => info.Count);
        if (movements.Count != declared)
        {
            throw Invalid($"the buckets declare {declared} movements, found {movements.Count}");
        }

        var ids = new HashSet<string>(movements.Select(movement => movement.Id), StringComparer.Ordinal);
        if (ids.Count != movements.Count)
        {
            var duplicates = SwiftText.Sorted(movements.GroupBy(movement => movement.Id)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key));
            throw Invalid($"duplicate movement ids: {string.Join(", ", duplicates)}");
        }

        var microCount = movements.Count(movement => movement.MicroEligible);
        if (microCount != library.MicroBreak.EligibleCount)
        {
            throw Invalid(
                $"micro_break declares {library.MicroBreak.EligibleCount} micro-eligible movements, found {microCount}");
        }

        // A micro-break is done standing or seated, whatever the user has to hand.
        var floored = movements.FirstOrDefault(movement => movement.MicroEligible && movement.RequiresFloor);
        if (floored is not null)
        {
            throw Invalid($"{floored.Id} needs the floor but is tagged Micro");
        }

        // Checked after the tags themselves, so a wrongly tagged movement is reported as that.
        var tagged = movements.Where(movement => movement.MicroEligible).Select(movement => movement.Id).ToList();
        var listed = library.MicroBreak.EligibleIds;
        if (!new HashSet<string>(listed, StringComparer.Ordinal).SetEquals(tagged) || listed.Count != tagged.Count)
        {
            var missing = SwiftText.Sorted(tagged.Except(listed, StringComparer.Ordinal));
            var extra = SwiftText.Sorted(listed.Except(tagged, StringComparer.Ordinal));
            throw Invalid(
                $"micro_break.eligible_ids disagrees with the Micro tags: missing {SwiftText.Array(missing)}, not tagged {SwiftText.Array(extra)}");
        }

        foreach (var info in library.Buckets)
        {
            var actual = library.MovementsIn(info.Id).Count;
            if (actual != info.Count)
            {
                throw Invalid($"bucket {info.Id.RawValue()} declares {info.Count} movements, found {actual}");
            }
        }

        ValidateFamilies(library);
    }

    /// <summary>
    /// A family is only worth declaring when it groups two or more movements, and a movement can
    /// only name a family that is declared: a typo would otherwise make a family of one and quietly
    /// let its near-duplicates back together.
    /// </summary>
    private static void ValidateFamilies(MovementLibrary library)
    {
        var declared = library.Families.Select(family => family.Id).ToList();
        if (new HashSet<string>(declared, StringComparer.Ordinal).Count != declared.Count)
        {
            throw Invalid($"a family is declared twice");
        }
        var stray = library.Movements.FirstOrDefault(movement => movement.Family is { } family && !declared.Contains(family));
        if (stray is not null)
        {
            throw Invalid($"{stray.Id} names the undeclared family {stray.Family ?? ""}");
        }
        var members = library.Movements
            .Where(movement => movement.Family is not null)
            .GroupBy(movement => movement.Family!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var lonely = declared.FirstOrDefault(id => members.GetValueOrDefault(id) < 2);
        if (lonely is not null)
        {
            throw Invalid($"family {lonely} has fewer than two movements");
        }
    }

    /// <summary>
    /// The worked-example routines and the presets are not counted: no builder serves the routines,
    /// and the cadences the app runs are <c>SchedulerConfig.From(preset)</c>'s (a test holds the
    /// JSON's presets to them), so editing either in the JSON must not stop the app loading.
    /// </summary>
    private static void ValidateCollections(MovementLibrary library)
    {
        if (!library.Presets.Any(preset => preset.IsDefault))
        {
            throw Invalid($"no preset is marked default");
        }
    }

    private static void ValidateRoutines(MovementLibrary library)
    {
        var ids = new HashSet<string>(library.Movements.Select(movement => movement.Id), StringComparer.Ordinal);
        foreach (var routine in library.Routines)
        {
            ValidateBlocks(routine.Blocks, routine.Id, routine.TargetSeconds, routine.SumOfBlocks, ids);
        }
        foreach (var routine in library.MicroRoutines)
        {
            ValidateBlocks(routine.Blocks, routine.Id, routine.TargetSeconds, routine.SumOfBlocks, ids);
        }
    }

    private static void ValidateBlocks(
        IReadOnlyList<TemplateBlock> blocks,
        string id,
        int target,
        int sum,
        HashSet<string> ids)
    {
        foreach (var block in blocks.Where(block => !ids.Contains(block.MovementId)))
        {
            throw Invalid($"routine {id} references unknown movement {block.MovementId}");
        }
        if (sum != target)
        {
            throw Invalid($"routine {id} sums to {sum} but targets {target}");
        }
        var actual = blocks.Sum(block => block.Seconds);
        if (actual != sum)
        {
            throw Invalid($"routine {id} blocks total {actual} but sum_of_blocks says {sum}");
        }
    }
}

/// <summary>How Swift writes the values the validation messages interpolate.</summary>
internal static class SwiftText
{
    /// <summary>
    /// Swift's <c>sorted()</c> on strings, which compares Unicode scalars: ordinal for the ASCII
    /// ids the libraries use.
    /// </summary>
    public static List<string> Sorted(IEnumerable<string> values)
    {
        var list = values.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>A <c>[String]</c> interpolated into a string: <c>["A", "B"]</c>, or <c>[]</c>.</summary>
    public static string Array(IEnumerable<string> values) =>
        "[" + string.Join(", ", values.Select(value => $"\"{value}\"")) + "]";
}
