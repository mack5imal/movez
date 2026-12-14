namespace Movez.Core.Scheduler;

/// <summary>
/// The scheduler never reads the system time directly. Everything it does is a function of a clock
/// it is handed, which is what lets a 55-minute interval be exercised in 55 milliseconds and what
/// makes the debug time-scale possible.
/// </summary>
public interface IClock
{
    DateTimeOffset Now { get; }
}

/// <summary>Wall-clock time, optionally running fast for debugging.</summary>
/// <remarks>
/// Changing the scale re-bases the origin, so time never jumps backwards or forwards when the user
/// flips from 1× to 60× mid-session.
/// </remarks>
public sealed class SystemClock : IClock
{
    private DateTimeOffset scaledOrigin;
    private DateTimeOffset realOrigin;
    private double timeScale;

    public SystemClock(double timeScale = 1)
    {
        this.timeScale = timeScale;
        var now = DateTimeOffset.Now;
        scaledOrigin = now;
        realOrigin = now;
    }

    /// <summary>
    /// Going back to 1× snaps the clock to wall time rather than keeping the lead a faster scale
    /// built up: a clock left hours ahead stamped future times on everything until the app quit
    /// (DECISIONS 85). Any other change re-bases, so a faster clock carries on from where it was.
    /// </summary>
    public double TimeScale
    {
        get => timeScale;
        set
        {
            var oldValue = timeScale;
            timeScale = value;
            if (value == oldValue)
            {
                return;
            }
            if (value == 1)
            {
                var wall = DateTimeOffset.Now;
                scaledOrigin = wall;
                realOrigin = wall;
            }
            else
            {
                Rebase(oldValue);
            }
        }
    }

    public DateTimeOffset Now => scaledOrigin.AddSeconds((DateTimeOffset.Now - realOrigin).TotalSeconds * timeScale);

    /// <summary>
    /// Re-anchors the origin using the scale that was in force, so scaled time is continuous across
    /// the change instead of jumping backwards or forwards.
    /// </summary>
    private void Rebase(double previousScale)
    {
        scaledOrigin = scaledOrigin.AddSeconds((DateTimeOffset.Now - realOrigin).TotalSeconds * previousScale);
        realOrigin = DateTimeOffset.Now;
    }
}

/// <summary>A clock the tests move by hand.</summary>
public sealed class ManualClock : IClock
{
    /// <summary>Swift's default, <c>Date(timeIntervalSince1970: 1_767_225_600)</c>: 2026-01-01 00:00 UTC.</summary>
    public ManualClock()
        : this(DateTimeOffset.FromUnixTimeSeconds(1_767_225_600))
    {
    }

    public ManualClock(DateTimeOffset now)
    {
        Now = now;
    }

    public DateTimeOffset Now { get; private set; }

    /// <summary>
    /// Moves the clock on by <paramref name="seconds"/>, rounded to the nearest tick. .NET's
    /// <c>AddSeconds</c> truncates, so 304.9 s and then 0.1 s would land a tick short of 305 s,
    /// where Swift's double arithmetic lands on it.
    /// </summary>
    public void Advance(double seconds)
    {
        Now = Now.AddTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond));
    }

    public void Set(DateTimeOffset date)
    {
        Now = date;
    }
}
