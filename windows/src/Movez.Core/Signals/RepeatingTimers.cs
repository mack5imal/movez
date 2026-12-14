namespace Movez.Core.Signals;

/// <summary>
/// Starts repeating timers. The Mac app uses a <c>DispatchSourceTimer</c> on the main queue; the
/// core library cannot name a UI framework, so whatever runs a timer is handed in, and the tests
/// hand in one that never fires on its own, since they poll by hand on a manual clock.
/// </summary>
public interface IRepeatingTimers
{
    /// <summary>Calls <paramref name="tick"/> every <paramref name="interval"/> until the result is disposed.</summary>
    IDisposable Start(TimeSpan interval, Action tick);
}

/// <summary>
/// The default timers: a thread-pool timer whose ticks are posted back to the synchronization
/// context that started it. On the WPF thread that is the dispatcher, so a poll runs on the UI
/// thread exactly as the Mac's runs on the main queue; with no context the tick runs on the pool.
/// </summary>
public sealed class SynchronizationContextTimers : IRepeatingTimers
{
    public static SynchronizationContextTimers Shared { get; } = new();

    public IDisposable Start(TimeSpan interval, Action tick)
    {
        ArgumentNullException.ThrowIfNull(tick);
        var context = SynchronizationContext.Current;
        return new Timer(
            _ =>
            {
                if (context is null)
                {
                    tick();
                }
                else
                {
                    context.Post(__ => tick(), null);
                }
            },
            null,
            interval,
            interval);
    }
}
