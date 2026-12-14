using Movez.Core.Debug.Fixtures;
using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Tests.App;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Tests.UI.MenuBar;

/// <summary>
/// The port of <c>MenuBarViewModelTests.swift</c>. Two Mac tests have no port: the NSImage template
/// check (the drawing itself is the app's) and the grep of the Mac's SwiftUI sources for its
/// keyboard shortcuts.
/// </summary>
public sealed class MenuBarViewModelTests
{
    /// <summary>Saturday 12 September 2026 at 10:41 — outside the standard working week.</summary>
    private readonly DateTimeOffset saturday = Date(month: 9, day: 12, hour: 10, minute: 41);

    /// <summary>A wall-clock time in 2026 in the machine's zone, as Swift's <c>Calendar.current</c> builds it.</summary>
    private static DateTimeOffset Date(int month, int day, int hour, int minute = 0) =>
        SnapshotFixtures.MenuDate(month, day, hour, minute);

    private static CoordinatorHarness Harness(WorkingHours? workingHours = null, DateTimeOffset? startAt = null) =>
        new(workingHours: workingHours ?? WorkingHours.AlwaysOn, startAt: startAt ?? SchedulerHarness.MondayMorning);

    private static MenuBarViewModel ViewModel(CoordinatorHarness harness) => new(harness.Coordinator);

    // Sitting

    /// <summary>Routines have no names, so there is nothing to advertise under the countdown.</summary>
    [Fact]
    public void testSittingShowsTheCountdownAndNothingUnderIt()
    {
        var harness = Harness();
        harness.Run(seconds: 23 * 60);
        var menu = ViewModel(harness);

        Assert.Equal(MenuBarMode.Sitting, menu.State.Mode);
        Assert.Equal(32, menu.State.MinutesRemaining);
        Assert.Equal("Next break in 32 min", menu.State.Title);
        Assert.Equal("", menu.State.Subtitle);
        Assert.Equal(23.0 / 55, menu.State.ElapsedFraction, tolerance: 0.01);
        Assert.Equal("32m", menu.LabelText);
    }

    [Fact]
    public void testTheDiscShowsWhatIsLeftAndTheIconWhatHasGone()
    {
        var state = new MenuBarState
        {
            Mode = MenuBarMode.Sitting,
            ElapsedFraction = 0.42,
        };
        Assert.Equal(0.58, state.DiscProgress, tolerance: 0.001);
        Assert.Equal(new TimerDiscMode.Full(), state.DiscMode);
    }

    // The icon

    [Fact]
    public void testOffHoursDrawsTheRingQuieterAndSaysNothing()
    {
        Assert.Equal(0.55, MenuBarIcon.RingAlpha(MenuBarMode.OffHours), tolerance: 0.001);

        var state = new MenuBarState { Mode = MenuBarMode.OffHours };
        Assert.Equal("", state.LabelText);
        Assert.Equal(new TimerDiscMode.Empty(), state.DiscMode);
    }

    [Fact]
    public void testPausedWearsTheGlyphInTheTextNotTheIcon()
    {
        var state = new MenuBarState
        {
            Mode = MenuBarMode.Paused,
            MinutesRemaining = 42,
        };
        Assert.Equal("‖ 42m", state.LabelText);
        Assert.Equal(new TimerDiscMode.Dashed(), state.DiscMode);
    }

    [Fact]
    public void testABreakOnScreenSaysSoInsteadOfCountingDown()
    {
        var state = new MenuBarState
        {
            MinutesRemaining = 32,
            IsBreaking = true,
            BreakLabel = "break",
        };
        Assert.Equal("break", state.LabelText);
        state.BreakLabel = "micro";
        Assert.Equal("micro", state.LabelText);
    }

    // Actions

    [Fact]
    public void testTakeBreakNowGoesStraightToTheBreak()
    {
        var harness = Harness();
        ViewModel(harness).TakeBreakNow();
        // No heads-up when the user asked for it.
        Assert.Equal("full_break", harness.State.Name);
    }

    [Fact]
    public void testMakeDueMovesTheNextBreak()
    {
        var harness = Harness();
        var expected = harness.Now.AddSeconds(10 * 60);
        ViewModel(harness).MakeDue(10);

        var due = harness.Scheduler.Snapshot.NextFullDueAt ?? DateTimeOffset.MinValue;
        Assert.Equal(expected.ToUnixTimeMilliseconds() / 1000.0, due.ToUnixTimeMilliseconds() / 1000.0, tolerance: 1);
    }

