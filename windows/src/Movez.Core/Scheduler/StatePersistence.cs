using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Movez.Core.Library;

namespace Movez.Core.Scheduler;

/// <summary>Where the scheduler snapshot lives between launches.</summary>
public interface ISnapshotStore
{
    void Save(SchedulerSnapshot snapshot);

    SchedulerSnapshot? Load();
}

/// <summary>Movez could not open its data directory.</summary>
public sealed class PersistenceException : Exception
{
    public PersistenceException()
    {
    }

    public PersistenceException(string reason)
        : base($"Movez could not open its data directory: {reason}")
    {
    }

    public PersistenceException(string reason, Exception innerException)
        : base($"Movez could not open its data directory: {reason}", innerException)
    {
    }
}

/// <summary>Atomic JSON on disk, readable by its owner only where the file system says so.</summary>
/// <remarks>
/// The snapshot is written to a sibling temp file and swapped into place with
/// <see cref="File.Replace(string, string, string?)"/>, so a crash mid-write never leaves a
/// half-written state file behind. The JSON has the shape Swift's synthesised <c>Codable</c> writes
/// (sorted keys, ISO 8601 dates to the second, enum cases keyed by name), so the two apps' files
/// read the same.
/// </remarks>
public sealed class FileSnapshotStore : ISnapshotStore
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public FileSnapshotStore(string path)
    {
        Path = path;
    }

    public string Path { get; }

    /// <summary>
    /// Movez's folder inside <paramref name="baseDirectory"/>, created if it is missing.
    /// <paramref name="baseDirectory"/> defaults to the user's roaming application data
    /// (<c>%APPDATA%</c>); tests pass a temporary folder so they never create the real one.
    /// </summary>
    public static string ApplicationSupportDirectory(string? baseDirectory = null)
    {
        var root = baseDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrEmpty(root))
        {
            throw new PersistenceException("no application data directory");
        }
        var directory = System.IO.Path.Combine(root, "Movez");
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return directory;
    }

    public void Save(SchedulerSnapshot snapshot)
    {
        var json = SnapshotJson.Encode(snapshot).ToJsonString(Indented);
        var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path)) ?? ".";
        var temporary = System.IO.Path.Combine(directory, $".{System.IO.Path.GetFileName(Path)}.{Guid.NewGuid():D}");
        try
        {
            File.WriteAllText(temporary, json);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            if (File.Exists(Path))
            {
                File.Replace(temporary, Path, destinationBackupFileName: null);
            }
            else
            {
                File.Move(temporary, Path);
            }
        }
        catch
        {
            // A failed save would otherwise leave one hidden temp file behind per attempt.
            File.Delete(temporary);
            throw;
        }
    }

    public SchedulerSnapshot? Load()
    {
        if (!File.Exists(Path))
        {
            return null;
        }
        var node = JsonNode.Parse(File.ReadAllText(Path)) ?? throw new JsonException("the state file is empty");
        return SnapshotJson.Decode(node.AsObject());
    }
}

/// <summary>The store the tests use.</summary>
public sealed class InMemorySnapshotStore : ISnapshotStore
{
    public InMemorySnapshotStore(SchedulerSnapshot? seed = null)
    {
        Saved = seed;
    }

    public SchedulerSnapshot? Saved { get; private set; }

    public int SaveCount { get; private set; }

    public void Save(SchedulerSnapshot snapshot)
    {
        Saved = snapshot;
        SaveCount += 1;
    }

    public SchedulerSnapshot? Load() => Saved;
}

