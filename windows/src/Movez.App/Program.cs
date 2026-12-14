using System.Windows;
using Movez.Core.App;

namespace Movez.App;

/// <summary>
/// The entry point. For now the app starts, shows nothing and exits; later phases grow it into the
/// tray app. <c>--smoke</c> mirrors the Mac binary's headless check: it proves the exe launches and
/// that the shared resources were embedded, then exits 0 without creating any window.
/// <c>--ci-probe</c> records the desktop Windows CI runs on (see <see cref="Debug.CiProbe"/>).
/// </summary>
internal static class Program
{
    [STAThread]
    internal static int Main(string[] args)
    {
        var arguments = new LaunchArguments(args);
        if (arguments.Smoke)
        {
            return Smoke();
        }

        if (arguments.CiProbe)
        {
            return Debug.CiProbe.Run(args);
        }

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Startup += (_, _) => application.Shutdown(0);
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
}
