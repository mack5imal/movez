using System.IO;
using System.Windows;
using Movez.Core.App;

namespace Movez.App;

/// <summary>
/// The entry point. With no switches it is the tray app (see <see cref="AppShell"/>): one per data
/// folder, so a second launch asks the running one to open its flyout and exits (see
/// <see cref="SingleInstance"/>). <c>--smoke</c> mirrors the Mac binary's headless check: it proves
/// the exe launches and that the shared resources were embedded, then exits 0 without creating any
/// window; given <c>--data-dir</c>, it and <c>--smoke-relaunch</c> are the two halves of the
/// scripted session Windows CI runs (see <see cref="Debug.Smoke"/>).
/// <c>--probe-signals</c> prints what each Windows signal reader sees (see <see cref="Signals.WindowsSignals.Probe"/>).
/// <c>--ci-probe</c> records the desktop Windows CI runs on (see <see cref="Debug.CiProbe"/>).
/// <c>--snapshot</c> renders surfaces offscreen (see <see cref="Debug.SnapshotRenderer"/>) and
/// <c>--font-check</c> reports the face each text style resolves to (see <see cref="Debug.FontCheck"/>).
/// <c>--overlay-hygiene</c> and <c>--panel-hygiene</c> check the break overlay and the floating
/// panels on a real desktop (see <see cref="Debug.OverlayHygiene"/> and <see cref="Debug.PanelHygiene"/>),
/// typing at the window <c>--hygiene-target</c> opens in a second process, which the CI step starts
/// and names with <c>--target-log</c>.
/// </summary>
internal static class Program
{
    [STAThread]
    internal static int Main(string[] args)
    {
        var arguments = new LaunchArguments(args);
        if (arguments.SmokeRelaunch || (arguments.Smoke && arguments.DataDir is not null))
        {
            return Debug.Smoke.Run(arguments);
        }

        if (arguments.Smoke)
        {
            return Smoke();
        }

        if (arguments.ProbeSignals)
        {
            return Signals.WindowsSignals.Probe(Console.Out);
        }

        if (arguments.CiProbe)
        {
            return Debug.CiProbe.Run(args);
        }

        if (arguments.FontCheck)
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            return RunFontCheck(arguments.Out);
        }

        if (arguments.HygieneTarget)
        {
            return Debug.HygieneTarget.Run(arguments.Out);
        }

        if (arguments.OverlayHygiene)
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            return Debug.OverlayHygiene.Run(arguments.Out, arguments.TargetLog, Console.Out);
        }

        if (arguments.PanelHygiene)
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            return Debug.PanelHygiene.Run(arguments.Out, arguments.TargetLog, Console.Out);
        }

        if (arguments.Snapshot is { } surface)
        {
            // The Application registers the pack scheme the embedded fonts are read through.
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            return Debug.SnapshotRenderer.RunCli(surface, arguments.Out, Console.Out, Console.Error);
        }

        return RunTrayApp(arguments);
    }

    /// <summary>
    /// The app itself. The data folder is claimed before anything else, so a second launch exits
    /// before it has made a tray icon or opened a file.
    /// </summary>
    private static int RunTrayApp(LaunchArguments arguments)
    {
        using var instance = SingleInstance.Acquire(arguments.DataDir);
        if (instance is null)
        {
            Console.Out.WriteLine("Movez is already running for this data folder, so it was asked to open its menu.");
            Console.Out.Flush();
            return 0;
        }
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var shell = new AppShell(arguments);
        application.Startup += (_, _) =>
        {
            if (!shell.Launch())
            {
                application.Shutdown(1);
                return;
            }
            instance.Listen(() => application.Dispatcher.BeginInvoke(shell.OpenFlyout));
        };
        return application.Run();
    }

    /// <summary>
    /// Returns 0 when every shared resource is embedded and non-empty, 1 otherwise. A WinExe has no
    /// console to print to, so the exit code is the whole answer.
    /// </summary>
    private static int Smoke()
    {
        string[] names = [MovezResources.MovementLibrary, MovezResources.StrengthLibrary, MovezResources.HealthAndSafety];
        return names.All(name => MovezResources.ReadBytes(name).Length > 0) ? 0 : 1;
    }

    /// <summary>
    /// Runs the font check to standard output and, given a folder, to its <c>font-check.txt</c>
    /// as well, since a GUI exe's output is only seen when the caller redirects it. 0 when every
    /// style resolved to Manrope at its weight, 1 otherwise.
    /// </summary>
    private static int RunFontCheck(string? folder)
    {
        using var report = new StringWriter();
        var ok = Debug.FontCheck.Run(report);
        Console.Out.Write(report.ToString());
        Console.Out.Flush();
        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "font-check.txt"), report.ToString());
        }
        return ok ? 0 : 1;
    }
}
