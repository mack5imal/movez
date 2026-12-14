using Movez.Core.Scheduler;
using Movez.Core.Tests.App;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Tests.UI.MenuBar;

/// <summary>
/// The dropdown's rows in each state, and what each one does when it is pressed. A row is shown
/// only where the scheduler acts on it: a row that does nothing when clicked, with no feedback, is
/// worse than no row (UI-4, UI-5).
/// </summary>
public sealed class MenuBarRowsTests
{
    private static CoordinatorHarness Harness() => new(workingHours: WorkingHours.AlwaysOn);

    private static MenuBarViewModel ViewModel(CoordinatorHarness harness) => new(harness.Coordinator);

    /// <summary>Brings the next micro-break due now, the way the debug button does.</summary>
    private static void StartMicro(CoordinatorHarness harness)
    {
        harness.Coordinator.Scheduler.Snapshot.NextMicroDueAt = harness.Now;
        harness.Coordinator.Tick();
    }

    private static void ReachHeadsUp(CoordinatorHarness harness) =>
        Assert.True(harness.Run(state => state is SchedulerState.HeadsUp));

    // Sitting

    [Fact]
    public void testPlainSittingOffersTheBreakTheMakeDueStepsAndPause()
    {
        var harness = Harness();
        harness.Run(seconds: 60);
        var menu = ViewModel(harness);
        Assert.Equal<MenuBarRow>([MenuBarRow.TakeBreak, MenuBarRow.MakeDue, MenuBarRow.PauseFor], menu.State.Rows);

        menu.MakeDue(5);
        Assert.Equal(5 * 60, harness.Scheduler.Snapshot.SecondsUntilFullBreak(harness.Now));
    }

    [Fact]
    public void testAnAdHocSessionEndsByHandInsteadOfPausing()
    {
        var saturday = SchedulerHarness.MondayMorning.AddSeconds(5 * 86_400);
        var harness = new CoordinatorHarness(workingHours: WorkingHours.Standard, startAt: saturday);
        harness.Run(seconds: 4);
        var menu = ViewModel(harness);
        menu.StartSession();
        Assert.Equal<MenuBarRow>([MenuBarRow.TakeBreak, MenuBarRow.MakeDue, MenuBarRow.EndSession], menu.State.Rows);
    }

    // Make due in

    /// <summary>The scheduler moves the due time only in plain sitting; anywhere else the steps did nothing.</summary>
    [Fact]
    public void testMakeDueIsHiddenDuringASnooze()
    {
        var harness = Harness();
        ReachHeadsUp(harness);
        harness.Coordinator.Inject(new SchedulerEvent.UserSnooze());
        Assert.Equal("snoozed", harness.State.Name);
        var menu = ViewModel(harness);
        Assert.Equal<MenuBarRow>([MenuBarRow.TakeBreak, MenuBarRow.PauseFor], menu.State.Rows);

        menu.TakeBreakNow();
        // A break by hand cuts a snooze short.
        Assert.Equal("full_break", harness.State.Name);
    }

    [Fact]
    public void testMakeDueIsHiddenDuringAHeadsUp()
    {
        var harness = Harness();
        ReachHeadsUp(harness);
        var menu = ViewModel(harness);
        Assert.Equal<MenuBarRow>([MenuBarRow.TakeBreak, MenuBarRow.PauseFor], menu.State.Rows);

        menu.Pause(PauseOption.FifteenMinutes);
        // Pausing from a heads-up dismisses it.
        Assert.Equal("paused", harness.State.Name);
    }

    [Fact]
    public void testMakeDueIsHiddenWhileAway()
    {
        var harness = Harness();
        harness.Run(seconds: 10 * 60);
        harness.Coordinator.Inject(new SchedulerEvent.Idle(Seconds: 6 * 60));
        var menu = ViewModel(harness);
        Assert.Equal(MenuBarMode.Away, menu.State.Mode);
        Assert.Equal<MenuBarRow>([MenuBarRow.TakeBreak, MenuBarRow.PauseFor], menu.State.Rows);

        menu.TakeBreakNow();
        Assert.Equal("full_break", harness.State.Name);
    }

