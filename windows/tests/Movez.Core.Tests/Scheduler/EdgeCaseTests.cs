using Movez.Core.App;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Routine;
using Movez.Core.Signals;
using Movez.Core.Tests.App;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Signals;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// What the debug panel's injector buttons do (Swift's <c>DebugViewModel.fire</c>): hold the
/// signal, then either re-anchor the micro-break and tick, or send the injector's event. A
/// stand-in until the debug panel's view model is ported with the UI; the panel's own refresh only
/// redraws its rows.
/// </summary>
internal static class DebugFireExtensions
{
    public static void Fire(this AppCoordinator coordinator, SignalInjector injector)
    {
        injector.Hold()?.Apply(coordinator.SignalOverrides);

        if (injector == SignalInjector.FireMicro)
        {
            coordinator.Scheduler.Snapshot.NextMicroDueAt = coordinator.Clock.Now;
            coordinator.Tick();
        }
        else if (injector.Event(coordinator.Clock.Now, coordinator.SignalOverrides) is { } schedulerEvent)
        {
            coordinator.Inject(schedulerEvent);
        }
    }
}

/// <summary>
/// The corners: the ends of the ranges, the ends of the day, and the moments two things happen at
/// once.
/// </summary>
/// <remarks>
/// The menu's "rest of day" is <c>MenuBarViewModel.pause</c>, which is the coordinator's pause with
/// no length, and the debug panel's buttons go through <see cref="DebugFireExtensions.Fire"/>.
/// </remarks>
public sealed class EdgeCaseTests
{
    private static SettingsViewModel SettingsViewModel(CoordinatorHarness harness)
    {
        var coordinator = harness.Coordinator;
        return new SettingsViewModel(
            harness.Settings,
            RoutineTestSupport.Library,
            launchAtLogin: new FakeLaunchAtLogin(),
            onChange: coordinator.SettingsChanged);
    }

