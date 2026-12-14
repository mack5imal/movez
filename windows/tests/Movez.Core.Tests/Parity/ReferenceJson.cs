using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Movez.Core.Tests.Parity;

/// <summary>
/// A JSON value whose objects keep their keys in the order they were added: the port of
/// <c>ReferenceJSON</c> in <c>Tests/movezTests/ReferenceDump.swift</c>. Numbers keep their exact
/// text, so a fixture's values are compared as the Mac app wrote them rather than after a round
/// trip through a double.
/// </summary>
public sealed class ReferenceJson
{
    public enum JsonKind
    {
        Null,
        Flag,
        Number,
        Text,
        List,
        Map,
    }

    private ReferenceJson(JsonKind kind, string text = "", IReadOnlyList<ReferenceJson>? items = null,
                          IReadOnlyList<KeyValuePair<string, ReferenceJson>>? fields = null)
    {
        Kind = kind;
        Text = text;
        Items = items ?? [];
        Fields = fields ?? [];
    }

    public static ReferenceJson Null { get; } = new(JsonKind.Null);

    public JsonKind Kind { get; }

    /// <summary>The number's digits, the string's value, or "true"/"false" for a bool.</summary>
    public string Text { get; }

    public IReadOnlyList<ReferenceJson> Items { get; }

    public IReadOnlyList<KeyValuePair<string, ReferenceJson>> Fields { get; }

    public static ReferenceJson Flag(bool value) => new(JsonKind.Flag, value ? "true" : "false");

    public static ReferenceJson Number(string text) => new(JsonKind.Number, text);

    public static ReferenceJson Number(long value) => new(JsonKind.Number, value.ToString(CultureInfo.InvariantCulture));

    public static ReferenceJson Literal(string text) => new(JsonKind.Text, text);

    public static ReferenceJson List(IEnumerable<ReferenceJson> items) => new(JsonKind.List, items: items.ToList());

    public static ReferenceJson Map(IEnumerable<KeyValuePair<string, ReferenceJson>> fields) =>
        new(JsonKind.Map, fields: fields.ToList());

    public static ReferenceJson Map(params (string Key, ReferenceJson Value)[] fields) =>
        Map(fields.Select(field => KeyValuePair.Create(field.Key, field.Value)));

    /// <summary>The value under <paramref name="key"/>, or null when the object has no such key.</summary>
    public ReferenceJson? this[string key] =>
        Fields.Where(field => field.Key == key).Select(field => field.Value).FirstOrDefault();

    /// <summary>Reads a parsed fixture, keeping each number's text exactly as it is in the file.</summary>
    public static ReferenceJson From(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null => Null,
        JsonValueKind.True => Flag(true),
        JsonValueKind.False => Flag(false),
        JsonValueKind.Number => Number(element.GetRawText()),
        JsonValueKind.String => Literal(element.GetString() ?? ""),
        JsonValueKind.Array => List(element.EnumerateArray().Select(From)),
        JsonValueKind.Object => Map(element.EnumerateObject().Select(property => KeyValuePair.Create(property.Name, From(property.Value)))),
        _ => throw new InvalidOperationException($"unexpected JSON value kind {element.ValueKind}"),
    };

    /// <summary>One line, no spaces: the form sets are sorted by and mismatch messages quote.</summary>
    public string CompactText
    {
        get
        {
            var output = new StringBuilder();
            WriteCompact(output);
            return output.ToString();
        }
    }

    /// <summary>Two-space indented text with a trailing newline, the form both reference fixtures are committed in.</summary>
    public string PrettyText
    {
        get
        {
            var output = new StringBuilder();
            WritePretty(output, "");
            return output.Append('\n').ToString();
        }
    }

    private void WriteCompact(StringBuilder output)
    {
        switch (Kind)
        {
            case JsonKind.Null:
                output.Append("null");
                break;
            case JsonKind.Flag:
            case JsonKind.Number:
                output.Append(Text);
                break;
            case JsonKind.Text:
                output.Append(Quoted(Text));
                break;
            case JsonKind.List:
                output.Append('[');
                for (var index = 0; index < Items.Count; index++)
                {
                    if (index > 0)
                    {
                        output.Append(',');
                    }
                    Items[index].WriteCompact(output);
                }
                output.Append(']');
                break;
            case JsonKind.Map:
                output.Append('{');
                for (var index = 0; index < Fields.Count; index++)
                {
                    if (index > 0)
                    {
                        output.Append(',');
                    }
                    output.Append(Quoted(Fields[index].Key)).Append(':');
                    Fields[index].Value.WriteCompact(output);
                }
                output.Append('}');
                break;
            default:
                throw new InvalidOperationException($"unexpected kind {Kind}");
        }
    }