    [Fact]
    public void testPauseResumeAndExtend()
    {
        var harness = Harness();
        var menu = ViewModel(harness);
        harness.Run(seconds: 32 * 60);

        menu.Pause(PauseOption.ThirtyMinutes);
        Assert.Equal("paused", harness.State.Name);
        Assert.Equal(MenuBarMode.Paused, menu.State.Mode);
        Assert.Equal(30, menu.State.MinutesRemaining);
        Assert.Equal("Paused · 30 min left", menu.State.Title);
        Assert.StartsWith("Countdown resumes at ", menu.State.Subtitle, StringComparison.Ordinal);
        Assert.EndsWith("with 23 min left", menu.State.Subtitle, StringComparison.Ordinal);

        menu.ExtendPause(PauseOption.FifteenMinutes);
        Assert.Equal(45, menu.State.MinutesRemaining);

        menu.Resume();
        Assert.Equal("sitting", harness.State.Name);
        Assert.Equal(MenuBarMode.Sitting, menu.State.Mode);
        // The pause handed the countdown back untouched.
        Assert.Equal(23, menu.State.MinutesRemaining);
    }

    [Fact]
    public void testPausedTakeABreakNowIsQuietButNotDisabled()
    {
        var harness = Harness();
        var menu = ViewModel(harness);
        menu.Pause(PauseOption.OneHour);
        Assert.True(menu.State.TakeBreakDimmed);

        menu.TakeBreakNow();
        // A break asked for by hand ends the pause.
        Assert.Equal("full_break", harness.State.Name);
    }

    [Fact]
    public void testSessionsStartAndEndOutsideWorkingHours()
    {
        var harness = Harness(workingHours: WorkingHours.Standard, startAt: saturday);
        harness.Run(seconds: 4);
        var menu = ViewModel(harness);
        Assert.Equal(MenuBarMode.OffHours, menu.State.Mode);

        menu.StartSession();
        Assert.Equal("sitting", harness.State.Name);
        Assert.Equal(MenuBarMode.Sitting, menu.State.Mode);
        Assert.True(menu.State.IsAdHocSession);

        menu.EndSession();
        Assert.Equal("off_hours", harness.State.Name);
        Assert.Equal(MenuBarMode.OffHours, menu.State.Mode);
        Assert.False(menu.State.IsAdHocSession);
    }

    [Fact]
    public void testExpandingOneRowCollapsesTheOther()
    {
        var menu = ViewModel(Harness());
        menu.TogglePauseOptions();
        Assert.True(menu.State.PauseExpanded);

        menu.ToggleExtendOptions();
        Assert.False(menu.State.PauseExpanded);
        Assert.True(menu.State.ExtendExpanded);
    }

    // Off hours

    [Fact]
    public void testOffHoursSaysWhenBreaksComeBackAndShowsTheLastWorkingDay()
    {
        var harness = Harness(workingHours: WorkingHours.Standard, startAt: saturday);
        harness.History.Record(
            new BreakRecord(
                At: Date(month: 9, day: 11, hour: 16),
                RoutineName: "Hip reset",
                Outcome: BreakResult.Done,
                CompletedBlocks: 4,
                TotalBlocks: 4),
            longestBoutSeconds: 95 * 60);
        harness.Run(seconds: 4);
        var menu = ViewModel(harness);

        Assert.Equal("Off hours", menu.State.Title);
        Assert.Equal("Breaks resume Monday at 9:00", menu.State.Subtitle);
        Assert.Equal("Friday · 0 snoozed · 0 skipped", menu.State.Stats);
        Assert.Equal("Longest sitting bout 1 h 35 m", menu.State.LongestBout);
    }

    [Fact]
    public void testTodayAndTomorrowReadBetterThanTheirDayNames()
    {
        var friday = Date(month: 9, day: 11, hour: 20);
        Assert.Equal(
            "Breaks resume today at 21:00",
            MenuBarState.OffHoursSubtitle(nextStart: Date(month: 9, day: 11, hour: 21), now: friday));
        Assert.Equal(
            "Breaks resume tomorrow at 9:00",
            MenuBarState.OffHoursSubtitle(nextStart: Date(month: 9, day: 12, hour: 9), now: friday));
        Assert.Equal(
            "Breaks resume Monday at 9:00",
            MenuBarState.OffHoursSubtitle(nextStart: Date(month: 9, day: 14, hour: 9), now: friday));
    }

    // Away

