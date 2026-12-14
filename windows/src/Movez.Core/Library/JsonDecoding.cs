using System.Globalization;
using System.Text.Json;

namespace Movez.Core.Library;

/// <summary>
/// What Swift's <c>JSONDecoder</c> throws as a <c>DecodingError</c>: the JSON does not have the
/// shape the type declares. The message names the case and the coding path like Swift's does, but
/// it is not byte-identical to Swift's description; only the case and the path are meaningful.
/// </summary>
public sealed class DecodingException(string message) : Exception(message);

/// <summary>
/// The rules of Swift's synthesized <c>Codable</c> decoding, applied to a parsed JSON object. The
/// ported types decode their properties in declaration order through this, so a malformed file is
/// refused for the same first problem Swift reports: a missing required key is
/// <c>keyNotFound</c>, a null one <c>valueNotFound</c>, a wrong type <c>typeMismatch</c> and an
/// unknown enum raw value <c>dataCorrupted</c>. Keys the type does not declare are ignored, as
/// Swift ignores them, and an optional property is nil when its key is missing or null.
/// </summary>
internal readonly struct KeyedContainer
{
    private readonly JsonElement element;
    private readonly string path;

    private KeyedContainer(JsonElement element, string path)
    {
        this.element = element;
        this.path = path;
    }

    /// <summary>A keyed container over <paramref name="element"/>, which must be a JSON object.</summary>
    public static KeyedContainer Of(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw JsonValues.TypeMismatch("a dictionary", element, path);
        }
        return new KeyedContainer(element, path);
    }

    public T Decode<T>(string key, Func<JsonElement, string, T> decode)
    {
        var childPath = Child(key);
        if (!element.TryGetProperty(key, out var value))
        {
            throw new DecodingException(
                $"keyNotFound: no value associated with key \"{key}\" at {Describe(path)}");
        }
        if (value.ValueKind == JsonValueKind.Null)
        {
            throw new DecodingException($"valueNotFound: expected a value but found null at {childPath}");
        }
        return decode(value, childPath);
    }

    public T? DecodeIfPresent<T>(string key, Func<JsonElement, string, T> decode) where T : class
    {
        if (!element.TryGetProperty(key, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        return decode(value, Child(key));
    }

    public T? DecodeValueIfPresent<T>(string key, Func<JsonElement, string, T> decode) where T : struct
    {
        if (!element.TryGetProperty(key, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        return decode(value, Child(key));
    }

    public string String(string key) => Decode(key, JsonValues.String);

    public string? StringIfPresent(string key) => DecodeIfPresent(key, JsonValues.String);

    public int Int(string key) => Decode(key, JsonValues.Int);

    public bool Bool(string key) => Decode(key, JsonValues.Bool);

    public bool? BoolIfPresent(string key) => DecodeValueIfPresent(key, JsonValues.Bool);

    public TEnum Enum<TEnum>(string key) where TEnum : struct, Enum => Decode(key, JsonValues.Enum<TEnum>);

    public TEnum? EnumIfPresent<TEnum>(string key) where TEnum : struct, Enum =>
        DecodeValueIfPresent(key, JsonValues.Enum<TEnum>);

    public ValueList<T> Array<T>(string key, Func<JsonElement, string, T> decodeElement) =>
        Decode(key, (value, childPath) => JsonValues.Array(value, childPath, decodeElement));

    private string Child(string key) => path.Length == 0 ? key : $"{path}.{key}";

    private static string Describe(string path) => path.Length == 0 ? "the top level" : path;
}

/// <summary>Decoders for single JSON values, with Swift's strictness about types.</summary>
internal static class JsonValues
{
    public static string String(JsonElement value, string path) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw TypeMismatch("a string", value, path);

    /// <summary>
    /// An integer. Like Swift's <c>JSONDecoder</c>, a number with a fractional part is refused, and
    /// one written with a zero fraction (<c>60.0</c>) is accepted as the integer it equals.
    /// </summary>
    public static int Int(JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.Number)
        {
            throw TypeMismatch("an integer", value, path);
        }
        if (value.TryGetInt32(out var integer))
        {
            return integer;
        }
        if (value.TryGetDouble(out var number) && number == Math.Floor(number)
            && number >= int.MinValue && number <= int.MaxValue)
        {
            return (int)number;
        }
        throw new DecodingException(
            $"dataCorrupted: parsed JSON number <{value.GetRawText()}> does not fit in Int at {path}");
    }

    public static bool Bool(JsonElement value, string path) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw TypeMismatch("a boolean", value, path),
    };

    public static TEnum Enum<TEnum>(JsonElement value, string path) where TEnum : struct, Enum
    {
        var raw = String(value, path);
        return RawValues.From<TEnum>(raw)
            ?? throw new DecodingException(
                $"dataCorrupted: cannot initialize {typeof(TEnum).Name} from invalid String value {raw} at {path}");
    }

    public static ValueList<T> Array<T>(JsonElement value, string path, Func<JsonElement, string, T> decodeElement)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw TypeMismatch("an array", value, path);
        }
        var items = new List<T>(value.GetArrayLength());
        var index = 0;
        foreach (var item in value.EnumerateArray())
        {
            var itemPath = $"{path}[{index.ToString(CultureInfo.InvariantCulture)}]";
            if (item.ValueKind == JsonValueKind.Null)
            {
                throw new DecodingException($"valueNotFound: expected a value but found null at {itemPath}");
            }
            items.Add(decodeElement(item, itemPath));
            index++;
        }
        return new ValueList<T>(items);
    }

    /// <summary>A JSON object of strings, as Swift decodes <c>[String: String]</c>.</summary>
    public static IReadOnlyDictionary<string, string> StringDictionary(JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw TypeMismatch("a dictionary", value, path);
        }
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            var childPath = path.Length == 0 ? property.Name : $"{path}.{property.Name}";
            if (property.Value.ValueKind == JsonValueKind.Null)
            {
                throw new DecodingException($"valueNotFound: expected a value but found null at {childPath}");
            }
            result[property.Name] = String(property.Value, childPath);
        }
        return result;
    }

    public static DecodingException TypeMismatch(string expected, JsonElement value, string path) =>
        new($"typeMismatch: expected {expected} but found {Describe(value.ValueKind)} at "
            + (path.Length == 0 ? "the top level" : path));

    private static string Describe(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Object => "a dictionary",
        JsonValueKind.Array => "an array",
        JsonValueKind.String => "a string",
        JsonValueKind.Number => "a number",
        JsonValueKind.True or JsonValueKind.False => "a boolean",
        JsonValueKind.Null => "null",
        _ => "nothing",
    };

    /// <summary>
    /// Parses <paramref name="json"/> and decodes its root with <paramref name="decode"/>, turning
    /// malformed JSON into the same <see cref="DecodingException"/> Swift's <c>dataCorrupted</c> is.
    /// </summary>
    public static T DecodeRoot<T>(ReadOnlyMemory<byte> json, Func<JsonElement, string, T> decode)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException error)
        {
            throw new DecodingException($"dataCorrupted: the given data was not valid JSON. {error.Message}");
        }
        using (document)
        {
            return decode(document.RootElement, "");
        }
    }
}
