namespace Movez.Core.App;

/// <summary>Command-line switches understood by <c>Movez.exe</c>.</summary>
/// <remarks>
/// The app is a tray app, so these switches exist so the build can be exercised head-lessly from
/// the scripts and from the verification harnesses, as the Mac binary's are:
/// <list type="bullet">
/// <item><c>--smoke</c> checks the embedded resources and exits.</item>
/// <item><c>--snapshot &lt;surface&gt; --out &lt;path&gt;</c> renders a UI surface offscreen to a PNG.</item>
/// <item><c>--probe-signals</c> prints one line per system-signal reader.</item>
/// <item><c>--overlay-hygiene</c> opens the break overlay on every screen and reports window state.</item>
/// <item><c>--panel-hygiene</c> shows each floating panel and reports activation state.</item>
/// </list>
/// Windows adds four: <c>--data-dir &lt;folder&gt;</c>, which keeps the state, history and settings
/// in that folder instead of <c>%APPDATA%\Movez</c>, <c>--ci-probe</c>, which records the
/// desktop Windows CI runs on, <c>--font-check</c>, which reports the face every text style
/// resolves to (with <c>--out</c>, also into that folder's <c>font-check.txt</c>), and
/// <c>--hygiene-target --out &lt;file&gt;</c>, the window the two hygiene harnesses type at, which
/// records every key it receives into that file; the two harnesses find it with
/// <c>--target-log &lt;file&gt;</c>. <c>--smoke --data-dir &lt;folder&gt;</c> and
/// <c>--smoke-relaunch --data-dir &lt;folder&gt;</c> are the two halves of the scripted session
/// Windows CI runs end to end.
/// </remarks>
public sealed class LaunchArguments
{
    public LaunchArguments(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        for (var index = 0; index < arguments.Count; index++)
        {
            var next = index + 1 < arguments.Count ? arguments[index + 1] : null;
            switch (arguments[index])
            {
                case "--smoke":
                    Smoke = true;
                    break;
                case "--snapshot":
                    Snapshot = next;
                    if (next is not null)
                    {
                        index++;
                    }
                    break;
                case "--out":
                    Out = next;
                    if (next is not null)
                    {
                        index++;
                    }
                    break;
                case "--probe-signals":
                    ProbeSignals = true;
                    break;
                case "--overlay-hygiene":
                    OverlayHygiene = true;
                    break;
                case "--panel-hygiene":
                    PanelHygiene = true;
                    break;
                case "--ci-probe":
                    CiProbe = true;
                    break;
                case "--font-check":
                    FontCheck = true;
                    break;
                case "--hygiene-target":
                    HygieneTarget = true;
                    break;
                case "--smoke-relaunch":
                    SmokeRelaunch = true;
                    break;
                case "--target-log":
                    TargetLog = next;
                    if (next is not null)
                    {
                        index++;
                    }
                    break;
                default:
                    break;
            }
        }
        // The one parser of the data folder's argument, so `--data-dir=<folder>` works as well.
        DataDir = MovezPaths.DataDirArgument(arguments);
    }

    /// <summary>
    /// Without <see cref="DataDir"/>, the resource check the Mac's <c>--smoke</c> is; with it, the
    /// first half of the scripted session (see <see cref="SmokeRelaunch"/>).
    /// </summary>
    public bool Smoke { get; }

    /// <summary>
    /// The second half of the scripted smoke session: relaunched in the data folder the first half
    /// left behind, it checks what was kept and then stays up as the running app until a second
    /// launch asks it to open its flyout.
    /// </summary>
    public bool SmokeRelaunch { get; }

    public string? Snapshot { get; }

    public string? Out { get; }

    public bool ProbeSignals { get; }

    public bool OverlayHygiene { get; }

    public bool PanelHygiene { get; }

    /// <summary>Where the data files live instead of <c>%APPDATA%\Movez</c>, when given.</summary>
    public string? DataDir { get; }

    public bool CiProbe { get; }

    public bool FontCheck { get; }

    /// <summary>
    /// The hygiene harnesses' stand-in for the app the user is typing into: a window in a process of
    /// its own that records every key it receives into <see cref="Out"/>.
    /// </summary>
    public bool HygieneTarget { get; }

    /// <summary>The file a running <c>--hygiene-target</c> writes, which <c>--overlay-hygiene</c> and <c>--panel-hygiene</c> type at.</summary>
    public string? TargetLog { get; }

    /// <summary>True when the process was launched to do one job and exit rather than to sit in the tray.</summary>
    public bool IsHeadless => Smoke || SmokeRelaunch || Snapshot is not null || ProbeSignals || OverlayHygiene || PanelHygiene || CiProbe || FontCheck || HygieneTarget;
}