    /// <summary>
    /// The bug this covers: an absence outlives the countdown, so the menu counted down to zero
    /// and sat there claiming a break was due to someone who was not at the desk.
    /// </summary>
    [Fact]
    public void testAwayShowsHowLongTheUserHasBeenGoneRatherThanAStaleCountdown()
    {
        var harness = Harness();
        harness.Run(seconds: 50 * 60);
        harness.Coordinator.Inject(new SchedulerEvent.Idle(Seconds: 6 * 60));
        harness.Run(seconds: 20 * 60);
        var menu = ViewModel(harness);

        Assert.Equal(MenuBarMode.Away, menu.State.Mode);
        // Six minutes idle plus twenty more away.
        Assert.Equal(26, menu.State.MinutesRemaining);
        Assert.Equal("Away 26 min", menu.State.Title);
        Assert.Equal("Your countdown is on hold", menu.State.Subtitle);
        Assert.Equal("—", menu.LabelText);
        Assert.Equal(new TimerDiscMode.Empty(), menu.State.DiscMode);
        Assert.Equal("", menu.State.DiscNumerals);
        Assert.False(menu.State.Title.Contains("Next break", StringComparison.Ordinal), "the countdown is not running");
    }

    /// <summary>
    /// The quiet minute after a wake still belongs to the absence, which is when the user is most
    /// likely to be looking at the menu.
    /// </summary>
    [Fact]
    public void testTheQuietMinuteAfterAWakeStillReadsAsAway()
    {
        var harness = Harness();
        harness.Run(seconds: 10 * 60);
        harness.Coordinator.Inject(new SchedulerEvent.Sleep());
        harness.Clock.Advance(68 * 60);
        harness.Coordinator.Inject(new SchedulerEvent.Wake(GapSeconds: 68 * 60));
        harness.Run(seconds: 20);
        var menu = ViewModel(harness);

        Assert.Equal(MenuBarMode.Away, menu.State.Mode);
        // Frozen at the length of the absence.
        Assert.Equal("Away 68 min", menu.State.Title);

        // The quiet minute ends, standby resolves the absence, and the countdown starts again.
        harness.Run(seconds: 60);
        menu.Refresh();
        Assert.Equal(MenuBarMode.Sitting, menu.State.Mode);
        Assert.Equal(55, menu.State.MinutesRemaining);
    }

    [Fact]
    public void testAwayTitleSwitchesToHoursWhenMinutesStopReading()
    {
        Assert.Equal("Away 7 min", MenuBarState.AwayTitle(seconds: 7 * 60));
        Assert.Equal("Away 119 min", MenuBarState.AwayTitle(seconds: 119 * 60));
        Assert.Equal("Away 3 h 20 m", MenuBarState.AwayTitle(seconds: 200 * 60));
        Assert.Equal("Away 68 min", MenuBarState.TitleFor(MenuBarMode.Away, minutesRemaining: 68));
    }

    // Stats strings

    [Fact]
    public void testStatsStrings()
    {
        var stats = new DailyStats(Done: 3, Snoozed: 1, Skipped: 1, LongestBoutSeconds: 72 * 60);
        Assert.Equal("Today · 1 snoozed · 1 skipped", MenuBarState.StatsLine(day: "Today", stats: stats));
        Assert.Equal("Longest sitting bout 1 h 12 m", MenuBarState.LongestBoutLine(seconds: 72 * 60));
        Assert.Equal("Longest sitting bout 35 m", MenuBarState.LongestBoutLine(seconds: 35 * 60));
    }

    // Shortcuts

    [Fact]
    public void testTheTwoShortcutsEveryMacAppIsExpectedToHave()
    {
        Assert.Equal(',', MenuShortcutSpec.Settings.Key);
        Assert.Equal("⌘,", MenuShortcutSpec.Settings.Label);
        Assert.Equal('q', MenuShortcutSpec.Quit.Key);
        Assert.Equal("⌘Q", MenuShortcutSpec.Quit.Label);
    }

    // Pause options

    [Fact]
    public void testPauseOptionsCarryTheirOwnLengths()
    {
        Assert.Equal<string>(
            ["15 m", "30 m", "1 h", "2 h", "Rest of day"],
            PauseOptionExtensions.AllCases.Select(option => option.Label()).ToList());
        Assert.Equal(900, PauseOption.FifteenMinutes.Seconds());
        Assert.Equal(7_200, PauseOption.TwoHours.Seconds());
        // The rest of the day is not a fixed length.
        Assert.Null(PauseOption.RestOfDay.Seconds());
        Assert.Equal(3, PauseOptionExtensions.Extendable.Count);
    }
}
