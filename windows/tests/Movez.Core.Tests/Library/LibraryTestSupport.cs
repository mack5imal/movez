using System.Text.Json.Nodes;
using Movez.Core.Library;

namespace Movez.Core.Tests.Library;

/// <summary>
/// The bundled libraries, loaded once for every test class that reads them, as the Swift tests'
/// static lets load them; a library that fails to load fails each of those tests loudly.
/// </summary>
internal static class TestLibraries
{
    private static readonly Lazy<MovementLibrary> LazyMovement = new(LibraryLoader.LoadBundled);
    private static readonly Lazy<StrengthLibrary> LazyStrength = new(() => StrengthLibraryLoader.LoadBundled(BundledMovement));

    public static MovementLibrary BundledMovement => LazyMovement.Value;

    public static StrengthLibrary BundledStrength => LazyStrength.Value;

    /// <summary>The bundled movement library JSON as a mutable tree, Swift's <c>JSONSerialization.jsonObject</c>.</summary>
    public static JsonObject MovementJson() => Parse(LibraryLoader.BundledData());

    /// <summary>The bundled strength library JSON as a mutable tree.</summary>
    public static JsonObject StrengthJson() => Parse(StrengthLibraryLoader.BundledData());

    private static JsonObject Parse(byte[]? data)
    {
        Assert.NotNull(data);
        var node = JsonNode.Parse(data);
        return Assert.IsType<JsonObject>(node);
    }

    /// <summary>The bytes of a mutated tree, Swift's <c>JSONSerialization.data(withJSONObject:)</c>.</summary>
    public static byte[] Bytes(JsonNode json) => System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());

    /// <summary>The index of the first object in <paramref name="array"/> whose string <paramref name="key"/> is <paramref name="value"/>.</summary>
    public static int IndexOf(JsonArray array, string key, string value)
    {
        for (var index = 0; index < array.Count; index++)
        {
            if (array[index]?[key]?.GetValueKind() == System.Text.Json.JsonValueKind.String
                && array[index]![key]!.GetValue<string>() == value)
            {
                return index;
            }
        }
        Assert.Fail($"no element with {key} {value}");
        return -1;
    }

    /// <summary>XCTAssertEqual on two Swift sets: the same members, in any order.</summary>
    public static void AssertSetEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string? message = null)
    {
        var left = new HashSet<T>(expected);
        var right = new HashSet<T>(actual);
        Assert.True(left.SetEquals(right),
            $"{message} expected {{{string.Join(", ", left)}}} but got {{{string.Join(", ", right)}}}");
    }

    /// <summary>
    /// XCTAssertThrowsError checked for a <see cref="LibraryError"/>: runs <paramref name="action"/>
    /// and returns the error it threw.
    /// </summary>
    public static LibraryError ThrowsLibraryError(Action action) => Assert.Throws<LibraryException>(action).Error;
}
