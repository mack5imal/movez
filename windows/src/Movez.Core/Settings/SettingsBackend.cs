using System.Text.Json;
using System.Text.Json.Nodes;
using Movez.Core.App;

namespace Movez.Core.Settings;

/// <summary>
/// Where settings are kept: the part of <c>UserDefaults</c> the Mac's <c>SettingsStore</c> uses.
/// A key holds a JSON value, or nothing until the user changes it, so every default stays the
/// store's to decide, as it is on the Mac.
/// </summary>
public interface ISettingsBackend
{
    /// <summary>The value under <paramref name="key"/>, or null when nothing is stored.</summary>
    JsonNode? Read(string key);

    /// <summary>Stores <paramref name="value"/>, or removes the key when it is null.</summary>
    void Write(string key, JsonNode? value);
}

/// <summary>
/// Settings held in memory: what a test passes, as the Mac tests pass <c>ScratchDefaults</c>, and
/// what the app falls back to when its data folder cannot be opened.
/// </summary>
public sealed class InMemorySettingsBackend : ISettingsBackend
{
    private readonly Dictionary<string, JsonNode?> values = new(StringComparer.Ordinal);

    public JsonNode? Read(string key) => values.TryGetValue(key, out var value) ? value?.DeepClone() : null;

    /// <summary>
    /// Every stored key and its value as JSON text: the port of <c>dictionaryRepresentation()</c>,
    /// so a test can see every key a change wrote, not only the ones it expected.
    /// </summary>
    public IReadOnlyDictionary<string, string> DictionaryRepresentation() =>
        values.Where(pair => pair.Value is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Value!.ToJsonString(), StringComparer.Ordinal);

    public void Write(string key, JsonNode? value)
    {
        if (value is null)
        {
            values.Remove(key);
        }
        else
        {
            values[key] = value.DeepClone();
        }
    }
}

/// <summary>
/// <c>%APPDATA%\Movez\settings.json</c>: one JSON object, keyed as the Mac's defaults are, read
/// once at launch and written whole and atomically on every change. A file that will not parse is
/// moved aside and the defaults stand, as an unreadable history is: settings are not worth
/// refusing to start over.
/// </summary>
public sealed class JsonFileSettingsBackend : ISettingsBackend
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly JsonObject values;

    public JsonFileSettingsBackend(string path)
    {
        Path = path;
        values = Load(path);
    }

    public string Path { get; }

    public JsonNode? Read(string key) => values[key]?.DeepClone();

    public void Write(string key, JsonNode? value)
    {
        if (value is null)
        {
            values.Remove(key);
        }
        else
        {
            values[key] = value.DeepClone();
        }
        try
        {
            AtomicFile.Write(Path, Sorted().ToJsonString(Indented));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MovezLog.StoreError($"settings could not be saved: {error.Message}");
        }
    }

    private static JsonObject Load(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }
        try
        {
            var json = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new JsonException("the settings file is not an object");
            // A JsonObject builds its dictionary on first use, and only then throws on a duplicate
            // key. Reading the count here makes that happen inside this catch, not later in a read.
            _ = json.Count;
            return json;
        }
        catch (Exception error) when (error is JsonException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            MovezLog.StoreError($"settings could not be read, using the defaults: {error.Message}");
            try
            {
                File.Move(path, AtomicFile.UnreadableName(path, DateTimeOffset.UtcNow));
            }
            catch (Exception moveError) when (moveError is IOException or UnauthorizedAccessException)
            {
                MovezLog.StoreError($"the unreadable settings could not be moved aside: {moveError.Message}");
            }
            return [];
        }
    }

    /// <summary>The keys in order, so the file diffs cleanly from one save to the next.</summary>
    private JsonObject Sorted()
    {
        var sorted = new JsonObject();
        foreach (var key in values.Select(pair => pair.Key).Order(StringComparer.Ordinal))
        {
            sorted[key] = values[key]?.DeepClone();
        }
        return sorted;
    }
}
