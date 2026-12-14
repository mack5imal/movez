using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Signals;
using Movez.Core.Tests.App;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Settings;
using Movez.Core.Tests.Signals;
using Movez.Core.UI.MenuBar;
using Movez.Core.UI.Settings;
using SettingsStore = Movez.Core.Settings.SettingsStore;

namespace Movez.Core.Tests.UI.Settings;

public sealed class DebugViewModelTests
{
    private static CoordinatorHarness Harness() => new(WorkingHours.AlwaysOn);

    private static DebugViewModel Debug(CoordinatorHarness harness) => new(harness.Coordinator);

    /// <summary>The reasons in the transition log, oldest first.</summary>
    private static List<string> Reasons(CoordinatorHarness harness) =>
        harness.Scheduler.Snapshot.Transitions.Transitions.Select(transition => transition.Reason).ToList();

    private static List<string> States(CoordinatorHarness harness) =>
        harness.Scheduler.Snapshot.Transitions.Transitions.Select(transition => transition.To.Name).ToList();

    // Time scale

    [Fact]
    public void testTheTimeScaleReachesTheClockAndThePollingInterval()
    {
        var harness = Harness();
        var aggregator = new SignalAggregator(
            new FakeIdleSource(),
            new FakeMicSource(),
            new FakeCaptureSource(),
            new FakeFullscreenSource(),
            harness.Clock,
            harness.Settings,
            _ => { },
            timers: new ManualRepeatingTimers());
        harness.Coordinator.Aggregator = aggregator;
        Assert.Equal(2, aggregator.PollInterval, 0.001);

        Debug(harness).SetTimeScale(60);

        Assert.Equal(60, harness.Settings.DebugTimeScale);
        // 2 / 60 s is below the floor, so the floor is what it polls at.
        Assert.Equal(SignalAggregator.MinimumPollSeconds, aggregator.PollInterval, 0.001);
    }

    /// <summary>
    /// The one test that has to run in real time: sixty times means the countdown visibly moves
    /// while you watch it.
    /// </summary>
    [Fact]
    public void testSixtyTimesMovesTheCountdownWithinASecondOfRealTime()
    {
        var clock = new SystemClock();
        var suite = ScratchSettings.Make();
        var settings = new SettingsStore(suite)
        {
            WorkingHours = WorkingHours.AlwaysOn,
        };
        var coordinator = new AppCoordinator(
            RoutineTestSupport.Library,
            settings,
            new HistoryStore(),
            clock,
            sink: new RecordingEffectSink(),
            timers: new ManualRepeatingTimers());
        var menu = new MenuBarViewModel(coordinator);
        var before = menu.State.MinutesRemaining;
        Assert.Equal(55, before);

        new DebugViewModel(coordinator).SetTimeScale(60);
        Assert.Equal(60, clock.TimeScale);

        Thread.Sleep(TimeSpan.FromSeconds(1.2));
        coordinator.Tick();
        menu.Refresh();

        Assert.True(
            menu.State.MinutesRemaining <= before - 1,
            "1.2 real seconds is over a scaled minute");
    }

    // Injectors

    [Fact]
    public void testSevenMinutesIdleGoesAwayAndResetsOnTheNextKeystroke()
    {
        var harness = Harness();
        Debug(harness).Fire(SignalInjector.IdleSeven);
        Assert.Equal("away", harness.State.Name);

        harness.Coordinator.Inject(new SchedulerEvent.Input(0));
        Assert.Equal("sitting", harness.State.Name);
        Assert.True(
            Reasons(harness).Any(reason => reason.Contains("countdowns reset", StringComparison.Ordinal)),
            string.Join(" | ", Reasons(harness)));
        Assert.Equal(AwayBehaviour.Reset, harness.Coordinator.ToastInfo?.Behaviour);
    }

    /// <summary>Four minutes and seven are the same kind of absence now: past the threshold is past it.</summary>
    [Fact]
    public void testFourMinutesIdleIsTheSameAsSeven()
    {
        var harness = Harness();
        Debug(harness).Fire(SignalInjector.IdleFour);
        harness.Coordinator.Inject(new SchedulerEvent.Input(0));
        Assert.Equal(AwayBehaviour.Reset, harness.Coordinator.ToastInfo?.Behaviour);
        Assert.Equal(240, harness.Coordinator.ToastInfo?.AwaySeconds);
    }

    [Fact]
    public void testMicOnSuppressesAndMicOffOpensTheGrace()
    {
        var harness = Harness();
        var debug = Debug(harness);

        debug.Fire(SignalInjector.MicOn);
        Assert.Equal("suppressed", harness.State.Name);
        Assert.True(harness.Coordinator.SignalOverrides.MicInUse == true, "held on until it is switched off");

        debug.Fire(SignalInjector.MicOff);
        Assert.Equal("post_break_grace", harness.State.Name);
        Assert.Null(harness.Coordinator.SignalOverrides.MicInUse);
        Assert.Equal("none", harness.Coordinator.SignalOverrides.Summary);
    }

