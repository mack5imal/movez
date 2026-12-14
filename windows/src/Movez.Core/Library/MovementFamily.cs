using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>
/// A group of near-duplicate movements, declared in the library's <c>families</c> list: done back to
/// back, its members would feel like the same exercise twice.
/// </summary>
public sealed record FamilyInfo(string Id, string Name)
{
    internal static FamilyInfo Decode(JsonElement element, string path)
    {
        var container = KeyedContainer.Of(element, path);
        var id = container.String("id");
        var name = container.String("name");
        return new FamilyInfo(id, name);
    }
}

/// <summary>
/// Which family each movement belongs to, so the routine builders can treat a family as one
/// movement: never two of it in a break or a day, and a serving of one weights down the rest.
/// </summary>
/// <remarks>
/// The builders only ever stopped the same id from repeating, so a single-leg calf raise hold and
/// a single-leg calf raise, filed under balance and strength, could run back to back in one break.
/// A movement outside any family is a family of one, keyed by its own id, which keeps the old
/// per-movement rules exactly as they were.
/// </remarks>
public sealed class FamilyIndex
{
    private readonly Dictionary<string, string> keyById;

    public FamilyIndex(MovementLibrary library)
    {
        // Swift's Dictionary(uniqueKeysWithValues:) traps on a duplicate id; the loader has already
        // refused one, so Add throwing here is the same guard.
        keyById = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var movement in library.Movements)
        {
            keyById.Add(movement.Id, movement.FamilyKey);
        }
    }

    /// <summary>
    /// The family of <paramref name="id"/>. An id this library does not know, such as one a later
    /// library revision retired but history still remembers, is a family of one.
    /// </summary>
    public string Key(string id) => keyById.TryGetValue(id, out var key) ? key : id;

    public IReadOnlySet<string> Keys(IEnumerable<string> ids) => new HashSet<string>(ids.Select(Key), StringComparer.Ordinal);

    /// <summary>Recency scores summed per family, so serving one member yesterday counts against all of them.</summary>
    public IReadOnlyDictionary<string, double> Scores(IReadOnlyDictionary<string, double> recency)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var entry in recency)
        {
            var key = Key(entry.Key);
            result[key] = result.GetValueOrDefault(key) + entry.Value;
        }
        return result;
    }
}
