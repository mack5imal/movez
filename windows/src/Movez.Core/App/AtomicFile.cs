using System.Globalization;
using System.Text;

namespace Movez.Core.App;

/// <summary>
/// The one way Movez writes a file: to a hidden sibling temp file, flushed to disk, then swapped
/// into place with <see cref="File.Replace(string, string, string?)"/>. A crash or a kill at any
/// moment leaves either the old file or the new one, never half of either. The state, history and
/// settings files all go through here.
/// </summary>
internal static class AtomicFile
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Writes <paramref name="contents"/> to <paramref name="path"/> atomically, readable by its
    /// owner only where the file system has Unix modes.
    /// </summary>
    /// <param name="afterTemporaryWritten">
    /// For tests: called with the temp file's path once it is written and before the swap, so a
    /// test can stand in for the process dying at the worst moment.
    /// </param>
    public static void Write(string path, string contents, Action<string>? afterTemporaryWritten = null)
    {
        var target = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(target) ?? ".";
        var temporary = Path.Combine(directory, $".{Path.GetFileName(target)}.{Guid.NewGuid():D}");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = Utf8.GetBytes(contents);
                stream.Write(bytes, 0, bytes.Length);
                // Flushed through to the disk before the swap, so a power cut straight after the
                // replace cannot leave the new name pointing at bytes that were never written.
                stream.Flush(flushToDisk: true);
            }
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            afterTemporaryWritten?.Invoke(temporary);
            if (File.Exists(target))
            {
                File.Replace(temporary, target, destinationBackupFileName: null);
            }
            else
            {
                File.Move(temporary, target);
            }
        }
        catch
        {
            // A failed save would otherwise leave one hidden temp file behind per attempt.
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>
    /// <c>history.json.unreadable-20261116T093000Z</c>, beside the file it was: the stamp Swift's
    /// <c>ISO8601DateFormatter</c> writes with no separators, in UTC.
    /// </summary>
    public static string UnreadableName(string path, DateTimeOffset now) =>
        $"{path}.unreadable-{now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}";
}
