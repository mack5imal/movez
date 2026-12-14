using Movez.Core.Scheduler;
using Movez.Core.Signals;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Signals;

/// <summary>
/// The port of <c>Tests/movezTests/SignalAggregatorTests.swift</c>. The Mac suite drives the
/// aggregator through its coordinator harness; until the coordinator is ported,
/// <see cref="SignalHarness"/> stands in for it (see there for what it keeps).
/// </summary>
public sealed class SignalAggregatorTests
{
    private sealed record Fakes(
        SignalAggregator Aggregator,
        FakeIdleSource Idle,
        FakeMicSource Mic,
        FakeCaptureSource Capture,
        FakeFullscreenSource Fullscreen,
        ManualRepeatingTimers Timers);

    private static Fakes MakeAggregator(SignalHarness harness)
    {
        var idle = new FakeIdleSource();
        var mic = new FakeMicSource();
        var capture = new FakeCaptureSource();
        var fullscreen = new FakeFullscreenSource();
        var timers = new ManualRepeatingTimers();
        var aggregator = new SignalAggregator(
            idle,
            mic,
            capture,
            fullscreen,
            harness.Clock,
            harness.Settings,
            harness.Inject,
            timers: timers);
        return new Fakes(aggregator, idle, mic, capture, fullscreen, timers);
    }

    /// <summary>
    /// Polls by hand on the manual clock, the way the timer would while it runs. Whether it runs at
    /// all is the coordinator's job, asserted through <c>IsRunning</c> below, not skipped here.
    /// </summary>
    private static void Poll(SignalAggregator aggregator, SignalHarness harness, double seconds)
    {
        double elapsed = 0;
        while (elapsed < seconds)
        {
            harness.Clock.Advance(SignalAggregator.PollSeconds);
            elapsed += SignalAggregator.PollSeconds;
            aggregator.Poll();
        }
    }

    private static List<Transition> TickGapTransitions(SignalHarness harness) =>
        harness.Scheduler.Snapshot.Transitions.Transitions.Where(transition => transition.Reason.Contains("tick gap", StringComparison.Ordinal)).ToList();

    /// <summary>
    /// At 1x the timer polls every two seconds. The cadence is a property of the timer, so it is
    /// checked there rather than by counting a loop the test itself runs.
    /// </summary>
    [Fact]
    public void testPollsEveryTwoSecondsWhileSitting()
    {
        var harness = new SignalHarness(WorkingHours.AlwaysOn);
        var fakes = MakeAggregator(harness);
        var aggregator = fakes.Aggregator;
        harness.Aggregator = aggregator;
        aggregator.SetPolling(true);
        Assert.True(aggregator.IsRunning);
        Assert.Equal(SignalAggregator.PollSeconds, aggregator.PollInterval);
        Assert.Equal(2, SignalAggregator.PollSeconds);
        Assert.Equal<TimeSpan>([TimeSpan.FromSeconds(2)], fakes.Timers.Started);
    }

    /// <summary>
    /// What keeps movez from sampling anything while paused or off hours is the coordinator
    /// stopping the aggregator, so that is what is asserted: the timer stops when the working day
    /// closes and starts again when the next one opens.
    /// </summary>
    [Fact]
    public void testNoPollsWhilePausedOrOffHours()
    {
        var paused = new SignalHarness(WorkingHours.AlwaysOn);
        var pausedAggregator = MakeAggregator(paused).Aggregator;
        paused.Aggregator = pausedAggregator;
        pausedAggregator.SetPolling(true);
        paused.Pause(2 * 3600);
        Assert.False(paused.Scheduler.PollingRequired);
        Assert.False(pausedAggregator.IsRunning, "a paused movez samples nothing");

        var closing = SchedulerHarness.MondayMorning.AddMinutes(9 * 60 - 2);
        var evening = new SignalHarness(startAt: closing);
        var eveningAggregator = MakeAggregator(evening).Aggregator;
        evening.Aggregator = eveningAggregator;
        eveningAggregator.SetPolling(true);
        evening.Run(4);
        Assert.True(eveningAggregator.IsRunning, "17:58 on a Monday is working hours");

        evening.Run(4 * 60);
        Assert.Equal(new SchedulerState.OffHours(), evening.State);
        Assert.False(eveningAggregator.IsRunning, "the working day closing stops the polling");

        evening.Run(15 * 3600);
        Assert.NotEqual(new SchedulerState.OffHours(), evening.State);
        Assert.True(eveningAggregator.IsRunning, "and the polling starts again with it");
    }

