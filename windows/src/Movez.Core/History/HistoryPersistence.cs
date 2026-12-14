using System.Text.Json;
using System.Text.Json.Nodes;
using Movez.Core.App;
using Movez.Core.Library;

namespace Movez.Core.History;

/// <summary>Where the history lives between launches: Swift's <c>HistoryPersisting</c>.</summary>
public interface IHistoryPersisting
{
    void Save(HistoryData data);

    HistoryData? Load();

    /// <summary>
    /// Moves a history that could not be read out of the way of the next save, and says where it
    /// went. Null where there is nothing to move, as in memory.
    /// </summary>
    string? SetAsideUnreadable() => null;
}

/// <summary>
/// <c>%APPDATA%\Movez\history.json</c>, written atomically, and owner-only where the file system
/// has Unix modes, for the same reason the state file is: it is a record of when someone is at
/// their desk.
/// </summary>
public sealed class FileHistoryStore : IHistoryPersisting
{
    public FileHistoryStore(string path)
    {
        Path = path;
    }

    public string Path { get; }

    public int SaveCount { get; private set; }

    /// <summary>For tests: called after the temp file is written and before the swap.</summary>
    internal Action<string>? AfterTemporaryWritten { get; init; }

    public void Save(HistoryData data)
    {
        AtomicFile.Write(Path, HistoryJson.Encode(data).ToJsonString(), AfterTemporaryWritten);
        SaveCount += 1;
    }

    public HistoryData? Load()
    {
        if (!File.Exists(Path))
        {
            return null;
        }
        var node = JsonNode.Parse(File.ReadAllText(Path)) ?? throw new JsonException("the history file is empty");
        return HistoryJson.Decode(node.AsObject());
    }

    /// <summary>
    /// <c>history.json.unreadable-20261116T093000Z</c>, beside the file it was. The next save would
    /// otherwise replace the only copy of a record a newer build, or a second try, could read.
    /// </summary>
    public string? SetAsideUnreadable()
    {
        var aside = AtomicFile.UnreadableName(Path, DateTimeOffset.UtcNow);
        try
        {
            File.Move(Path, aside);
            return aside;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

public sealed class InMemoryHistoryStore : IHistoryPersisting
{
    public InMemoryHistoryStore(HistoryData? seed = null)
    {
        Saved = seed;
    }

    public HistoryData? Saved { get; private set; }

    public int SaveCount { get; private set; }

    public void Save(HistoryData data)
    {
        // A copy, as Swift's value type is, so a later mutation of the live store is not "saved"
        // without a save.
        Saved = data.Copy();
        SaveCount += 1;
    }

    public HistoryData? Load() => Saved?.Copy();
}

/// <summary>
/// The history as Swift's synthesised <c>Codable</c> writes it with sorted keys: every stored
/// property by name, every key required except the optional ones (a nil left out), UUIDs in upper
/// case, a set as an array, and ISO 8601 dates to the whole second.
/// </summary>
internal static class HistoryJson
{
    /// <summary>
    /// The exceptions a corrupt or unexpected file raises on the way in. A duplicate property name
    /// parses, and only throws <see cref="ArgumentException"/> when the object is first read, so it
    /// is a read failure too: the Mac starts fresh on any read error (APP-4).
    /// </summary>
    public static bool IsReadFailure(Exception error) =>
        error is JsonException or InvalidOperationException or FormatException or ArgumentException
            or IOException or UnauthorizedAccessException;

    public static JsonObject Encode(HistoryData data) => new()
    {
        ["breakRecords"] = new JsonArray([.. data.BreakRecords.Select(EncodeRecord)]),
        ["collapsedInstructions"] = new JsonArray([.. data.CollapsedInstructions.Select(id => (JsonNode?)id)]),
        ["completions"] = new JsonArray([.. data.Completions.Select(EncodeCompletion)]),
        ["days"] = EncodeDays(data.Days),
    };

    public static HistoryData Decode(JsonObject json)
    {
        var data = new HistoryData();
        foreach (var item in Required(json, "completions").AsArray())
        {
            data.Completions.Add(DecodeCompletion(Object(item)));
        }
        foreach (var item in Required(json, "breakRecords").AsArray())
        {
            data.BreakRecords.Add(DecodeRecord(Object(item)));
        }
        foreach (var item in Required(json, "collapsedInstructions").AsArray())
        {
            data.CollapsedInstructions.Add(String(item));
        }
        foreach (var (key, value) in Required(json, "days").AsObject())
        {
            var stats = Object(value);
            data.Days[key] = new DailyStats(
                Int(stats, "done"), Int(stats, "snoozed"), Int(stats, "skipped"), Int(stats, "longestBoutSeconds"));
        }
        return data;
    }

    private static JsonObject EncodeCompletion(MovementCompletion completion)
    {
        var json = new JsonObject
        {
            ["at"] = Iso8601.Format(completion.At),
            ["movementId"] = completion.MovementId,
        };
        if (completion.RoutineId is { } routineId)
        {
            json["routineId"] = routineId.ToString("D").ToUpperInvariant();
        }
        json["seconds"] = completion.Seconds;
        return json;
    }

    private static MovementCompletion DecodeCompletion(JsonObject json) => new(
        String(Required(json, "movementId")),
        Iso8601.Parse(String(Required(json, "at"))),
        Int(json, "seconds"),
        json["routineId"] is { } routineId ? Guid.Parse(String(routineId)) : null);

    private static JsonObject EncodeRecord(BreakRecord record)
    {
        var json = new JsonObject
        {
            ["at"] = Iso8601.Format(record.At),
            ["completedBlocks"] = record.CompletedBlocks,
        };
        if (record.Kind is { } kind)
        {
            json["kind"] = kind.RawValue();
        }
        json["outcome"] = record.Outcome.RawValue();
        json["routineName"] = record.RoutineName;
        json["totalBlocks"] = record.TotalBlocks;
        return json;
    }

    private static BreakRecord DecodeRecord(JsonObject json) => new(
        Iso8601.Parse(String(Required(json, "at"))),
        String(Required(json, "routineName")),
        RawValues.From<BreakResult>(String(Required(json, "outcome")))
            ?? throw new JsonException($"an unknown break result: {json["outcome"]}"),
        Int(json, "completedBlocks"),
        Int(json, "totalBlocks"),
        json["kind"] is { } kind
            ? RawValues.From<BreakKind>(String(kind)) ?? throw new JsonException($"an unknown break kind: {kind}")
            : null);

    private static JsonObject EncodeDays(Dictionary<string, DailyStats> days)
    {
        var json = new JsonObject();
        foreach (var key in days.Keys.Order(StringComparer.Ordinal))
        {
            var stats = days[key];
            json[key] = new JsonObject
            {
                ["done"] = stats.Done,
                ["longestBoutSeconds"] = stats.LongestBoutSeconds,
                ["skipped"] = stats.Skipped,
                ["snoozed"] = stats.Snoozed,
            };
        }
        return json;
    }

    private static JsonNode Required(JsonObject json, string key) =>
        json[key] ?? throw new JsonException($"the key {key} is missing");

    private static JsonObject Object(JsonNode? node) =>
        node as JsonObject ?? throw new JsonException("expected an object");

    private static string String(JsonNode? node) =>
        node?.GetValue<string>() ?? throw new JsonException("expected a string");

    private static int Int(JsonObject json, string key) => Required(json, key).GetValue<int>();
}
