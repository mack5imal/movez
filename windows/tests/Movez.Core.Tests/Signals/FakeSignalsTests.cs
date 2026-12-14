using Movez.Core.Scheduler;
using Movez.Core.Signals;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Signals;

/// <summary>
/// The port of <c>Tests/movezTests/FakeSignalsTests.swift</c>, plus the held-versus-one-shot
/// semantics the debug panel relies on, driven through the aggregator.
/// </summary>
public sealed class FakeSignalsTests
{
    [Fact]
    public void testEveryInjectorProducesItsEvent()
    {
        var now = SchedulerHarness.MondayMorning;
        var none = new SignalOverrides();
        Assert.Equal(new SchedulerEvent.Idle(240), SignalInjector.IdleFour.Event(now, none));
        Assert.Equal(new SchedulerEvent.Idle(420), SignalInjector.IdleSeven.Event(now, none));
        Assert.Equal(new SchedulerEvent.Sleep(), SignalInjector.Sleep.Event(now, none));
        Assert.Equal(new SchedulerEvent.Wake(120), SignalInjector.Wake.Event(now, none));
        Assert.Equal(new SchedulerEvent.Wake(5 * 3600), SignalInjector.WakeFiveHours.Event(now, none));
        Assert.Equal(new SchedulerEvent.Lock(), SignalInjector.Lock.Event(now, none));
        Assert.Equal(new SchedulerEvent.Unlock(15), SignalInjector.Unlock.Event(now, none));
        Assert.Equal(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }), SignalInjector.MicOn.Event(now, none));
        Assert.Equal(new SchedulerEvent.Signals(SignalSnapshot.Quiet), SignalInjector.MicOff.Event(now, none));
        Assert.Equal(new SchedulerEvent.Signals(new SignalSnapshot { ScreenCaptureActive = true }), SignalInjector.CaptureOn.Event(now, none));
        Assert.Equal(new SchedulerEvent.Signals(new SignalSnapshot { FullscreenActive = true }), SignalInjector.FullscreenOn.Event(now, none));
        Assert.Equal(new SchedulerEvent.Wake(4 * 3600), SignalInjector.SimulateFourHourGap.Event(now, none));
        Assert.Null(SignalInjector.FireMicro.Event(now, none));
        Assert.Equal(16, SignalInjectorExtensions.AllCases.Count);
        Assert.DoesNotContain(SignalInjectorExtensions.AllCases, injector => injector.Label().Length == 0);
    }

    [Fact]
    public void testInjectorsDriveTheSchedulerThroughTheCoordinator()
    {
        var harness = new SignalHarness();
        harness.Run(10 * 60);

        harness.Inject(new SchedulerEvent.Idle(200));
        Assert.True(harness.State is SchedulerState.Away, $"idle 200 s should be away, got {harness.State}");
        harness.Inject(new SchedulerEvent.Input(0));

        harness.Inject(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.True(harness.State is SchedulerState.Suppressed, "mic on should suppress");
        harness.Inject(new SchedulerEvent.Signals(SignalSnapshot.Quiet));
        Assert.True(harness.State is SchedulerState.PostBreakGrace, "mic off starts the grace");

        harness.Run(130);
        harness.Inject(new SchedulerEvent.Sleep());
        Assert.True(harness.State is SchedulerState.Away, "sleep should park in away");

        harness.Inject(new SchedulerEvent.Wake(120));
        Assert.True(harness.State is SchedulerState.PostBreakGrace, "wake starts the quiet minute");
    }

    [Fact]
    public void testFakeSourcesHonourTheExceptionList()
    {
        var fullscreen = new FakeFullscreenSource { IsFullscreen = true, BundleId = "com.apple.Keynote" };
        Assert.True(fullscreen.Reading(new HashSet<string>()).IsFullscreen);
        Assert.False(fullscreen.Reading(new HashSet<string> { "com.apple.Keynote" }).IsFullscreen);

        var idle = new FakeIdleSource { Seconds = 12 };
        Assert.Equal(12, idle.IdleSeconds());
    }

    /// <summary>
    /// What the debug panel's holds are for, as the Mac's DebugViewModelTests assert it: an event
    /// sent once is undone by the next poll of the real (here fake, quiet) source, while a held one
    /// survives every poll until its opposite is pressed. (No Swift twin in this file; the panel's
    /// own tests come with the settings surfaces.)
    /// </summary>
    [Fact]
    public void testAOneShotInjectionIsUndoneByTheNextPollAndAHeldOneIsNot()
    {
        var oneShot = new SignalHarness();
        var oneShotAggregator = MakeOverridden(oneShot, new SignalOverrides());
        oneShot.Run(10 * 60);
        oneShot.Inject(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.Equal("suppressed", oneShot.State.Name);
        oneShot.Clock.Advance(SignalAggregator.PollSeconds);
        oneShotAggregator.Poll();
        Assert.False(oneShotAggregator.LastSnapshot.MicrophoneActive);
        Assert.Equal("post_break_grace", oneShot.State.Name);

        var held = new SignalHarness();
        var overrides = new SignalOverrides();
        var heldAggregator = MakeOverridden(held, overrides);
        held.Run(10 * 60);
        Fire(held, overrides, SignalInjector.MicOn);
        Assert.Equal("suppressed", held.State.Name);
        Assert.Equal("mic=on", overrides.Summary);
        for (var poll = 0; poll < 5; poll++)
        {
            held.Clock.Advance(SignalAggregator.PollSeconds);
            heldAggregator.Poll();
        }
        Assert.True(heldAggregator.LastSnapshot.MicrophoneActive);
        Assert.Equal("suppressed", held.State.Name);
        Assert.DoesNotContain(held.Scheduler.Snapshot.Transitions.Transitions, transition => transition.To.Name == "post_break_grace");

        Fire(held, overrides, SignalInjector.MicOff);
        Assert.Null(overrides.MicInUse);
        Assert.Equal("none", overrides.Summary);
        Assert.Equal("post_break_grace", held.State.Name);
        held.Clock.Advance(SignalAggregator.PollSeconds);
        heldAggregator.Poll();
        Assert.False(heldAggregator.LastSnapshot.MicrophoneActive);
    }

    /// <summary>An aggregator over quiet fakes, each with the overrides in front of it.</summary>
    private static SignalAggregator MakeOverridden(SignalHarness harness, SignalOverrides overrides) =>
        new(
            new OverridingIdleSource(new FakeIdleSource(), overrides),
            new OverridingMicSource(new FakeMicSource(), overrides),
            new OverridingCaptureSource(new FakeCaptureSource(), overrides),
            new OverridingFullscreenSource(new FakeFullscreenSource(), overrides),
            harness.Clock,
            harness.Settings,
            harness.Inject,
            overrides,
            new ManualRepeatingTimers());

    /// <summary>What the debug panel's button does: hold first, then send the event built from every hold.</summary>
    private static void Fire(SignalHarness harness, SignalOverrides overrides, SignalInjector injector)
    {
        injector.Hold()?.Apply(overrides);
        if (injector.Event(harness.Now, overrides) is { } schedulerEvent)
        {
            harness.Inject(schedulerEvent);
        }
    }
}
