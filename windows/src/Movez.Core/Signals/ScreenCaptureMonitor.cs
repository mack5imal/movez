using System.Diagnostics;
using System.Text.Json;
using Movez.Core.App;

namespace Movez.Core.Signals;

/// <summary>
/// One tool that, when running in the right shape, means the screen is being shared or recorded.
/// The port of <c>CaptureSignature</c> in <c>Sources/movez/Signals/ScreenCaptureMonitor.swift</c>.
/// </summary>
/// <remarks>
/// On Windows there are no bundle ids: <see cref="BundleIds"/> keeps the Mac's name and holds the
/// app's own process image name (<c>Zoom.exe</c>), matched against the same running list as
/// <see cref="ProcessNames"/>, so a share helper is only looked for while its app runs.
/// </remarks>
public sealed record CaptureSignature
{
    /// <summary>
    /// <c>proc_name</c> on the Mac fills a fixed buffer, so a long name arrives clipped at 31
    /// characters. Windows never clips a process name, but the rule is kept so the two matchers agree.
    /// </summary>
    public const int NameLimit = 31;

    public CaptureSignature(
        string name,
        IReadOnlyList<string> bundleIds,
        IReadOnlyList<string> processNames,
        bool requireProcessName,
        bool enabled = true,
        string? disabledReason = null)
    {
        Name = name;
        BundleIds = bundleIds;
        ProcessNames = processNames;
        RequireProcessName = requireProcessName;
        Enabled = enabled;
        DisabledReason = disabledReason;
    }

    public string Name { get; init; }

    public IReadOnlyList<string> BundleIds { get; init; }

    public IReadOnlyList<string> ProcessNames { get; init; }

    /// <summary>Zoom and Teams are running all day; only their share helper means a share is live.</summary>
    public bool RequireProcessName { get; init; }

    /// <summary>
    /// Some listed tools run all day. They stay in the file, documented, but do not suppress
    /// anything — see <see cref="DisabledReason"/>.
    /// </summary>
    public bool Enabled { get; init; }

    public string? DisabledReason { get; init; }

    /// <summary>
    /// <paramref name="running"/> and <paramref name="processes"/> arrive already lowercased; this
    /// is on the two-second poll path. The bundle check comes first because it is a hash lookup and
    /// the process check is a scan.
    /// </summary>
    public bool Matches(IReadOnlySet<string> running, IReadOnlySet<string> processes)
    {
        ArgumentNullException.ThrowIfNull(running);
        ArgumentNullException.ThrowIfNull(processes);
        if (!Enabled)
        {
            return false;
        }
        if (BundleIds.Count > 0)
        {
            if (!BundleIds.Any(running.Contains))
            {
                return false;
            }
            if (!RequireProcessName)
            {
                return true;
            }
        }
        return ProcessNames.Any(candidate => processes.Contains(candidate) || MatchesTruncated(candidate, processes));
    }

    /// <summary>The slow half, reached only for a candidate that no running name matches outright.</summary>
    private static bool MatchesTruncated(string candidate, IReadOnlySet<string> processes) =>
        candidate.Length > NameLimit && processes.Any(running => NamesMatch(running, candidate));

    /// <summary>
    /// A clipped name is one that filled the buffer, and it matches a candidate it is a prefix of.
    /// Anything shorter has to match exactly. Matching a longer running name against a shorter
    /// candidate is what this deliberately does not do: <c>screencaptureui</c> would otherwise
    /// satisfy the <c>screencapture</c> signature.
    /// </summary>
    public static bool NamesMatch(string running, string candidate)
    {
        ArgumentNullException.ThrowIfNull(running);
        ArgumentNullException.ThrowIfNull(candidate);
        var loweredRunning = running.ToLowerInvariant();
        var loweredCandidate = candidate.ToLowerInvariant();
        if (loweredRunning == loweredCandidate)
        {
            return true;
        }
        if (loweredRunning.Length < NameLimit)
        {
            return false;
        }
        return loweredCandidate.StartsWith(loweredRunning, StringComparison.Ordinal);
    }

    internal CaptureSignature Lowercased() => this with
    {
        BundleIds = BundleIds.Select(id => id.ToLowerInvariant()).ToList(),
        ProcessNames = ProcessNames.Select(name => name.ToLowerInvariant()).ToList(),
    };
}

/// <summary>The signatures file: a note on the heuristic's limits, and the signatures in order.</summary>
public sealed class CaptureSignatures
{
    // The signatures with every id and name already lowercased, computed once when the file is read
    // rather than on every poll.
    private readonly List<CaptureSignature> lowercased;

    public CaptureSignatures(string note, IReadOnlyList<CaptureSignature> signatures)
    {
        ArgumentNullException.ThrowIfNull(signatures);
        Note = note;
        Signatures = signatures;
        lowercased = signatures.Select(signature => signature.Lowercased()).ToList();
    }

    public string Note { get; }