    /// <summary>
    /// The Windows half of the test above, with a counting source: a timer that fires while
    /// paused or off hours has been stopped, so the sources are never read. (No Swift twin; the
    /// Mac's timer cancellation is the operating system's to guarantee.)
    /// </summary>
    [Fact]
    public void testAStoppedAggregatorReadsNothingWhenItsTimerFires()
    {
        var paused = new SignalHarness(WorkingHours.AlwaysOn);
        var pausedFakes = MakeAggregator(paused);
        paused.Aggregator = pausedFakes.Aggregator;
        pausedFakes.Aggregator.SetPolling(true);
        pausedFakes.Timers.FireAll();
        Assert.Equal(1, pausedFakes.Idle.Reads);
        paused.Pause(2 * 3600);
        for (var tick = 0; tick < 10; tick++)
        {
            pausedFakes.Timers.FireAll();
        }
        Assert.Equal(1, pausedFakes.Idle.Reads);
        Assert.Equal(1, pausedFakes.Aggregator.PollCount);

        var evening = new SignalHarness(startAt: SchedulerHarness.MondayMorning.AddMinutes(9 * 60 - 2));
        var eveningFakes = MakeAggregator(evening);
        evening.Aggregator = eveningFakes.Aggregator;
        eveningFakes.Aggregator.SetPolling(true);
        evening.Run(4 * 60);
        Assert.Equal(new SchedulerState.OffHours(), evening.State);
        for (var tick = 0; tick < 10; tick++)
        {
            eveningFakes.Timers.FireAll();
        }
        Assert.Equal(0, eveningFakes.Idle.Reads);
        Assert.Equal(0, eveningFakes.Aggregator.PollCount);
    }

    [Fact]
    public void testSettingsVetoEachSignal()
    {
        var harness = new SignalHarness();
        var fakes = MakeAggregator(harness);
        var (aggregator, idle, mic, capture, fullscreen) = (fakes.Aggregator, fakes.Idle, fakes.Mic, fakes.Capture, fakes.Fullscreen);
        idle.Seconds = 42;
        mic.InUse = true;
        capture.Captured = true;
        fullscreen.IsFullscreen = true;
        fullscreen.BundleId = "com.apple.Keynote";

        var snapshot = aggregator.Read(harness.Now);
        Assert.Equal(42, snapshot.IdleSeconds);
        Assert.True(snapshot.Suppressing);

        harness.Settings.SuppressMic = false;
        harness.Settings.SuppressCapture = false;
        harness.Settings.SuppressFullscreen = false;
        snapshot = aggregator.Read(harness.Now);
        Assert.False(snapshot.Suppressing, "a signal the user turned off never suppresses");

        harness.Settings.SuppressFullscreen = true;
        harness.Settings.FullscreenExceptions = ["com.apple.Keynote"];
        Assert.False(aggregator.Read(harness.Now).FullscreenActive, "an excepted app never suppresses");
    }

    /// <summary>
    /// One poll that sees a call must suppress before its own input reading can raise a heads-up,
    /// or the heads-up chimes into the call for the moment it is on screen.
    /// </summary>
    [Fact]
    public void testAPollReportsItsSignalsBeforeItsInput()
    {
        var harness = new SignalHarness();
        var events = new List<SchedulerEvent>();
        var aggregator = new SignalAggregator(
            new FakeIdleSource(), new FakeMicSource(), new FakeCaptureSource(),
            new FakeFullscreenSource(), harness.Clock, harness.Settings,
            events.Add,
            timers: new ManualRepeatingTimers());
        aggregator.Poll();
        var order = events.Select(schedulerEvent => schedulerEvent switch
        {
            SchedulerEvent.Signals => "signals",
            SchedulerEvent.Input => "input",
            SchedulerEvent.Idle => "idle",
            _ => "other",
        }).ToList();
        Assert.Equal<string>(["signals", "input", "idle"], order);
    }