    [Fact]
    public void testMakeDueIsHiddenOnACall()
    {
        var harness = Harness();
        harness.Run(seconds: 60);
        harness.Coordinator.Inject(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.Equal("suppressed", harness.State.Name);
        var menu = ViewModel(harness);
        Assert.Equal<MenuBarRow>([MenuBarRow.TakeBreak, MenuBarRow.PauseFor], menu.State.Rows);
    }

    // Take a break now

    /// <summary>The micro-break gives way to the full break the user asked for.</summary>
    [Fact]
    public void testTakeABreakNowDuringAMicroBreakReplacesItWithTheFullBreak()
    {
        var harness = Harness();
        harness.Run(seconds: 60);
        StartMicro(harness);
        Assert.Equal("micro_count_in", harness.State.Name);
        var menu = ViewModel(harness);
        Assert.Equal<MenuBarRow>([MenuBarRow.TakeBreak, MenuBarRow.PauseFor], menu.State.Rows);

        harness.Sink.Clear();
        menu.TakeBreakNow();
        Assert.Equal("full_break", harness.State.Name);
        // The micro panel is taken down before the overlay goes up.
        Assert.Equal<string>(
            ["hideMicro", "startFullBreak"],
            harness.Sink.Order(new HashSet<string>(StringComparer.Ordinal) { "hideMicro", "startFullBreak" }));
    }

    [Fact]
    public void testTakeABreakNowFromARunningMicroBreak()
    {
        var harness = Harness();
        harness.Run(seconds: 60);
        StartMicro(harness);
        harness.Coordinator.Inject(new SchedulerEvent.UserMicroStartNow());
        Assert.Equal("micro_running", harness.State.Name);

        ViewModel(harness).TakeBreakNow();
        Assert.Equal("full_break", harness.State.Name);
    }

    /// <summary>The break the row would start is already on screen.</summary>
    [Fact]
    public void testAFullBreakOnScreenOffersNoSecondBreak()
    {
        var harness = Harness();
        var menu = ViewModel(harness);
        menu.TakeBreakNow();
        Assert.Equal("full_break", harness.State.Name);
        menu.Refresh();
        Assert.DoesNotContain(MenuBarRow.TakeBreak, menu.State.Rows);
        Assert.DoesNotContain(MenuBarRow.MakeDue, menu.State.Rows);
        // The scheduler does not pause a running break.
        Assert.DoesNotContain(MenuBarRow.PauseFor, menu.State.Rows);
        // And the overlay's own buttons are the way out of it.
        Assert.Empty(menu.State.Rows);

        harness.Coordinator.Pause(forSeconds: 30 * 60);
        // Which is why the row is not offered.
        Assert.Equal("full_break", harness.State.Name);
    }

    // Paused

    [Fact]
    public void testATimedPauseOffersResumeExtendAndAQuietBreak()
    {
        var harness = Harness();
        var menu = ViewModel(harness);
        menu.Pause(PauseOption.ThirtyMinutes);
        Assert.Equal<MenuBarRow>([MenuBarRow.Resume, MenuBarRow.ExtendPause, MenuBarRow.TakeBreak], menu.State.Rows);
        Assert.False(menu.State.PauseIndefinite);
        Assert.Equal("‖ 30m", menu.LabelText);
    }

    /// <summary>
    /// A Focus pause ends when the Focus does. It has no minutes to show and nothing to extend,
    /// and extending it turned "until the Focus ends" into fifteen minutes.
    /// </summary>
    /// <remarks>
    /// Windows has no Focus filter (DECISIONS 94) and so no coordinator intent for it; the
    /// scheduler is ported whole, so the Mac's Focus event is injected straight into it. The
    /// Mac's intent hands it over at once outside a full break, which is where this test is.
    /// </remarks>
    [Fact]
    public void testAFocusPauseShowsNoMinutesAndCannotBeExtended()
    {
        var harness = Harness();
        harness.Coordinator.Inject(new SchedulerEvent.FocusFilter(Paused: true));
        var menu = ViewModel(harness);

        Assert.Equal(MenuBarMode.Paused, menu.State.Mode);
        Assert.True(menu.State.PauseIndefinite);
        Assert.Equal("‖", menu.LabelText);
        Assert.Equal("Paused", menu.State.Title);
        Assert.Equal<MenuBarRow>([MenuBarRow.Resume, MenuBarRow.TakeBreak], menu.State.Rows);

        menu.Resume();
        // Resume now still lifts it.
        Assert.Equal("sitting", harness.State.Name);
    }

    /// <remarks>As above, the Focus event goes straight to the ported scheduler (DECISIONS 94).</remarks>
    [Fact]
    public void testTheSchedulerLeavesAFocusPauseAloneWhenAskedToExtendIt()
    {
        var harness = Harness();
        harness.Coordinator.Inject(new SchedulerEvent.FocusFilter(Paused: true));
        harness.Coordinator.ExtendPause(bySeconds: 15 * 60);
        Assert.Equal(new SchedulerState.Paused(Until: null), harness.State);

        harness.Run(seconds: 20 * 60);
        // Still paused while the Focus is on.
        Assert.Equal(new SchedulerState.Paused(Until: null), harness.State);
        harness.Coordinator.Inject(new SchedulerEvent.FocusFilter(Paused: false));
        // And the Focus ending still lifts it.
        Assert.Equal("sitting", harness.State.Name);
    }

    // Off hours

    [Fact]
    public void testOffHoursOffersASessionAndABreak()
    {
        var saturday = SchedulerHarness.MondayMorning.AddSeconds(5 * 86_400);
        var harness = new CoordinatorHarness(workingHours: WorkingHours.Standard, startAt: saturday);
        harness.Run(seconds: 4);
        var menu = ViewModel(harness);
        Assert.Equal<MenuBarRow>([MenuBarRow.StartSession, MenuBarRow.TakeBreak], menu.State.Rows);

        menu.TakeBreakNow();
        Assert.Equal("full_break", harness.State.Name);
    }

    // The countdown during a snooze (UI-6)

    /// <summary>
    /// A snooze leaves the original due time in the past; the break comes back when the snooze
    /// ends, so that is what the menu counts down to.
    /// </summary>
    [Fact]
    public void testASnoozeCountsDownToTheSnoozesEnd()
    {
        var harness = Harness();
        ReachHeadsUp(harness);
        harness.Coordinator.Inject(new SchedulerEvent.UserSnooze());
        harness.Run(seconds: 60);
        var menu = ViewModel(harness);

        Assert.Equal(MenuBarMode.Sitting, menu.State.Mode);
        Assert.Equal(4, menu.State.MinutesRemaining);
        Assert.Equal("Next break in 4 min", menu.State.Title);
        Assert.Equal("4m", menu.LabelText);
        // A fifth of the five-minute snooze.
        Assert.Equal(0.2, menu.State.ElapsedFraction, tolerance: 0.01);
    }

    /// <summary>A break that has fallen due and is waiting for the user's next keystroke is not "in 0 min".</summary>
    [Fact]
    public void testABreakWaitingForInputSaysItIsDue()
    {
        var harness = Harness();
        harness.Coordinator.Scheduler.Snapshot.NextFullDueAt = harness.Now;
        harness.Coordinator.Tick();
        Assert.True(harness.State is SchedulerState.PendingFull, $"expected the break to wait for input, got {harness.State.Name}");
        var menu = ViewModel(harness);
        Assert.Equal("Break due", menu.State.Title);
    }

    [Fact]
    public void testABreakDeferredByACallSaysWhatItIsWaitingFor()
    {
        var harness = Harness();
        harness.Run(seconds: 60);
        harness.Coordinator.Inject(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        harness.Run(seconds: 55 * 60);
        Assert.True(
            harness.State is SchedulerState.Suppressed { DeferredFullDue: not null },
            $"expected a deferred break, got {harness.State}");
        var menu = ViewModel(harness);
        Assert.Equal("Break waiting for your call", menu.State.Title);
    }

    // Redraws (UI-16)

    /// <summary>
    /// The coordinator publishes every two seconds; the menu-bar item should redraw only when
    /// something it draws changes, which while sitting is about once a minute.
    /// </summary>
    [Fact]
    public void testTheMenuBarStateIsNotRepublishedOnEveryTick()
    {
        var harness = Harness();
        harness.Run(seconds: 10 * 60 + 4);
        var menu = ViewModel(harness);
        var publishes = 0;
        void Count(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => publishes += 1;
        menu.PropertyChanged += Count;
        for (var tick = 0; tick < 10; tick++)
        {
            harness.Run(seconds: 2);
            menu.Refresh();
        }
        menu.PropertyChanged -= Count;
        // Twenty seconds of ticks inside one minute.
        Assert.True(publishes <= 1, $"twenty seconds of ticks inside one minute, published {publishes} times");
    }
}
