using System.IO;
using System.Security.Cryptography;
using System.Text;
using Movez.App.MenuBar;

namespace Movez.App;

/// <summary>
/// One Movez per data folder (DECISIONS 118). The first launch holds a named mutex for as long as it
/// runs; a second launch finds it held, signals the first through a named event to open its flyout,
/// and exits before it has made a tray icon or touched a file.
/// </summary>
/// <remarks>
/// The names are in the session's <c>Local\</c> namespace and carry a hash of the data folder, so
/// a copy run against a scratch folder (<c>--data-dir</c>, as the smoke run and a developer do) is
/// not mistaken for the real app, while two launches against the same folder, which would write
/// the same files, can never both run. Nothing here uses the network: the signal is a kernel event.
/// </remarks>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private readonly EventWaitHandle openRequest;
    private RegisteredWaitHandle? listening;

    private SingleInstance(Mutex mutex, EventWaitHandle openRequest)
    {
        this.mutex = mutex;
        this.openRequest = openRequest;
    }

    /// <summary>The mutex's name for <paramref name="dataDirOverride"/>; the default folder when null.</summary>
    public static string MutexName(string? dataDirOverride) => @"Local\Movez." + Key(dataDirOverride);

    /// <summary>The event a second launch sets to ask the first to open its flyout.</summary>
    public static string EventName(string? dataDirOverride) => MutexName(dataDirOverride) + ".open";

    /// <summary>
    /// Claims the data folder. Returns the claim, or null when another Movez holds it, in which case
    /// that one has already been asked to open its flyout.
    /// </summary>
    public static SingleInstance? Acquire(string? dataDirOverride)
    {
        // Made (or opened) before the mutex is checked, so a second launch that comes in while the
        // first is still starting leaves its request set for the first to find when it listens.
        var openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, EventName(dataDirOverride));
        var mutex = new Mutex(true, MutexName(dataDirOverride), out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            // This launch was started by the foreground process, so it may hand that right on.
            // Without it Windows' foreground lock refuses the running app's activation, and its
            // flyout would show without focus, never hear Esc or close when the user clicks away.
            // A refusal changes nothing, so the result is ignored.
            _ = NativeTray.AllowSetForegroundWindow(NativeTray.AsfwAny);
            _ = openRequest.Set();
            openRequest.Dispose();
            return null;
        }
        return new SingleInstance(mutex, openRequest);
    }

    /// <summary>Calls <paramref name="onOpenRequest"/>, on a pool thread, each time a later launch asks.</summary>
    public void Listen(Action onOpenRequest)
    {
        ArgumentNullException.ThrowIfNull(onOpenRequest);
        listening?.Unregister(null);
        listening = ThreadPool.RegisterWaitForSingleObject(openRequest, (_, _) => onOpenRequest(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        listening?.Unregister(null);
        listening = null;
        openRequest.Dispose();
        mutex.ReleaseMutex();
        mutex.Dispose();
    }

    /// <summary>A short, stable key for the folder: the default folder, or a hash of the override's full, case-folded path.</summary>
    private static string Key(string? dataDirOverride)
    {
        if (dataDirOverride is not { Length: > 0 } folder)
        {
            return "default";
        }
        var full = Path.GetFullPath(folder).TrimEnd('\\', '/').ToUpperInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(full));
        return Convert.ToHexString(hash, 0, 8);
    }
}
