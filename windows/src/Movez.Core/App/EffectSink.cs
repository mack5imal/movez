using Movez.Core.Scheduler;

namespace Movez.Core.App;

/// <summary>Where scheduler effects go once the coordinator has done its own bookkeeping.</summary>
/// <remarks>
/// The UI layers register as sinks (the overlay controller, the panel controller, the tray and the
/// chime player), so the coordinator never reaches into the window system itself.
/// </remarks>
public interface IEffectSink
{
    void Apply(SchedulerEffect effect, AppCoordinator coordinator);
}

/// <summary>The sink used before any UI exists, and by the headless command-line modes.</summary>
public sealed class NoopEffectSink : IEffectSink
{
    public void Apply(SchedulerEffect effect, AppCoordinator coordinator)
    {
    }
}

/// <summary>Fans one effect out to several sinks, in registration order.</summary>
public sealed class CompositeEffectSink(IReadOnlyList<IEffectSink> sinks) : IEffectSink
{
    public void Apply(SchedulerEffect effect, AppCoordinator coordinator)
    {
        foreach (var sink in sinks)
        {
            sink.Apply(effect, coordinator);
        }
    }
}

/// <summary>The sink the tests assert against.</summary>
public sealed class RecordingEffectSink : IEffectSink
{
    private readonly List<SchedulerEffect> effects = [];

    public IReadOnlyList<SchedulerEffect> Effects => effects;

    public IReadOnlyList<string> Names => effects.Select(effect => effect.Name).ToList();

    public void Apply(SchedulerEffect effect, AppCoordinator coordinator) => effects.Add(effect);

    /// <summary>
    /// The order the named effects arrived in, ignoring everything else, which is how the
    /// interesting assertions read, since persist and menuRefresh interleave everywhere.
    /// </summary>
    public IReadOnlyList<string> Order(IReadOnlySet<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return effects.Select(effect => effect.Name).Where(names.Contains).ToList();
    }

    public void Clear() => effects.Clear();
}
