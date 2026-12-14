using System.Globalization;

namespace Movez.Core.Signals;

/// <summary>
/// <c>Movez.exe --probe-signals</c>: reads every real source once a second for five seconds and
/// prints what it found.
/// </summary>
/// <remarks>
/// The port of <c>Sources/movez/Signals/SignalProbe.swift</c>. The readers are the only part of
/// movez that cannot be unit tested, since they talk to the operating system; the probe is how a
/// build proves they run on a real machine without crashing. The core holds the probe's shape and
/// its output line, and the app hands in the Windows readers. The output is the command's result,
/// not debug logging, and spells booleans as Swift prints them so the two probes read alike.
/// </remarks>
public static class SignalProbe
{
    public const int Samples = 5;

    /// <summary>"idle=3 mic=false captured=false fullscreen=false frontmost=-"</summary>
    public static string Line(double idleSeconds, bool micInUse, bool captured, FullscreenReading reading) =>
        string.Join(" ", [
            string.Create(CultureInfo.InvariantCulture, $"idle={(int)idleSeconds}"),
            $"mic={Spell(micInUse)}",
            $"captured={Spell(captured)}",
            $"fullscreen={Spell(reading.IsFullscreen)}",
            $"frontmost={reading.BundleId ?? "-"}",
        ]);

    /// <summary>
    /// Takes <see cref="Samples"/> readings a second apart, writes each line and then "probe ok",
    /// and returns the exit code. <paramref name="wait"/> is the pause between samples, so a test
    /// need not sleep.
    /// </summary>
    public static int Run(
        IIdleSource idle,
        IMicSource mic,
        ICaptureSource capture,
        IFullscreenSource fullscreen,
        TextWriter output,
        Action<TimeSpan> wait)
    {
        ArgumentNullException.ThrowIfNull(idle);
        ArgumentNullException.ThrowIfNull(mic);
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(fullscreen);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(wait);
        var noExceptions = new HashSet<string>(StringComparer.Ordinal);
        for (var remaining = Samples; remaining > 0; remaining--)
        {
            var reading = fullscreen.Reading(noExceptions);
            output.WriteLine(Line(idle.IdleSeconds(), mic.IsInUse(), capture.IsCaptured(), reading));
            output.Flush();
            if (remaining > 1)
            {
                wait(TimeSpan.FromSeconds(1));
            }
        }
        output.WriteLine("probe ok");
        output.Flush();
        return 0;
    }

    private static string Spell(bool value) => value ? "true" : "false";
}