    public IReadOnlyList<CaptureSignature> Signatures { get; }

    /// <summary>The shipped Windows file, or the exception that says why it would not load.</summary>
    public static CaptureSignatures LoadBundled() => Decode(MovezResources.ReadBytes(MovezResources.CaptureSignatures));

    /// <summary>
    /// Decodes the Mac's schema. <c>name</c>, <c>bundleIds</c> and <c>processNames</c> are required;
    /// <c>requireProcessName</c> defaults to false and <c>enabled</c> to true, so an entry that
    /// leaves them out is an enabled signature that matches on its bundle alone rather than an error
    /// that turns detection off for the whole file.
    /// </summary>
    public static CaptureSignatures Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        var note = Required(root, "note").GetString() ?? throw Malformed("note");
        var signatures = new List<CaptureSignature>();
        foreach (var entry in Required(root, "signatures").EnumerateArray())
        {
            signatures.Add(new CaptureSignature(
                Required(entry, "name").GetString() ?? throw Malformed("name"),
                Strings(Required(entry, "bundleIds")),
                Strings(Required(entry, "processNames")),
                Optional(entry, "requireProcessName")?.GetBoolean() ?? false,
                Optional(entry, "enabled")?.GetBoolean() ?? true,
                Optional(entry, "disabledReason")?.GetString()));
        }
        return new CaptureSignatures(note, signatures);
    }

    /// <summary>
    /// The shipped file, or null with the reason logged. A file that will not load leaves
    /// screen-share detection off while everything else keeps working; it is not worth refusing to
    /// launch over, so it is logged here and <c>CaptureSignaturesTests</c> fails on it.
    /// </summary>
    public static CaptureSignatures? Bundled()
    {
        try
        {
            return LoadBundled();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FileNotFoundException)
        {
            MovezLog.SignalsError($"{MovezResources.CaptureSignatures} did not load, screen-share detection is off: {exception.Message}");
            return null;
        }
    }

    /// <summary>Which signature, if any, is currently satisfied.</summary>
    public CaptureSignature? FirstMatch(IEnumerable<string> bundleIds, IEnumerable<string> processNames)
    {
        ArgumentNullException.ThrowIfNull(bundleIds);
        ArgumentNullException.ThrowIfNull(processNames);
        var loweredBundles = bundleIds.Select(id => id.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        var loweredProcesses = processNames.Select(name => name.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        var index = lowercased.FindIndex(signature => signature.Matches(loweredBundles, loweredProcesses));
        return index < 0 ? null : Signatures[index];
    }

    private static JsonElement Required(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value
            : throw new KeyNotFoundException($"capture signatures: '{name}' is missing");

    private static JsonElement? Optional(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    private static List<string> Strings(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetString() ?? throw Malformed("a name")).ToList();

    private static KeyNotFoundException Malformed(string what) => new($"capture signatures: {what} is not a string");
}

/// <summary>
/// Heuristic screen-capture detection. The port of <c>ScreenCaptureMonitor</c>.
/// </summary>
/// <remarks>
/// Neither macOS nor Windows will say "the screen is being recorded", so this watches for the tools
/// people actually use. It is deliberately conservative — a false positive quietly postpones a
/// break, which is worse than missing one share. On Windows the running list is every process's
/// image name, which serves as both the bundle and the process names a signature looks for.
/// </remarks>
public sealed class ScreenCaptureMonitor : ICaptureSource
{
    private readonly CaptureSignatures signatures;
    private readonly Func<IReadOnlySet<string>> processLister;

    public ScreenCaptureMonitor(CaptureSignatures? signatures = null, Func<IReadOnlySet<string>>? processLister = null)
    {
        this.signatures = signatures ?? CaptureSignatures.Bundled() ?? new CaptureSignatures("", []);
        this.processLister = processLister ?? RunningProcessNames;
    }

    public bool IsCaptured() => MatchedSignature() is not null;

    public CaptureSignature? MatchedSignature()
    {
        var running = processLister();
        return signatures.FirstMatch(running, running);
    }

    public int SignatureCount => signatures.Signatures.Count;

    public int EnabledSignatureCount => signatures.Signatures.Count(signature => signature.Enabled);

    /// <summary>
    /// Every running process's name. On Windows that is the image name with its <c>.exe</c>, the
    /// spelling the signatures file uses; elsewhere (the core tests on the Mac) it is the bare name.
    /// Helper processes such as Zoom's <c>CptHost.exe</c> have no window, which is why the whole
    /// process table is read rather than the windowed apps.
    /// </summary>
    public static IReadOnlySet<string> RunningProcessNames()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                string name;
                try
                {
                    name = process.ProcessName;
                }
                catch (InvalidOperationException)
                {
                    // The process exited between being listed and being asked its name.
                    continue;
                }
                if (name.Length > 0)
                {
                    names.Add(OperatingSystem.IsWindows() ? name + ".exe" : name);
                }
            }
        }
        return names;
    }
}