    [Fact]
    public void testATwelveSecondGapSynthesisesAWake()
    {
        var harness = new SignalHarness();
        var aggregator = MakeAggregator(harness).Aggregator;
        aggregator.Poll();

        harness.Clock.Advance(12);
        aggregator.Poll();

        // The gap is logged twice: the sleep nobody reported, then the return into the quiet minute.
        var gapEvents = TickGapTransitions(harness).Where(transition => transition.To.Name == "post_break_grace").ToList();
        Assert.True(gapEvents.Count == 1, "a long gap between polls is treated as one wake");
        Assert.Contains("12", gapEvents[0].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void testARealWakeStopsTheSynthesisedOne()
    {
        var harness = new SignalHarness();
        var aggregator = MakeAggregator(harness).Aggregator;
        aggregator.Poll();

        harness.Clock.Advance(12);
        aggregator.NoteRealWake(harness.Now);
        aggregator.Poll();

        Assert.True(TickGapTransitions(harness).Count == 0, "the real notification already covered it");
    }

    /// <summary>
    /// At 60x the timer is floored at a quarter of a real second, which is fifteen scaled seconds
    /// between polls. Judged against the scaled clock, every one of those polls was a synthesised
    /// wake, the quiet minute restarted on each, and no break ever fired.
    /// </summary>
    [Fact]
    public void testSixtyTimesPollsAtTheFloorAreNotWakes()
    {
        var harness = new SignalHarness(WorkingHours.AlwaysOn);
        harness.Settings.DebugTimeScale = 60;
        var aggregator = MakeAggregator(harness).Aggregator;
        var scaledGap = SignalAggregator.MinimumPollSeconds * 60;
        Assert.True(scaledGap > SignalAggregator.TickGapThresholdSeconds, "the case this test exists for");

        aggregator.Poll();
        for (var i = 0; i < 480; i++)
        {
            harness.Clock.Advance(scaledGap);
            aggregator.Poll();
            harness.Tick();
        }

        var gapEvents = TickGapTransitions(harness);
        Assert.True(gapEvents.Count == 0, string.Join(" | ", gapEvents.Select(transition => transition.Reason)));
        Assert.True(
            harness.Scheduler.Snapshot.Transitions.Transitions.Any(transition => transition.To.Name == "pending_full"),
            "two scaled hours of polling reach the full break");
    }

    /// <summary>The threshold is real time at any scale, so a real ten-second suspension is still a wake.</summary>
    [Fact]
    public void testSixtyTimesStillSeesARealSleep()
    {
        var harness = new SignalHarness(WorkingHours.AlwaysOn);
        harness.Settings.DebugTimeScale = 60;
        var aggregator = MakeAggregator(harness).Aggregator;
        aggregator.Poll();

        harness.Clock.Advance(12 * 60);
        aggregator.Poll();

        Assert.False(TickGapTransitions(harness).Count == 0, "twelve real seconds without a poll is a sleep at any scale");
    }

    // The microphone has to hold

    /// <summary>
    /// Dictation holds the mic for a few seconds at a time, and every one of those bursts used to
    /// defer breaks for the burst plus a two-minute grace.
    /// </summary>
    [Fact]
    public void testAShortMicrophoneBurstNeverSuppresses()
    {
        var harness = new SignalHarness();
        var fakes = MakeAggregator(harness);

        fakes.Mic.InUse = true;
        Poll(fakes.Aggregator, harness, 30);
        Assert.False(fakes.Aggregator.LastSnapshot.MicrophoneActive, "half a minute is a sentence, not a call");
        Assert.Equal("sitting", harness.State.Name);

        fakes.Mic.InUse = false;
        Poll(fakes.Aggregator, harness, 4);
        Assert.Equal("sitting", harness.State.Name);
    }

    [Fact]
    public void testAMicrophoneHeldForAMinuteSuppresses()
    {
        var harness = new SignalHarness();
        var fakes = MakeAggregator(harness);

        fakes.Mic.InUse = true;
        Poll(fakes.Aggregator, harness, SignalAggregator.MicSustainSeconds + 2);
        Assert.True(fakes.Aggregator.LastSnapshot.MicrophoneActive);
        Assert.Equal("suppressed", harness.State.Name);
    }

    /// <summary>Two bursts either side of a quiet poll are two bursts, not one long call.</summary>
    [Fact]
    public void testTheMinuteStartsAgainWheneverTheMicrophoneDropsOut()
    {
        var harness = new SignalHarness();
        var fakes = MakeAggregator(harness);

        fakes.Mic.InUse = true;
        Poll(fakes.Aggregator, harness, 40);
        fakes.Mic.InUse = false;
        Poll(fakes.Aggregator, harness, 2);
        fakes.Mic.InUse = true;
        Poll(fakes.Aggregator, harness, 40);

        Assert.False(fakes.Aggregator.LastSnapshot.MicrophoneActive, "eighty seconds, but never sixty in a row");
        Assert.Equal("sitting", harness.State.Name);
    }

    [Fact]
    public void testAScreenShareStillSuppressesOnTheFirstReading()
    {
        var harness = new SignalHarness();
        var fakes = MakeAggregator(harness);

        fakes.Capture.Captured = true;
        Poll(fakes.Aggregator, harness, 2);
        Assert.Equal("suppressed", harness.State.Name);
    }

    [Fact]
    public void testPollingFollowsTheSchedulersRequirement()
    {
        var harness = new SignalHarness();
        var aggregator = MakeAggregator(harness).Aggregator;
        aggregator.SetPolling(true);
        Assert.True(aggregator.IsRunning);
        aggregator.SetPolling(false);
        Assert.False(aggregator.IsRunning);
        aggregator.Stop();
    }
}