    private void WritePretty(StringBuilder output, string indent)
    {
        var inner = indent + "  ";
        if (Kind == JsonKind.List && Items.Count > 0)
        {
            output.Append("[\n");
            for (var index = 0; index < Items.Count; index++)
            {
                output.Append(inner);
                Items[index].WritePretty(output, inner);
                output.Append(index == Items.Count - 1 ? "\n" : ",\n");
            }
            output.Append(indent).Append(']');
        }
        else if (Kind == JsonKind.Map && Fields.Count > 0)
        {
            output.Append("{\n");
            for (var index = 0; index < Fields.Count; index++)
            {
                output.Append(inner).Append(Quoted(Fields[index].Key)).Append(": ");
                Fields[index].Value.WritePretty(output, inner);
                output.Append(index == Fields.Count - 1 ? "\n" : ",\n");
            }
            output.Append(indent).Append('}');
        }
        else
        {
            WriteCompact(output);
        }
    }

    /// <summary>
    /// Only the quote, the backslash and control characters are escaped, as the Swift encoder does;
    /// everything else is written as it is.
    /// </summary>
    public static string Quoted(string text)
    {
        var output = new StringBuilder("\"");
        foreach (var character in text)
        {
            switch (character)
            {
                case '"':
                    output.Append("\\\"");
                    break;
                case '\\':
                    output.Append("\\\\");
                    break;
                case '\n':
                    output.Append("\\n");
                    break;
                case '\r':
                    output.Append("\\r");
                    break;
                case '\t':
                    output.Append("\\t");
                    break;
                default:
                    if (character < 0x20)
                    {
                        output.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}");
                    }
                    else
                    {
                        output.Append(character);
                    }
                    break;
            }
        }
        return output.Append('"').ToString();
    }

    /// <summary>Byte order of the UTF-8 text, which is how the Swift encoder sorts sets and dictionary keys.</summary>
    public static int CompareUtf8(string left, string right)
    {
        var a = Encoding.UTF8.GetBytes(left);
        var b = Encoding.UTF8.GetBytes(right);
        return ((ReadOnlySpan<byte>)a).SequenceCompareTo(b);
    }

    /// <summary>
    /// The first place <paramref name="actual"/> differs from <paramref name="expected"/>, as
    /// "path: expected …, got …", or null when they are the same value. Objects are compared key by
    /// key in order, so a field written in a different order is a difference too.
    /// </summary>
    public static string? FirstDifference(ReferenceJson expected, ReferenceJson actual, string path)
    {
        if (expected.Kind != actual.Kind)
        {
            return $"{path}: expected {expected.CompactText}, got {actual.CompactText}";
        }
        switch (expected.Kind)
        {
            case JsonKind.List:
                for (var index = 0; index < Math.Min(expected.Items.Count, actual.Items.Count); index++)
                {
                    var inner = FirstDifference(expected.Items[index], actual.Items[index], $"{path}[{index}]");
                    if (inner is not null)
                    {
                        return inner;
                    }
                }
                if (expected.Items.Count != actual.Items.Count)
                {
                    var index = Math.Min(expected.Items.Count, actual.Items.Count);
                    var wanted = index < expected.Items.Count ? expected.Items[index].CompactText : "<end>";
                    var got = index < actual.Items.Count ? actual.Items[index].CompactText : "<end>";
                    return $"{path}[{index}]: expected {wanted}, got {got} " +
                           $"({expected.Items.Count} elements expected, {actual.Items.Count} produced)";
                }
                return null;
            case JsonKind.Map:
                for (var index = 0; index < Math.Max(expected.Fields.Count, actual.Fields.Count); index++)
                {
                    var wantedKey = index < expected.Fields.Count ? expected.Fields[index].Key : "<end>";
                    var gotKey = index < actual.Fields.Count ? actual.Fields[index].Key : "<end>";
                    if (wantedKey != gotKey)
                    {
                        return $"{path}: key {index} expected \"{wantedKey}\", got \"{gotKey}\"";
                    }
                    var inner = FirstDifference(expected.Fields[index].Value, actual.Fields[index].Value, $"{path}.{wantedKey}");
                    if (inner is not null)
                    {
                        return inner;
                    }
                }
                return null;
            default:
                return expected.Text == actual.Text ? null : $"{path}: expected {expected.CompactText}, got {actual.CompactText}";
        }
    }
}