    [Fact]
    public void testAHeldSignalSurvivesThePollThatFollowsIt()
    {
        var harness = Harness();
        var overrides = harness.Coordinator.SignalOverrides;
        var aggregator = new SignalAggregator(
            new FakeIdleSource(),
            new OverridingMicSource(new FakeMicSource(), overrides),
            new FakeCaptureSource(),
            new FakeFullscreenSource(),
            harness.Clock,
            harness.Settings,
            _ => { },
            timers: new ManualRepeatingTimers());

        Debug(harness).Fire(SignalInjector.MicOn);
        Assert.True(
            aggregator.Read(harness.Now).MicrophoneActive,
            "an injected signal that a poll undoes proves nothing");
    }

    /// <summary>
    /// The real poll runs the mic through the minute's sustain, which <c>read</c> skips. Before the
    /// aggregator knew about holds, the poll after "Mic on" reported the mic off and ended the
    /// suppression into a grace that no real call produces.
    /// </summary>
    [Fact]
    public void testAHeldMicKeepsSuppressingThroughThePollsThatFollowIt()
    {
        var harness = Harness();
        var overrides = harness.Coordinator.SignalOverrides;
        var aggregator = new SignalAggregator(
            new FakeIdleSource(),
            new OverridingMicSource(new FakeMicSource(), overrides),
            new FakeCaptureSource(),
            new FakeFullscreenSource(),
            harness.Clock,
            harness.Settings,
            schedulerEvent => harness.Coordinator.Inject(schedulerEvent),
            overrides: overrides,
            timers: new ManualRepeatingTimers());

        Debug(harness).Fire(SignalInjector.MicOn);
        Assert.Equal("suppressed", harness.State.Name);
        for (var poll = 0; poll < 2; poll++)
        {
            harness.Clock.Advance(SignalAggregator.PollSeconds);
            aggregator.Poll();
        }
        Assert.True(harness.State.Name == "suppressed", string.Join(" > ", States(harness)));
        Assert.False(States(harness).Contains("post_break_grace"), "a held mic never opens the grace");
    }

    /// <summary>"Mic off" used to send a quiet snapshot, which cleared a capture still held on.</summary>
    [Fact]
    public void testSwitchingOneSignalOffLeavesAnotherHeldOneSuppressing()
    {
        var harness = Harness();
        var debug = Debug(harness);
        debug.Fire(SignalInjector.CaptureOn);
        debug.Fire(SignalInjector.MicOn);
        debug.Fire(SignalInjector.MicOff);
        Assert.True(harness.State.Name == "suppressed", "capture is still on");

        debug.Fire(SignalInjector.CaptureOff);
        Assert.Equal("post_break_grace", harness.State.Name);
    }

    [Fact]
    public void testSleepTakesEverySurfaceDownAndGoesAway()
    {
        var harness = Harness();
        harness.Sink.Clear();

        Debug(harness).Fire(SignalInjector.Sleep);

        Assert.Equal("away", harness.State.Name);
        Assert.True(harness.Sink.Names.Contains("hideHeadsUp"), string.Join(",", harness.Sink.Names));
        Assert.Contains("hideMicro", harness.Sink.Names);
    }

    [Fact]
    public void testCaptureAndFullscreenSuppressTheSameWay()
    {
        foreach (var injector in new List<SignalInjector> { SignalInjector.CaptureOn, SignalInjector.FullscreenOn })
        {
            var harness = Harness();
            Debug(harness).Fire(injector);
            Assert.True(harness.State.Name == "suppressed", injector.Label());
        }
    }

    [Fact]
    public void testFireFullBreakSkipsStraightPastTheHeadsUp()
    {
        var harness = Harness();
        Debug(harness).Fire(SignalInjector.FireFullBreak);
        Assert.Equal("full_break", harness.State.Name);
        Assert.DoesNotContain("heads_up", States(harness));
    }

    [Fact]
    public void testFireMicroStartsTheCountIn()
    {
        var harness = Harness();
        Debug(harness).Fire(SignalInjector.FireMicro);
        Assert.Equal("micro_count_in", harness.State.Name);
        Assert.NotNull(harness.Coordinator.CurrentMicro);
    }

