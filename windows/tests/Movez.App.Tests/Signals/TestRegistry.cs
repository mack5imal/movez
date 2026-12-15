using Microsoft.Win32;
using Movez.Core.Signals;

namespace Movez.App.Tests.Signals;

/// <summary>
/// The only registry writer in the tests. It writes fake consent-store records under
/// <c>HKCU\Software\Movez.Tests</c> and refuses every other path, so no test can write into the
/// real consent store, which Windows' own service owns and Settings' recent activity shows.
/// </summary>
internal static class TestRegistry
{
    public const string Root = @"Software\Movez.Tests";

    /// <summary>
    /// The xUnit collection every class that writes here joins, so one class's clean-up never
    /// deletes the tree under another class's running test.
    /// </summary>
    public const string Collection = "Movez.Tests registry";

    /// <summary>The test's stand-in for <see cref="ConsentStore.MicrophonePath"/>.</summary>
    public const string Microphone = Root + @"\ConsentStore\microphone";

    /// <summary>
    /// The path as it will be written, or an exception when it is not inside <see cref="Root"/>.
    /// Empty, <c>.</c> and <c>..</c> segments are refused outright, so no spelling can climb out.
    /// </summary>
    public static string Guard(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('/', '\\');
        var segments = normalized.Split('\\');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or ".."))
        {
            throw new InvalidOperationException($"refusing to write registry path '{path}': it has an empty or relative segment");
        }
        if (!normalized.Equals(Root, StringComparison.OrdinalIgnoreCase)
            && !normalized.StartsWith(Root + @"\", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"refusing to write registry path '{path}': only {Root} may be written by tests");
        }
        return normalized;
    }

    /// <summary>Writes one usage record: the two FILETIMEs the consent store keeps per app.</summary>
    public static void WriteUsage(string entryPath, long start, long stop)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Guard(entryPath), writable: true);
        key.SetValue(ConsentStore.StartValue, start, RegistryValueKind.QWord);
        key.SetValue(ConsentStore.StopValue, stop, RegistryValueKind.QWord);
    }

    /// <summary>Removes everything the tests wrote.</summary>
    public static void DeleteAll() => Registry.CurrentUser.DeleteSubKeyTree(Guard(Root), throwOnMissingSubKey: false);
}