    /// <summary>Swift's <c>EdgeCaseTests.date(month:day:hour:minute:)</c>: a local time in 2026.</summary>
    private static DateTimeOffset Date(int month, int day, int hour, int minute = 0) =>
        SchedulerHarness.LocalTime(new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Unspecified));

    // The ends of the custom range

    [Fact]
    public void testTheCustomPresetAtBothEnds()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        var settings = SettingsViewModel(harness);
        settings.SetPreset(PresetId.Custom);

        settings.SetCustomMinutes(15);
        Assert.Equal(15 * 60, harness.Settings.SchedulerConfig.SitSeconds);
        Assert.False(harness.Settings.MicroToggleAvailable, "a fifteen-minute bout needs no micro-break");

        settings.SetCustomMinutes(120);
        Assert.Equal(120 * 60, harness.Settings.SchedulerConfig.SitSeconds);
        Assert.True(harness.Settings.MicroToggleAvailable);
    }

    // Working hours

    [Fact]
    public void testWorkingHoursCannotCrossMidnight()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        var settings = SettingsViewModel(harness);
        var before = harness.Settings.WorkingHours;

        settings.BeginEditingHours();
        settings.HoursDraft = WorkingHours.Standard;
        var draft = settings.HoursDraft;
        draft.SetDay(1, draft.Days[1] with { StartMinutes = 23 * 60 });
        draft.SetDay(1, draft.Days[1] with { EndMinutes = 6 * 60 });
        settings.HoursDraft = draft;
        settings.ApplyHours();

        Assert.Equal("End must be after start (Mon)", settings.HoursError);
        Assert.True(harness.Settings.WorkingHours == before, "nothing is written until it is valid");
    }

    /// <summary>
    /// "Pause for the rest of the day" a minute before the day ends is a one-minute pause, not a
    /// pause that outlives the working day.
    /// </summary>
    [Fact]
    public void testRestOfDayAtOneMinuteToSix()
    {
        var start = Date(month: 9, day: 11, hour: 17, minute: 59);
        var harness = new CoordinatorHarness(workingHours: WorkingHours.Standard, startAt: start);
        harness.Run(4);

        // MenuBarViewModel.pause(.restOfDay) is coordinator.pause(forSeconds: nil) and a row collapse.
        harness.Coordinator.Pause(forSeconds: null);

        var paused = Assert.IsType<SchedulerState.Paused>(harness.State);
        Assert.NotNull(paused.Until);
        var end = paused.Until.Value;
        Assert.True(Math.Abs((end - start).TotalSeconds - 60) <= 1, "it runs to six o'clock and stops");
    }

    /// <summary>
    /// A break that comes due inside the working day fires; one that comes due after it has
    /// closed does not, because by then movez is off hours.
    /// </summary>
    [Fact]
    public void testABreakDueAtTheEndOfTheDayFiresAndOneDueAfterDoesNot()
    {
        var inside = new CoordinatorHarness(workingHours: WorkingHours.Standard, startAt: Date(month: 9, day: 11, hour: 17, minute: 50));
        inside.Run(4);
        inside.Coordinator.MakeDue(inSeconds: 120);
        _ = inside.Run(state => state.Name != "sitting", limit: 300);
        Assert.True(inside.State.Name == "pending_full", "17:52 is still the working day");

        var outside = new CoordinatorHarness(workingHours: WorkingHours.Standard, startAt: Date(month: 9, day: 11, hour: 17, minute: 59));
        outside.Run(4);
        outside.Coordinator.MakeDue(inSeconds: 120);
        outside.Run(180);
        Assert.True(outside.State.Name == "off_hours", "18:01 is not");
    }

    // Interruptions landing on each other

    [Fact]
    public void testSleepDuringAMicroCountInTakesItDownAndGoesAway()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        harness.Coordinator.Fire(SignalInjector.FireMicro);
        Assert.Equal("micro_count_in", harness.State.Name);

        harness.Sink.Clear();
        harness.Coordinator.Fire(SignalInjector.Sleep);

        Assert.Equal("away", harness.State.Name);
        Assert.Contains("hideMicro", harness.Sink.Names);
        Assert.Null(harness.Coordinator.CurrentMicro);
    }

    [Fact]
    public void testMakeDueInFiveWhileAMicroIsRunningKeepsThemApart()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        harness.Coordinator.Fire(SignalInjector.FireMicro);
        Assert.Equal("micro_count_in", harness.State.Name);

        // Make due in only applies while sitting; the micro-break is left to finish.
        harness.Coordinator.MakeDue(inSeconds: 5 * 60);
        Assert.Equal("micro_count_in", harness.State.Name);

        harness.Coordinator.MicroSkip();
        harness.Coordinator.MakeDue(inSeconds: 5 * 60);
        var due = harness.Scheduler.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue;
        Assert.Equal(300, (due - harness.Now).TotalSeconds, tolerance: 2);
        Assert.True(
            harness.Scheduler.Snapshot.NextMicroDueAt is null,
            "a micro-break ten minutes from a full break is not worth having");
    }

    [Fact]
    public void testTheOverlayCountdownNeverGoesBackwardsAcrossAScaleChange()
    {
        var clock = new SystemClock();
        var routine = RoutineTestSupport.Builder.Build(new RoutineContext());
        var viewModel = new OverlayViewModel(routine, clock.Now, clock);

        var first = viewModel.BreakRemaining;
        clock.TimeScale = 60;
        Thread.Sleep(TimeSpan.FromSeconds(0.05));
        var second = viewModel.BreakRemaining;
        Assert.True(second <= first);
        Assert.True(second >= 0);
    }

    // Doing nothing while there is nothing to do

    /// <summary>
    /// The idle CPU story is this: while movez cannot act on what a poll would tell it, it does
    /// not poll.
    /// </summary>
    [Fact]
    public void testNothingIsPolledWhilePausedOrOffHours()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        var aggregator = new SignalAggregator(
            idle: new FakeIdleSource(),
            mic: new FakeMicSource(),
            capture: new FakeCaptureSource(),
            fullscreen: new FakeFullscreenSource(),
            clock: harness.Clock,
            settings: harness.Settings,
            dispatch: _ => { },
            timers: harness.Timers);
        harness.Coordinator.Aggregator = aggregator;
        aggregator.SetPolling(true);
        Assert.True(aggregator.IsRunning);

        harness.Coordinator.Pause(forSeconds: 30 * 60);
        Assert.False(harness.Scheduler.PollingRequired);
        Assert.False(aggregator.IsRunning, "a paused movez samples nothing");

        harness.Coordinator.Resume();
        Assert.True(aggregator.IsRunning, "and starts again when there is something to notice");
    }

    // The weekend

    [Fact]
    public void testASaturdayIsOffHoursAndASessionStartedByHandIsNot()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.Standard, startAt: Date(month: 9, day: 12, hour: 10));
        harness.Run(4);
        Assert.Equal("off_hours", harness.State.Name);
        Assert.False(harness.Scheduler.PollingRequired, "nothing is polled at the weekend");

        harness.Coordinator.StartSession();
        Assert.Equal("sitting", harness.State.Name);
        Assert.True(harness.Scheduler.PollingRequired);
    }

    // Total handling

    /// <summary>
    /// <c>Handle</c> promises that an event a state does not take changes nothing. Starting a
    /// session by hand from a running break is one the menu never offers.
    /// </summary>
    [Fact]
    public void testStartingASessionDuringABreakChangesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull(), limit: 3600);
        harness.Send(new SchedulerEvent.Input(12));
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserStartNow());
        Assert.True(harness.State.IsFullBreak());

        Assert.Empty(harness.Send(new SchedulerEvent.UserStartSession()));
        Assert.True(harness.State.IsFullBreak());
    }

    /// <summary>"I was sitting" after the state has moved on leaves the new state alone.</summary>
    [Fact]
    public void testReversingAnAbsenceAfterTheStateMovedOnChangesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(600);
        harness.Scheduler.Snapshot.CreditRestore = new CreditRestore(
            BoutStartedAt: harness.Start, NextFullDueAt: harness.Now, NextMicroDueAt: null, MicroAnchorAt: null,
            LastCompletedBreakAt: null, DoneToday: 0, LongestBoutSeconds: 0, ExpiresAt: harness.Now.AddSeconds(15));
        harness.Run(state => state.IsPendingFull(), limit: 3600);
        if (harness.Scheduler.Snapshot.CreditRestore is { } restore)
        {
            harness.Scheduler.Snapshot.CreditRestore = restore with { ExpiresAt = harness.Now.AddSeconds(15) };
        }
        harness.Send(new SchedulerEvent.Input(12));
        Assert.True(harness.State.IsHeadsUp());

        Assert.Empty(harness.Send(new SchedulerEvent.ToastReverse(ToastReversal.WasSitting)));
        Assert.True(harness.State.IsHeadsUp());
    }
}
