using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Signals;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Signals;

/// <summary>
/// The part of the Mac's <c>CoordinatorHarness</c> that the signal tests lean on: a scheduler on
/// the manual clock, isolated settings, and the coordinator's rule that the aggregator runs exactly
/// while the scheduler requires polling.
/// </summary>
/// <remarks>
/// The coordinator is ported in a later phase. What these tests assert of it is only how events
/// reach the scheduler and when the aggregator is started and stopped, so this stands in for it
/// with the same two rules <c>AppCoordinator.deliver</c> applies: a <c>pollingChanged</c> effect
/// sets the polling, and so does any change in <c>pollingRequired</c> that came without one.
/// </remarks>
public sealed class SignalHarness
{
    private readonly SchedulerHarness harness;
    private bool pollingActive;

    /// <summary>Working hours default to the standard day, as the Mac's coordinator harness does.</summary>
    public SignalHarness(WorkingHours? workingHours = null, DateTimeOffset? startAt = null)
    {
        Settings = new SettingsStore(new InMemorySettingsBackend());
        var hours = workingHours ?? WorkingHours.Standard;
        Settings.WorkingHours = hours;
        harness = new SchedulerHarness(Settings.SchedulerConfig, hours, startAt);
        pollingActive = harness.Scheduler.PollingRequired;
    }

    public SettingsStore Settings { get; }

    public ManualClock Clock => harness.Clock;

    public Movez.Core.Scheduler.Scheduler Scheduler => harness.Scheduler;

    public SchedulerState State => harness.State;

    public DateTimeOffset Now => harness.Now;

    /// <summary>The coordinator's aggregator, which it starts and stops with the scheduler.</summary>
    public SignalAggregator? Aggregator { get; set; }

    /// <summary>Sends any event straight through, the path the debug injectors use.</summary>
    public void Inject(SchedulerEvent schedulerEvent)
    {
        var effects = harness.Send(schedulerEvent);
        var pollingChanged = false;
        foreach (var effect in effects)
        {
            if (effect is SchedulerEffect.PollingChanged polling)
            {
                Aggregator?.SetPolling(polling.Enabled);
                pollingChanged = true;
            }
        }
        if (Scheduler.PollingRequired != pollingActive && !pollingChanged)
        {
            Aggregator?.SetPolling(Scheduler.PollingRequired);
        }
        pollingActive = Scheduler.PollingRequired;
    }

    /// <summary>One pass of the clock.</summary>
    public void Tick() => Inject(new SchedulerEvent.Tick());

    public void Pause(int? forSeconds) => Inject(new SchedulerEvent.UserPause(forSeconds));

    /// <summary>Advances in 2 s ticks.</summary>
    public void Run(double seconds)
    {
        double elapsed = 0;
        while (elapsed < seconds)
        {
            Clock.Advance(2);
            elapsed += 2;
            Tick();
        }
    }
}
