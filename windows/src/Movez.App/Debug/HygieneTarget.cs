using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Movez.App.Desktop;

namespace Movez.App.Debug;

/// <summary>
/// <c>Movez.exe --hygiene-target --out &lt;file&gt;</c>: the app the user is typing into, for the two
/// hygiene harnesses. A plain window in a process of its own that takes the foreground and writes
/// a line to the file for every key message it receives, so a harness can count exactly what leaked.
/// </summary>
/// <remarks>
/// A harness-owned window rather than Notepad: what Notepad does with a key is Notepad's business,
/// and reading its text back would need UI Automation. This one records the raw messages
/// (<c>WM_KEYDOWN</c>, <c>WM_SYSKEYDOWN</c>, <c>WM_CHAR</c> and their kin) at the window procedure,
/// before WPF sees them. The first line is <c>ready &lt;hwnd&gt;</c>. It exits when its window is
/// closed (the harness posts <c>WM_CLOSE</c> when it is done) or on its own after two minutes, so a
/// harness that dies never leaves it behind.
/// </remarks>
internal static class HygieneTarget
{
    public const string Title = "movez hygiene target";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    public static int Run(string? outFile)
    {
        if (outFile is null)
        {
            return 2;
        }
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var window = new Window
        {
            Title = Title,
            Width = 420,
            Height = 240,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap },
        };
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(Record(outFile));
            Append(outFile, "ready " + handle.ToInt64().ToString(CultureInfo.InvariantCulture));
        };
        window.Loaded += (_, _) =>
        {
            _ = window.Activate();
            _ = NativeWindows.SetForegroundWindow(new WindowInteropHelper(window).Handle);
            if (window.Content is TextBox box)
            {
                _ = box.Focus();
            }
        };
        var lifetime = new DispatcherTimer(Lifetime, DispatcherPriority.Normal, (_, _) => application.Shutdown(0), application.Dispatcher);
        lifetime.Start();
        application.Startup += (_, _) => window.Show();
        return application.Run();
    }

    private static HwndSourceHook Record(string outFile) =>
        (IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (message is NativeWindows.WmKeyDown or NativeWindows.WmKeyUp or NativeWindows.WmChar
                or NativeWindows.WmSysKeyDown or NativeWindows.WmSysKeyUp or NativeWindows.WmSysChar)
            {
                Append(outFile, string.Create(CultureInfo.InvariantCulture, $"key msg=0x{message:X4} code=0x{wParam.ToInt64():X}"));
            }
            return IntPtr.Zero;
        };

    private static void Append(string file, string line) => File.AppendAllText(file, line + "\n");
}

/// <summary>
/// A running <see cref="HygieneTarget"/>, from the harness's side. The CI step starts the target
/// (app code never starts a process, which <c>SecurityAndCopyTests</c> enforces) and hands the
/// harness the file the target writes; the harness finds the window from its <c>ready</c> line.
/// </summary>
internal sealed class HygieneTargetWindow : IDisposable
{
    private readonly string file;

    private HygieneTargetWindow(string file, IntPtr handle)
    {
        this.file = file;
        Handle = handle;
    }

    public IntPtr Handle { get; }

    /// <summary>Waits, up to fifteen seconds, for the target writing <paramref name="file"/> to say it is ready. Null if it never does.</summary>
    public static HygieneTargetWindow? Attach(string? file, Action<string> log)
    {
        if (file is null)
        {
            log("no target: pass --target-log <file> written by Movez.exe --hygiene-target --out <file>");
            return null;
        }
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (ReadLines(file).FirstOrDefault(line => line.StartsWith("ready ", StringComparison.Ordinal)) is { } ready
                && long.TryParse(ready.AsSpan(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                return new HygieneTargetWindow(file, new IntPtr(value));
            }
            Hygiene.Pump(TimeSpan.FromMilliseconds(50));
        }
        log("the hygiene target never said it was ready in " + file);
        return null;
    }

    /// <summary>How many key messages the target has received so far.</summary>
    public int KeyCount => ReadLines(file).Count(line => line.StartsWith("key ", StringComparison.Ordinal));

    /// <summary>The key messages the target has received, for the diagnostics of a failure.</summary>
    public IReadOnlyList<string> Keys => ReadLines(file).Where(line => line.StartsWith("key ", StringComparison.Ordinal)).ToList();

    public bool IsForeground => NativeWindows.GetForegroundWindow() == Handle;

    /// <summary>Makes the target the foreground window, waiting up to five seconds. Whether it is.</summary>
    public bool BringToFront()
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!IsForeground && DateTime.UtcNow < deadline)
        {
            _ = NativeWindows.SetForegroundWindow(Handle);
            Hygiene.Pump(TimeSpan.FromMilliseconds(100));
        }
        return IsForeground;
    }

    /// <summary>Asks the target to close, which ends its process; the CI step stops it as well if it lingers.</summary>
    public void Dispose() => _ = NativeWindows.PostMessage(Handle, NativeWindows.WmClose, IntPtr.Zero, IntPtr.Zero);

    private static List<string> ReadLines(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return [];
            }
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        }
        catch (IOException)
        {
            return [];
        }
    }
}

/// <summary>What the two hygiene harnesses share: their output, and waiting on the dispatcher.</summary>
internal static class Hygiene
{
    /// <summary>Runs the dispatcher's queue for <paramref name="duration"/>, so windows are shown, laid out and activated.</summary>
    public static void Pump(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Pumps until <paramref name="condition"/> holds or <paramref name="timeout"/> passes. Whether it held.</summary>
    public static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }
            Pump(TimeSpan.FromMilliseconds(25));
        }
        return true;
    }

    /// <summary>
    /// A report that goes to standard output as it is written (the CI step redirects it) and, given
    /// a path, to that file at the end. Cleanliness note: these writes are a command-line tool's
    /// output, not logging.
    /// </summary>
    public sealed class Report(TextWriter output)
    {
        private readonly List<string> lines = [];

        public IReadOnlyList<string> Lines => lines;

        public void Emit(string line)
        {
            lines.Add(line);
            output.WriteLine(line);
            output.Flush();
        }

        public void WriteTo(string? path)
        {
            if (path is null)
            {
                return;
            }
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }
            File.WriteAllText(path, string.Join('\n', lines) + "\n");
        }
    }
}