    [Fact]
    public void testAFourHourGapIsStandby()
    {
        var harness = Harness();
        harness.Coordinator.Scheduler.Snapshot.SkipsToday = 1;
        Debug(harness).Fire(SignalInjector.SimulateFourHourGap);
        Assert.True(harness.State.Name == "post_break_grace", "a wake is quiet for a minute first");

        harness.Run(90);
        Assert.True(
            Reasons(harness).Any(reason => reason.Contains("standby", StringComparison.Ordinal)),
            string.Join(" | ", Reasons(harness)));
        Assert.True(harness.Scheduler.Snapshot.SkipsToday == 1, "the day's counters are the day's, not the session's");
    }

    // The inspector

    [Fact]
    public void testTheInspectorNamesEveryFieldItShows()
    {
        var harness = Harness();
        var debug = Debug(harness);
        debug.Fire(SignalInjector.MicOn);
        var text = debug.State.InspectorText;
        foreach (var label in DebugViewModel.Field.All)
        {
            Assert.True(text.Contains(label, StringComparison.Ordinal), $"missing {label}");
        }
        Assert.Contains(DebugState.TransitionsHeading, text, StringComparison.Ordinal);
    }

    [Fact]
    public void testTheInspectorReadsNewestFirstAndStopsAtTwenty()
    {
        var harness = Harness();
        var debug = Debug(harness);

        // Twelve full cycles is well past the log's twenty entries.
        for (var cycle = 0; cycle < 12; cycle++)
        {
            debug.Fire(SignalInjector.MicOn);
            debug.Fire(SignalInjector.MicOff);
            harness.Run(130);
        }
        // The view model refreshes off the coordinator asynchronously; ticks driven by hand need
        // to be picked up by hand.
        debug.Refresh();

        Assert.Equal(TransitionLog.Capacity, debug.State.Transitions.Count);
        var transitions = harness.Scheduler.Snapshot.Transitions.Transitions;
        var newest = transitions.Count == 0 ? null : transitions[^1];
        Assert.Equal(newest?.Line(), debug.State.Transitions.Count == 0 ? null : debug.State.Transitions[0]);
    }

    [Fact]
    public void testTheInspectorReportsWhatTheSchedulerIsHolding()
    {
        var harness = Harness();
        var debug = Debug(harness);
        debug.Fire(SignalInjector.MicOn);

        var rows = debug.State.Rows.ToDictionary(row => row.Label, row => row.Value, StringComparer.Ordinal);
        Assert.Equal("suppressed", rows.GetValueOrDefault(DebugViewModel.Field.State));
        Assert.Equal("mic=on", rows.GetValueOrDefault(DebugViewModel.Field.Overrides));
        Assert.Equal("on", rows.GetValueOrDefault(DebugViewModel.Field.Polling));
        Assert.Equal("2", rows.GetValueOrDefault(DebugViewModel.Field.SnoozesLeft));
        Assert.True(rows.GetValueOrDefault(DebugViewModel.Field.NextFullDueAt)?.Contains("in 55 min", StringComparison.Ordinal) ?? false);
    }

    /// <summary>
    /// Writes the evidence the phase asks for: the inspector after three injectors. The Mac writes
    /// it into the repository's <c>build/</c>; this writes it into a folder of the test's own under
    /// the temporary directory, so a run never touches anything of the user's.
    /// </summary>
    [Fact]
    public void testWritesAnInspectorSample()
    {
        var harness = Harness();
        var debug = Debug(harness);

        debug.Fire(SignalInjector.MicOn);
        debug.Fire(SignalInjector.MicOff);
        debug.Fire(SignalInjector.FireFullBreak);

        var folder = Path.Combine(Path.GetTempPath(), "movez-tests");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "inspector-sample.txt"), debug.State.InspectorText);

        Assert.Contains("suppressed", debug.State.InspectorText, StringComparison.Ordinal);
    }

    // The disclosure

    [Fact]
    public void testTheDisclosureIsClosedByDefaultAndRemembersBeingOpened()
    {
        var suite = ScratchSettings.Make();

        var first = new SettingsStore(suite);
        Assert.False(first.DebugExpanded, "debug tools are not what the window is for");
        first.DebugExpanded = true;

        var reloaded = new SettingsStore(suite);
        Assert.True(reloaded.DebugExpanded);
    }

    [Fact]
    public void testTheSectionOffersThreeSpeedsAndEveryInjector()
    {
        Assert.Equal(new List<double> { 1, 10, 60 }, DebugState.TimeScales);
        Assert.Equal(
            new List<string> { "1×", "10×", "60×" },
            DebugState.TimeScaleOptions.Select(option => option.Label).ToList());
        Assert.Equal(
            new List<string> { "Fire full break now", "Fire micro now", "Simulate 4 h gap" },
            DebugState.SchedulerActions.Select(injector => injector.Label()).ToList());
        Assert.Equal(SignalInjectorExtensions.AllCases.Count - 3, DebugState.SignalInjectors.Count);
        Assert.Contains(SignalInjector.IdleSeven, DebugState.SignalInjectors);
    }
}