/// <summary>
/// The snapshot as Swift's synthesised <c>Codable</c> spells it: every stored property by name, a
/// nil optional left out, an enum case as an object keyed by the case name holding its labelled
/// values, and dates as ISO 8601 in UTC to the whole second.
/// </summary>
internal static class SnapshotJson
{
    public static JsonObject Encode(SchedulerSnapshot snapshot)
    {
        var json = new SortedDictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["state"] = EncodeState(snapshot.State),
            ["boutStartedAt"] = Date(snapshot.BoutStartedAt),
            ["snoozesUsedThisBreak"] = snapshot.SnoozesUsedThisBreak,
            ["microSnoozeUsed"] = snapshot.MicroSnoozeUsed,
            ["skipsToday"] = snapshot.SkipsToday,
            ["doneToday"] = snapshot.DoneToday,
            ["snoozedToday"] = snapshot.SnoozedToday,
            ["longestBoutSeconds"] = snapshot.LongestBoutSeconds,
            ["dayKey"] = snapshot.DayKey,
            ["pauseIsFocusInitiated"] = snapshot.PauseIsFocusInitiated,
            ["adHocSession"] = snapshot.AdHocSession,
            ["microEmphasisIndex"] = snapshot.MicroEmphasisIndex,
            ["transitions"] = Sorted(new()
            {
                ["transitions"] = new JsonArray([.. snapshot.Transitions.Transitions.Select(EncodeTransition)]),
            }),
        };
        Optional(json, "lastCompletedBreakAt", snapshot.LastCompletedBreakAt);
        Optional(json, "nextFullDueAt", snapshot.NextFullDueAt);
        Optional(json, "nextMicroDueAt", snapshot.NextMicroDueAt);
        Optional(json, "snoozeAllowanceThisBreak", snapshot.SnoozeAllowanceThisBreak);
        Optional(json, "microAnchorAt", snapshot.MicroAnchorAt);
        Optional(json, "remainingAtAwaySeconds", snapshot.RemainingAtAwaySeconds);
        Optional(json, "dueAtAway", snapshot.DueAtAway);
        Optional(json, "remainingMicroAtAwaySeconds", snapshot.RemainingMicroAtAwaySeconds);
        Optional(json, "lastAbsenceEndedAt", snapshot.LastAbsenceEndedAt);
        Optional(json, "awayInputAge", snapshot.AwayInputAge);
        Optional(json, "lastInputAgeSeconds", snapshot.LastInputAgeSeconds);
        Optional(json, "lastInputReadAt", snapshot.LastInputReadAt);
        Optional(json, "remainingAtPauseSeconds", snapshot.RemainingAtPauseSeconds);
        Optional(json, "pauseStartedAt", snapshot.PauseStartedAt);
        Optional(json, "deferredFullDueAt", snapshot.DeferredFullDueAt);
        Optional(json, "adHocSessionStartedAt", snapshot.AdHocSessionStartedAt);
        Optional(json, "savedAt", snapshot.SavedAt);
        if (snapshot.DeferredReason is { } reason)
        {
            json["deferredReason"] = RawValues.Of(reason);
        }
        if (snapshot.InterruptedBreak is { } interrupted)
        {
            json["interruptedBreak"] = Sorted(new()
            {
                ["startedAt"] = Date(interrupted.StartedAt),
                ["plannedEnd"] = Date(interrupted.PlannedEnd),
                ["elapsedSeconds"] = interrupted.ElapsedSeconds,
                ["completedBlocks"] = interrupted.CompletedBlocks,
                ["totalBlocks"] = interrupted.TotalBlocks,
            });
        }
        if (snapshot.CreditRestore is { } restore)
        {
            var fields = new SortedDictionary<string, JsonNode?>(StringComparer.Ordinal)
            {
                ["boutStartedAt"] = Date(restore.BoutStartedAt),
                ["doneToday"] = restore.DoneToday,
                ["longestBoutSeconds"] = restore.LongestBoutSeconds,
                ["expiresAt"] = Date(restore.ExpiresAt),
            };
            Optional(fields, "nextFullDueAt", restore.NextFullDueAt);
            Optional(fields, "nextMicroDueAt", restore.NextMicroDueAt);
            Optional(fields, "microAnchorAt", restore.MicroAnchorAt);
            Optional(fields, "lastCompletedBreakAt", restore.LastCompletedBreakAt);
            json["creditRestore"] = Sorted(fields);
        }
        return Sorted(json);
    }

    public static SchedulerSnapshot Decode(JsonObject json)
    {
        var snapshot = new SchedulerSnapshot(RequiredDate(json, "boutStartedAt"), Required(json, "dayKey").GetValue<string>())
        {
            State = DecodeState(Required(json, "state").AsObject()),
            LastCompletedBreakAt = OptionalDate(json, "lastCompletedBreakAt"),
            NextFullDueAt = OptionalDate(json, "nextFullDueAt"),
            NextMicroDueAt = OptionalDate(json, "nextMicroDueAt"),
            SnoozesUsedThisBreak = Required(json, "snoozesUsedThisBreak").GetValue<int>(),
            SnoozeAllowanceThisBreak = OptionalInt(json, "snoozeAllowanceThisBreak"),
            MicroSnoozeUsed = Required(json, "microSnoozeUsed").GetValue<bool>(),
            MicroAnchorAt = OptionalDate(json, "microAnchorAt"),
            SkipsToday = Required(json, "skipsToday").GetValue<int>(),
            DoneToday = Required(json, "doneToday").GetValue<int>(),
            SnoozedToday = Required(json, "snoozedToday").GetValue<int>(),
            LongestBoutSeconds = Required(json, "longestBoutSeconds").GetValue<int>(),
            RemainingAtAwaySeconds = OptionalInt(json, "remainingAtAwaySeconds"),
            DueAtAway = OptionalDate(json, "dueAtAway"),
            RemainingMicroAtAwaySeconds = OptionalInt(json, "remainingMicroAtAwaySeconds"),
            LastAbsenceEndedAt = OptionalDate(json, "lastAbsenceEndedAt"),
            AwayInputAge = OptionalInt(json, "awayInputAge"),
            LastInputAgeSeconds = OptionalInt(json, "lastInputAgeSeconds"),
            LastInputReadAt = OptionalDate(json, "lastInputReadAt"),
            RemainingAtPauseSeconds = OptionalInt(json, "remainingAtPauseSeconds"),
            PauseStartedAt = OptionalDate(json, "pauseStartedAt"),
            PauseIsFocusInitiated = Required(json, "pauseIsFocusInitiated").GetValue<bool>(),
            DeferredFullDueAt = OptionalDate(json, "deferredFullDueAt"),
            AdHocSession = Required(json, "adHocSession").GetValue<bool>(),
            AdHocSessionStartedAt = OptionalDate(json, "adHocSessionStartedAt"),
            SavedAt = OptionalDate(json, "savedAt"),
            MicroEmphasisIndex = Required(json, "microEmphasisIndex").GetValue<int>(),
        };
        if (json["deferredReason"] is { } reason)
        {
            snapshot.DeferredReason = RawValues.From<SuppressionReason>(reason.GetValue<string>())
                ?? throw new JsonException($"an unknown suppression reason: {reason}");
        }
        if (json["interruptedBreak"] is JsonObject interrupted)
        {
            snapshot.InterruptedBreak = new InterruptedBreak(
                RequiredDate(interrupted, "startedAt"),
                RequiredDate(interrupted, "plannedEnd"),
                Required(interrupted, "elapsedSeconds").GetValue<int>(),
                Required(interrupted, "completedBlocks").GetValue<int>(),
                Required(interrupted, "totalBlocks").GetValue<int>());
        }
        if (json["creditRestore"] is JsonObject restore)
        {
            snapshot.CreditRestore = new CreditRestore(
                RequiredDate(restore, "boutStartedAt"),
                OptionalDate(restore, "nextFullDueAt"),
                OptionalDate(restore, "nextMicroDueAt"),
                OptionalDate(restore, "microAnchorAt"),
                OptionalDate(restore, "lastCompletedBreakAt"),
                Required(restore, "doneToday").GetValue<int>(),
                Required(restore, "longestBoutSeconds").GetValue<int>(),
                RequiredDate(restore, "expiresAt"));
        }
        var transitions = Required(Required(json, "transitions").AsObject(), "transitions").AsArray();
        snapshot.Transitions = new TransitionLog(transitions.Select(item => DecodeTransition(item!.AsObject())));
        return snapshot;
    }

    private static JsonObject EncodeTransition(Transition transition) => Sorted(new()
    {
        ["at"] = Date(transition.At),
        ["from"] = EncodeState(transition.From),
        ["to"] = EncodeState(transition.To),
        ["reason"] = transition.Reason,
    });

    private static Transition DecodeTransition(JsonObject json) => new(
        RequiredDate(json, "at"),
        DecodeState(Required(json, "from").AsObject()),
        DecodeState(Required(json, "to").AsObject()),
        Required(json, "reason").GetValue<string>());

    private static JsonObject EncodeState(SchedulerState state)
    {
        var fields = new SortedDictionary<string, JsonNode?>(StringComparer.Ordinal);
        string name;
        switch (state)
        {
            case SchedulerState.OffHours:
                name = "offHours";
                break;
            case SchedulerState.Paused paused:
                name = "paused";
                Optional(fields, "until", paused.Until);
                break;
            case SchedulerState.Sitting:
                name = "sitting";
                break;
            case SchedulerState.Away away:
                name = "away";
                fields["since"] = Date(away.Since);
                break;
            case SchedulerState.Suppressed suppressed:
                name = "suppressed";
                fields["since"] = Date(suppressed.Since);
                Optional(fields, "deferredFullDue", suppressed.DeferredFullDue);
                break;
            case SchedulerState.PendingFull pending:
                name = "pendingFull";
                fields["since"] = Date(pending.Since);
                break;
            case SchedulerState.HeadsUp headsUp:
                name = "headsUp";
                fields["startedAt"] = Date(headsUp.StartedAt);
                Optional(fields, "deferredSince", headsUp.DeferredSince);
                break;
            case SchedulerState.Snoozed snoozed:
                name = "snoozed";
                fields["until"] = Date(snoozed.Until);
                break;
            case SchedulerState.MicroCountIn countIn:
                name = "microCountIn";
                fields["startedAt"] = Date(countIn.StartedAt);
                break;
            case SchedulerState.MicroRunning running:
                name = "microRunning";
                fields["startedAt"] = Date(running.StartedAt);
                break;
            case SchedulerState.FullBreak fullBreak:
                name = "fullBreak";
                fields["startedAt"] = Date(fullBreak.StartedAt);
                break;
            case SchedulerState.PostBreakGrace grace:
                name = "postBreakGrace";
                fields["until"] = Date(grace.Until);
                fields["resumeTo"] = EncodeGrace(grace.ResumeTo);
                break;
            default:
                throw new InvalidOperationException("an unknown scheduler state");
        }
        return new JsonObject { [name] = Sorted(fields) };
    }

    private static SchedulerState DecodeState(JsonObject json)
    {
        var (name, fields) = OnlyCase(json);
        return name switch
        {
            "offHours" => new SchedulerState.OffHours(),
            "paused" => new SchedulerState.Paused(OptionalDate(fields, "until")),
            "sitting" => new SchedulerState.Sitting(),
            "away" => new SchedulerState.Away(RequiredDate(fields, "since")),
            "suppressed" => new SchedulerState.Suppressed(RequiredDate(fields, "since"), OptionalDate(fields, "deferredFullDue")),
            "pendingFull" => new SchedulerState.PendingFull(RequiredDate(fields, "since")),
            "headsUp" => new SchedulerState.HeadsUp(RequiredDate(fields, "startedAt"), OptionalDate(fields, "deferredSince")),
            "snoozed" => new SchedulerState.Snoozed(RequiredDate(fields, "until")),
            "microCountIn" => new SchedulerState.MicroCountIn(RequiredDate(fields, "startedAt")),
            "microRunning" => new SchedulerState.MicroRunning(RequiredDate(fields, "startedAt")),
            "fullBreak" => new SchedulerState.FullBreak(RequiredDate(fields, "startedAt")),
            "postBreakGrace" => new SchedulerState.PostBreakGrace(
                RequiredDate(fields, "until"), DecodeGrace(Required(fields, "resumeTo").AsObject())),
            _ => throw new JsonException($"an unknown scheduler state: {name}"),
        };
    }

    private static JsonObject EncodeGrace(GraceResume resume) => resume switch
    {
        GraceResume.ReturnFromAbsence absence => new JsonObject
        {
            ["returnFromAbsence"] = Sorted(new()
            {
                ["since"] = Date(absence.Since),
                ["returnedAt"] = Date(absence.ReturnedAt),
            }),
        },
        GraceResume.ApplyGap gap => new JsonObject { ["applyGap"] = new JsonObject { ["seconds"] = gap.Seconds } },
        GraceResume.AfterSuppression => new JsonObject { ["afterSuppression"] = new JsonObject() },
        _ => throw new InvalidOperationException("an unknown grace resume"),
    };

    private static GraceResume DecodeGrace(JsonObject json)
    {
        var (name, fields) = OnlyCase(json);
        return name switch
        {
            "returnFromAbsence" => new GraceResume.ReturnFromAbsence(RequiredDate(fields, "since"), RequiredDate(fields, "returnedAt")),
            "applyGap" => new GraceResume.ApplyGap(Required(fields, "seconds").GetValue<int>()),
            "afterSuppression" => new GraceResume.AfterSuppression(),
            _ => throw new JsonException($"an unknown grace resume: {name}"),
        };
    }

    /// <summary>An enum case's one key and the labelled values under it.</summary>
    private static (string Name, JsonObject Fields) OnlyCase(JsonObject json)
    {
        if (json.Count != 1)
        {
            throw new JsonException("an enum case must have exactly one key");
        }
        var (name, value) = json.First();
        return (name, value as JsonObject ?? throw new JsonException($"the case {name} holds no object"));
    }

    private static JsonObject Sorted(SortedDictionary<string, JsonNode?> fields)
    {
        var json = new JsonObject();
        foreach (var (key, value) in fields)
        {
            json[key] = value;
        }
        return json;
    }

    private static void Optional(SortedDictionary<string, JsonNode?> json, string key, DateTimeOffset? value)
    {
        if (value is { } date)
        {
            json[key] = Date(date);
        }
    }

    private static void Optional(SortedDictionary<string, JsonNode?> json, string key, int? value)
    {
        if (value is { } number)
        {
            json[key] = number;
        }
    }

    /// <summary>Foundation's <c>.iso8601</c> strategy: UTC, whole seconds, a trailing Z.</summary>
    private static JsonNode Date(DateTimeOffset date) =>
        date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static JsonNode Required(JsonObject json, string key) =>
        json[key] ?? throw new JsonException($"the key {key} is missing");

    private static DateTimeOffset RequiredDate(JsonObject json, string key) => ParseDate(Required(json, key));

    private static DateTimeOffset? OptionalDate(JsonObject json, string key) =>
        json[key] is { } value ? ParseDate(value) : null;

    private static int? OptionalInt(JsonObject json, string key) =>
        json[key] is { } value ? value.GetValue<int>() : null;

    private static DateTimeOffset ParseDate(JsonNode node) =>
        DateTimeOffset.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
