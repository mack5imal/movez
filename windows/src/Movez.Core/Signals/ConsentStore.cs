namespace Movez.Core.Signals;

/// <summary>
/// One registry key, read-only: the shape the consent-store parser walks. The app hands in the real
/// registry; the tests hand in a tree built in memory, so the parser runs on the Mac.
/// </summary>
/// <remarks>
/// Disposing a node closes the key it holds. The parser disposes every child it opens and leaves
/// the root to whoever opened it.
/// </remarks>
public interface IRegistryNode : IDisposable
{
    /// <summary>The names of the key's direct subkeys, in the order the registry lists them.</summary>
    IReadOnlyList<string> SubKeyNames();

    /// <summary>A direct subkey, or null when it is not there (or vanished since it was listed).</summary>
    IRegistryNode? OpenSubKey(string name);

    /// <summary>A value of the key, or null when it is not there. A QWORD arrives as a long.</summary>
    object? GetValue(string name);
}

/// <summary>
/// Whether Windows' privacy consent store says an app is recording from a microphone right now.
/// </summary>
/// <remarks>
/// Windows keeps, per user, the last time each app started and stopped using the microphone, which
/// is what Settings' "currently in use" and the taskbar's microphone icon are drawn from. A packaged
/// app (new Teams, say) has a subkey of its own under <c>microphone</c>; a desktop app sits under
/// <c>NonPackaged</c>, keyed by its exe path with <c>#</c> for each backslash. An entry whose
/// <c>LastUsedTimeStart</c> is set and whose <c>LastUsedTimeStop</c> is still zero is a recording
/// that has not ended. Microsoft does not document this layout (DECISIONS 110), so the reader is
/// deliberately narrow: anything missing or of an unexpected type reads as not in use, because a
/// false positive silently postpones a break, which is worse than missing one call.
/// </remarks>
public static class ConsentStore
{
    /// <summary>The real store, under HKEY_CURRENT_USER.</summary>
    public const string MicrophonePath = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    /// <summary>The subkey desktop (unpackaged) apps are recorded under.</summary>
    public const string NonPackaged = "NonPackaged";

    public const string StartValue = "LastUsedTimeStart";
    public const string StopValue = "LastUsedTimeStop";

    /// <summary>True when any entry under <paramref name="microphone"/> is a recording still running.</summary>
    public static bool IsInUse(IRegistryNode? microphone) => microphone is not null && LiveEntries(microphone).Count > 0;

    /// <summary>
    /// The names of every entry still recording: packaged apps first, in the registry's order, then
    /// desktop apps. The probe prints them, so a real call can be checked against what was read.
    /// </summary>
    public static IReadOnlyList<string> LiveEntries(IRegistryNode microphone)
    {
        ArgumentNullException.ThrowIfNull(microphone);
        var live = new List<string>();
        foreach (var name in microphone.SubKeyNames())
        {
            using var child = microphone.OpenSubKey(name);
            if (child is null)
            {
                continue;
            }
            if (string.Equals(name, NonPackaged, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var appName in child.SubKeyNames())
                {
                    using var app = child.OpenSubKey(appName);
                    if (app is not null && IsLive(app))
                    {
                        live.Add(appName);
                    }
                }
            }
            else if (IsLive(child))
            {
                live.Add(name);
            }
        }
        return live;
    }

    /// <summary>
    /// Started and not yet stopped. A missing stop value is not taken for zero: only an entry that
    /// says outright that its recording has not ended counts.
    /// </summary>
    public static bool IsLive(IRegistryNode entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return FileTime(entry.GetValue(StartValue)) is > 0 && FileTime(entry.GetValue(StopValue)) is 0;
    }

    /// <summary>A FILETIME as the registry hands it back: a QWORD (long), or eight raw bytes.</summary>
    private static long? FileTime(object? value) => value switch
    {
        long quad => quad,
        ulong unsignedQuad => unchecked((long)unsignedQuad),
        int dword => dword,
        byte[] { Length: 8 } bytes => BitConverter.ToInt64(bytes, 0),
        _ => null,
    };
}
