using Movez.Core.Signals;

namespace Movez.Core.Tests.Signals;

// Settable stand-ins for the four system sources, for the tests. The port of
// Tests/movezTests/FakeSignalSources.swift. The debug injectors do not use these: they hold values
// in SignalOverrides, which the real sources are wrapped in.

public sealed class FakeIdleSource : IIdleSource
{
    public double Seconds { get; set; }

    /// <summary>How many times the source was read, so a test can see that nothing polled it.</summary>
    public int Reads { get; private set; }

    public double IdleSeconds()
    {
        Reads += 1;
        return Seconds;
    }
}

public sealed class FakeMicSource : IMicSource
{
    public bool InUse { get; set; }

    public bool IsInUse() => InUse;
}

public sealed class FakeCaptureSource : ICaptureSource
{
    public bool Captured { get; set; }

    public bool IsCaptured() => Captured;
}

public sealed class FakeFullscreenSource : IFullscreenSource
{
    public bool IsFullscreen { get; set; }

    public string? BundleId { get; set; }

    public FullscreenReading Reading(IReadOnlySet<string> exceptions)
    {
        if (BundleId is { } bundleId && exceptions.Contains(bundleId))
        {
            return new FullscreenReading(false, bundleId);
        }
        return new FullscreenReading(IsFullscreen, BundleId);
    }
}

/// <summary>
/// Timers that never fire on their own: the tests poll by hand on the manual clock, the way the
/// timer would while it runs, and ask only whether one is running and at what interval.
/// </summary>
public sealed class ManualRepeatingTimers : IRepeatingTimers
{
    private readonly List<Entry> entries = [];

    /// <summary>The interval of every timer started, in order.</summary>
    public IReadOnlyList<TimeSpan> Started => entries.Select(entry => entry.Interval).ToList();

    /// <summary>Fires every timer still running once, as one real tick of each would.</summary>
    public void FireAll()
    {
        foreach (var entry in entries.Where(entry => !entry.Disposed).ToList())
        {
            entry.Tick();
        }
    }

    public IDisposable Start(TimeSpan interval, Action tick)
    {
        var entry = new Entry(interval, tick);
        entries.Add(entry);
        return entry;
    }

    private sealed class Entry(TimeSpan interval, Action tick) : IDisposable
    {
        public TimeSpan Interval { get; } = interval;

        public Action Tick { get; } = tick;

        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
