using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Signals;
using Movez.Core.Tests.App;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Signals;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.UI.Settings;

/// <summary>
/// Settings apply to the session already running. Nothing here may cost the user the time they
/// have already sat.
/// </summary>
public sealed class SettingsLiveUpdateTests
{
    private static CoordinatorHarness Harness() => new(WorkingHours.AlwaysOn);

    private static SettingsViewModel ViewModel(CoordinatorHarness harness)
    {
        var coordinator = harness.Coordinator;
        return new SettingsViewModel(
            harness.Settings,
            RoutineTestSupport.Library,
            launchAtLogin: new FakeLaunchAtLogin(),
            onChange: coordinator.SettingsChanged);
    }

    [Fact]
    public void testChangingThePresetMidBoutKeepsTheBoutButRePlansTheBreak()
    {
        var harness = Harness();
        var settings = ViewModel(harness);
        var boutStart = harness.Scheduler.Snapshot.BoutStartedAt;

        harness.Run(20 * 60);
        settings.SetPreset(PresetId.EightyFiveFive);

        Assert.True(harness.Scheduler.Snapshot.BoutStartedAt == boutStart, "the bout is not restarted");
        var due = harness.Scheduler.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue;
        // The break is re-planned from the bout that is already running.
        Assert.Equal(85 * 60, (due - boutStart).TotalSeconds, 2.0);
    }

    [Fact]
    public void testEverySettingLeavesTheBoutWhereItWas()
    {
        var harness = Harness();
        var settings = ViewModel(harness);
        harness.Run(12 * 60);
        var boutStart = harness.Scheduler.Snapshot.BoutStartedAt;

        settings.SetFocus(Focus.MoreHips);
        settings.SetDifficultyCap(3);
        settings.ToggleEquipment(Equipment.Band);
        settings.SetAwayMinutes(6);
        settings.SetSounds(false);
        settings.SetMicroEnabled(false);

        Assert.Equal(boutStart, harness.Scheduler.Snapshot.BoutStartedAt);
    }

    [Fact]
    public void testTheAwayBehaviourReachesTheScheduler()
    {
        var harness = Harness();
        var settings = ViewModel(harness);
        Assert.Equal(
            new List<string> { "Reset timer", "Pause timer" },
            SettingsViewModel.AwayBehaviourOptions.Select(option => option.Label).ToList());
        settings.SetAwayBehaviour(AwayBehaviour.Pause);
        Assert.Equal(AwayBehaviour.Pause, harness.Scheduler.Config.AwayBehaviour);

        harness.Run(10 * 60);
        var due = harness.Scheduler.Snapshot.NextFullDueAt;
        harness.Clock.Advance(4 * 60);
        harness.Coordinator.Inject(new SchedulerEvent.Idle(4 * 60));
        harness.Coordinator.Inject(new SchedulerEvent.Input(0));
        Assert.Equal(AwayBehaviour.Pause, harness.Coordinator.ToastInfo?.Behaviour);
        Assert.Equal(due?.AddSeconds(4 * 60), harness.Scheduler.Snapshot.NextFullDueAt);
    }

    [Fact]
    public void testTheAwayThresholdReachesTheScheduler()
    {
        var harness = Harness();
        var settings = ViewModel(harness);
        Assert.Equal(180, harness.Settings.SchedulerConfig.AwayThresholdSeconds);

        settings.SetAwayMinutes(6);
        harness.Sink.Clear();
        harness.Run(4);

        // Five minutes away is under the new six-minute threshold, so nothing happens.
        harness.Coordinator.Inject(new SchedulerEvent.Idle(5 * 60));
        Assert.True(harness.State.Name == "sitting", "not away yet at the new threshold");

        harness.Coordinator.Inject(new SchedulerEvent.Idle(7 * 60));
        Assert.Equal("away", harness.State.Name);
    }

    [Fact]
    public void testTheDifficultyCapReachesTheNextRoutineTheCoordinatorBuilds()
    {
        var harness = Harness();
        var settings = ViewModel(harness);

        settings.SetDifficultyCap(1);
        var context = harness.Coordinator.RoutineContext(harness.Now, breakIndex: 0);
        Assert.Equal(1, context.DifficultyCap);

        var routine = RoutineTestSupport.Builder.Build(context);
        Assert.True(routine.Blocks.All(block => block.Movement.Difficulty <= 1), string.Join("", routine.MovementIds));
    }

    [Fact]
    public void testAnExcludedMovementNeverReachesABreak()
    {
        var harness = Harness();
        var settings = ViewModel(harness);
        var first = harness.Coordinator.NextBreak(harness.Now);
        var victim = first.MovementIds[0];

        settings.SetExcluded(victim, true);
        harness.Coordinator.InvalidatePreview();

        var rebuilt = harness.Coordinator.NextBreak(harness.Now);
        Assert.DoesNotContain(victim, rebuilt.MovementIds);
    }

    /// <summary>
    /// The aggregator reads the toggles on every poll, so switching one off silences that signal
    /// on the very next sample rather than at the next launch.
    /// </summary>
    [Fact]
    public void testTurningOffTheMicToggleSilencesTheSignalOnTheNextPoll()
    {
        var harness = Harness();
        var settings = ViewModel(harness);

        var mic = new FakeMicSource
        {
            InUse = true,
        };
        var aggregator = new SignalAggregator(
            new FakeIdleSource(),
            mic,
            new FakeCaptureSource(),
            new FakeFullscreenSource(),
            harness.Clock,
            harness.Settings,
            _ => { },
            timers: new ManualRepeatingTimers());

        Assert.True(aggregator.Read(harness.Now).MicrophoneActive);

        settings.SetSuppressMic(false);
        Assert.False(
            aggregator.Read(harness.Now).MicrophoneActive,
            "the mic is still in use; movez has simply stopped caring");
    }

    [Fact]
    public void testAFullscreenExceptionStopsThatAppSuppressingBreaks()
    {
        var harness = Harness();
        var settings = ViewModel(harness);

        var fullscreen = new FakeFullscreenSource
        {
            IsFullscreen = true,
            BundleId = "com.apple.iWork.Keynote",
        };
        var aggregator = new SignalAggregator(
            new FakeIdleSource(),
            new FakeMicSource(),
            new FakeCaptureSource(),
            fullscreen,
            harness.Clock,
            harness.Settings,
            _ => { },
            timers: new ManualRepeatingTimers());

        Assert.True(aggregator.Read(harness.Now).FullscreenActive);

        settings.AddException("com.apple.iWork.Keynote");
        Assert.False(aggregator.Read(harness.Now).FullscreenActive);
    }

    [Fact]
    public void testWorkingHoursEditedInTheSheetReachTheScheduler()
    {
        var harness = Harness();
        var settings = ViewModel(harness);

        settings.BeginEditingHours();
        settings.HoursDraft = WorkingHours.Standard;
        var draft = settings.HoursDraft;
        draft.SetDay(5, draft.Days[5] with { EndMinutes = 13 * 60 });
        settings.HoursDraft = draft;
        settings.ApplyHours();

        Assert.Equal(13 * 60, harness.Settings.WorkingHours.Days[5].EndMinutes);
        Assert.True(
            harness.Coordinator.Scheduler.Config.StableHash == harness.Settings.SchedulerConfig.StableHash,
            "the scheduler is holding the config the settings now describe");
    }
}
