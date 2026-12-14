using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Movez.App.Debug;

/// <summary>
/// What <c>Movez.exe --ci-probe</c> measured about the desktop it runs on. The window-behaviour
/// checks later in the port (overlay and panel hygiene, the keystroke-leak check) depend on facts
/// that no primary source documents for GitHub's Windows runners: whether the job owns an
/// interactive window station, how big and how dense the screen is, and whether a window the job
/// opens can take the foreground. The probe records them so those harnesses are built against
/// measured facts, and so a runner-image change that breaks them can be diagnosed from one file.
/// </summary>
internal sealed record CiProbeReport(
    string WindowStation,
    bool UserInteractive,
    int SessionId,
    int ScreenWidth,
    int ScreenHeight,
    int SystemDpi,
    int MonitorCount,
    bool SetForegroundWindowReturned,
    bool ProbeWindowBecameForeground,
    string ForegroundWindowClass,
    bool NotepadPresent,
    string NotepadPath,
    int RenderCapabilityTier,
    string OsVersion,
    string OsDescription,
    string ProcessArchitecture,
    string? Error)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>
    /// The report as JSON with fixed camelCase keys, so the CI summary and later phases can read it
    /// without knowing the C# property names.
    /// </summary>
    internal string ToJson()
    {
        var fields = new Dictionary<string, object?>
        {
            ["windowStation"] = WindowStation,
            ["userInteractive"] = UserInteractive,
            ["sessionId"] = SessionId,
            ["primaryScreen"] = new Dictionary<string, object>
            {
                ["width"] = ScreenWidth,
                ["height"] = ScreenHeight,
                ["dpi"] = SystemDpi,
                ["scalePercent"] = SystemDpi * 100 / 96,
            },
            ["monitorCount"] = MonitorCount,
            ["foreground"] = new Dictionary<string, object>
            {
                ["setForegroundWindowReturned"] = SetForegroundWindowReturned,
                ["probeWindowBecameForeground"] = ProbeWindowBecameForeground,
                ["foregroundWindowClass"] = ForegroundWindowClass,
            },
            ["notepadPresent"] = NotepadPresent,
            ["notepadPath"] = NotepadPath,
            ["renderCapabilityTier"] = RenderCapabilityTier,
            ["osVersion"] = OsVersion,
            ["osDescription"] = OsDescription,
            ["processArchitecture"] = ProcessArchitecture,
            ["error"] = Error,
        };
        return JsonSerializer.Serialize(fields, Options);
    }
}

/// <summary>
/// <c>Movez.exe --ci-probe [--out &lt;dir&gt;]</c>: measures the desktop, writes
/// <c>ci-probe.json</c> to the given folder (the working folder by default) and prints it. It exits 0
/// whatever it finds; only a crash is a failure, because the facts are the result, not a verdict.
/// </summary>
internal static partial class CiProbe
{
    internal const string FileName = "ci-probe.json";

    /// <summary>How long the probe window is given to become the foreground window.</summary>
    private static readonly TimeSpan ForegroundSettle = TimeSpan.FromMilliseconds(750);

    internal static int Run(string[] args)
    {
        var outDirectory = OptionValue(args, "--out") ?? Environment.CurrentDirectory;
        var report = Measure();
        var json = report.ToJson();

        Directory.CreateDirectory(outDirectory);
        File.WriteAllText(Path.Combine(outDirectory, FileName), json + "\n");

        // A WinExe has no console of its own, but a parent that redirects stdout (the CI step does)
        // still receives what is written here.
        Console.Out.WriteLine(json);
        Console.Out.Flush();
        return 0;
    }

    private static string? OptionValue(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    /// <summary>
    /// Takes every measurement. The foreground check needs a WPF dispatcher, so it runs inside a
    /// short-lived <see cref="Application"/>; anything it throws is caught and recorded so the rest
    /// of the report still reaches the log.
    /// </summary>
    private static CiProbeReport Measure()
    {
        var notepadPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        var setForegroundReturned = false;
        var becameForeground = false;
        var foregroundClass = "-";
        var tier = -1;
        string? error = null;

        try
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            application.Startup += (_, _) =>
            {
                try
                {
                    tier = RenderCapability.Tier >> 16;
                    (setForegroundReturned, becameForeground, foregroundClass) = ProbeForeground();
                }
                catch (Exception exception)
                {
                    error = exception.ToString();
                }
                finally
                {
                    application.Shutdown(0);
                }
            };
            application.Run();
        }
        catch (Exception exception)
        {
            error = exception.ToString();
        }

        return new CiProbeReport(
            WindowStation: WindowStationName(),
            UserInteractive: Environment.UserInteractive,
            SessionId: System.Diagnostics.Process.GetCurrentProcess().SessionId,
            ScreenWidth: GetSystemMetrics(SmCxScreen),
            ScreenHeight: GetSystemMetrics(SmCyScreen),
            SystemDpi: (int)GetDpiForSystem(),
            MonitorCount: GetSystemMetrics(SmCMonitors),
            SetForegroundWindowReturned: setForegroundReturned,
            ProbeWindowBecameForeground: becameForeground,
            ForegroundWindowClass: foregroundClass,
            NotepadPresent: File.Exists(notepadPath),
            NotepadPath: notepadPath,
            RenderCapabilityTier: tier,
            OsVersion: Environment.OSVersion.VersionString,
            OsDescription: RuntimeInformation.OSDescription,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            Error: error);
    }

    /// <summary>
    /// Shows a small test window, asks Windows to bring it to the foreground, waits for the request
    /// to settle while pumping the dispatcher, then reads back which window actually is foreground.
    /// </summary>
    private static (bool Returned, bool BecameForeground, string ForegroundClass) ProbeForeground()
    {
        var window = new Window
        {
            Title = "Movez CI probe",
            Width = 320,
            Height = 200,
            Left = 100,
            Top = 100,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = true,
        };
        window.Show();
        PumpFor(TimeSpan.FromMilliseconds(200));

        var handle = new WindowInteropHelper(window).Handle;
        var returned = SetForegroundWindow(handle);
        PumpFor(ForegroundSettle);

        var foreground = GetForegroundWindow();
        var foregroundClass = foreground == IntPtr.Zero ? "-" : ClassName(foreground);
        window.Close();
        return (returned, foreground == handle, foregroundClass);
    }

    /// <summary>Runs the dispatcher's queue for the given time so activation messages are handled.</summary>
    private static void PumpFor(TimeSpan duration)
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

    private static string WindowStationName()
    {
        const int bufferChars = 256;
        var buffer = Marshal.AllocHGlobal(bufferChars * sizeof(char));
        try
        {
            var station = GetProcessWindowStation();
            return GetUserObjectInformation(station, UoiName, buffer, bufferChars * sizeof(char), out _)
                ? Marshal.PtrToStringUni(buffer) ?? "-"
                : string.Create(CultureInfo.InvariantCulture, $"error {Marshal.GetLastPInvokeError()}");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static string ClassName(IntPtr window)
    {
        const int bufferChars = 256;
        var buffer = Marshal.AllocHGlobal(bufferChars * sizeof(char));
        try
        {
            var length = GetClassName(window, buffer, bufferChars);
            return length > 0 ? Marshal.PtrToStringUni(buffer, length) : "-";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;
    private const int SmCMonitors = 80;
    private const int UoiName = 2;

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForSystem();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr GetProcessWindowStation();

    [LibraryImport("user32.dll", EntryPoint = "GetUserObjectInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetUserObjectInformation(IntPtr handle, int index, IntPtr info, int length, out int lengthNeeded);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static partial int GetClassName(IntPtr window, IntPtr className, int maxCount);
}
