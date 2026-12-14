using System.Globalization;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Movez.Core.Tests.App;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Tests.UI.MenuBar;

/// <summary>
/// What the dropdown asked for: how many times it closed itself, and the actions it emitted.
/// Swift nests this in the test class; it is top level here so the test map attributes the tests
/// below to <see cref="MenuBarModeRowTests"/>.
/// </summary>
internal sealed class ModeRowRecorder
{
    public int Closes { get; set; }

    public List<ModeSwitchAction> Actions { get; } = [];
}

/// <summary>
/// The dropdown's mode row and the Strength header and away copy (S1, S2, S12): the row lists the
/// modes from <c>ModeDefinition</c> wherever the menu lists rows, one click goes through
/// <c>ModeSwitch</c>, and a first switch to Strength closes the dropdown and asks for the setup
/// instead.
/// </summary>
public sealed class MenuBarModeRowTests
{
    /// <summary>Saturday 12 September 2026 at 10:41 — outside the standard working week.</summary>
    private static DateTimeOffset Saturday => SnapshotFixtures.MenuDate(9, 12, 10, 41);

    private static List<string> ModeIds => ModeDefinition.All.Select(definition => definition.Id).ToList();

    private static MenuBarViewModel Menu(CoordinatorHarness harness, ModeRowRecorder recorder) =>
        new(harness.Coordinator, onModeAction: recorder.Actions.Add);

    private static void Select(BreakMode mode, MenuBarViewModel menu, ModeRowRecorder recorder) =>
        menu.Actions(() => recorder.Closes += 1).SelectMode(mode.RawValue());

    private static CoordinatorHarness StrengthHarness(Action<SettingsStore>? configure = null) =>
        new(workingHours: WorkingHours.AlwaysOn, configure: settings =>
        {
            settings.MicroEnabled = false;
            settings.StrengthSetUp = true;
            settings.StrengthBreaksPerDay = 3;
            settings.Mode = BreakMode.Strength;
            configure?.Invoke(settings);
        });

    // The row

    [Fact]
    public void testTheModeRowListsTheModesFromTheDefinitionsInEveryStateThatListsRows()
    {
        // One segment per mode, in order.
        Assert.Equal<string>(BreakModeExtensions.AllCases.Select(mode => mode.RawValue()).ToList(), ModeIds);

        var sitting = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        sitting.Run(seconds: 10 * 60);
        var sittingMenu = Menu(sitting, new ModeRowRecorder());
        Assert.Equal(MenuBarMode.Sitting, sittingMenu.State.Mode);
        Assert.Equal<string>(ModeIds, sittingMenu.State.Modes.Select(definition => definition.Id).ToList());
        // The segment in use is the mode in use.
        Assert.Equal(BreakMode.Movement, sittingMenu.State.BreakMode);

        sittingMenu.Pause(PauseOption.ThirtyMinutes);
        Assert.Equal(MenuBarMode.Paused, sittingMenu.State.Mode);
        Assert.Equal<string>(ModeIds, sittingMenu.State.Modes.Select(definition => definition.Id).ToList());

        var offHours = new CoordinatorHarness(workingHours: WorkingHours.Standard, startAt: Saturday);
        offHours.Run(seconds: 10);
        var offHoursMenu = Menu(offHours, new ModeRowRecorder());
        Assert.Equal(MenuBarMode.OffHours, offHoursMenu.State.Mode);
        Assert.Equal<string>(ModeIds, offHoursMenu.State.Modes.Select(definition => definition.Id).ToList());

        var away = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        away.Run(seconds: 50 * 60);
        away.Coordinator.Inject(new SchedulerEvent.Idle(Seconds: 6 * 60));
        away.Run(seconds: 20 * 60);
        var awayMenu = Menu(away, new ModeRowRecorder());
        Assert.Equal(MenuBarMode.Away, awayMenu.State.Mode);
        Assert.Equal<string>(ModeIds, awayMenu.State.Modes.Select(definition => definition.Id).ToList());
    }

    /// <summary>
    /// Once Strength is set up, one click switches through <c>ModeSwitch</c>, both ways, and nothing
    /// else happens: the dropdown stays open and Settings is not asked for.
    /// </summary>
    [Fact]
    public void testAClickCallsTheSwitchEntryPoint()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn, configure: settings => settings.StrengthSetUp = true);
        var recorder = new ModeRowRecorder();
        var menu = Menu(harness, recorder);

        Select(BreakMode.Strength, menu, recorder);
        Assert.Equal(BreakMode.Strength, harness.Settings.Mode);
        // The row and the icon follow at once.
        Assert.Equal(BreakMode.Strength, menu.State.BreakMode);

        Select(BreakMode.Movement, menu, recorder);
        Assert.Equal(BreakMode.Movement, harness.Settings.Mode);
        Assert.Equal(BreakMode.Movement, menu.State.BreakMode);

        Assert.Equal(0, recorder.Closes);
        Assert.Empty(recorder.Actions);
    }

    [Fact]
    public void testClickingTheModeInUseDoesNothing()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        var recorder = new ModeRowRecorder();
        var menu = Menu(harness, recorder);

        Select(BreakMode.Movement, menu, recorder);
        Assert.Equal(BreakMode.Movement, harness.Settings.Mode);
        Assert.Equal(0, recorder.Closes);
        Assert.Empty(recorder.Actions);
    }

    /// <summary>
    /// S2: the first switch to Strength closes the dropdown and asks for the setup, leaving the
    /// mode on Movement; after the setup is confirmed a switch is instant and asks for nothing.
    /// </summary>
    [Fact]
    public void testAFirstSwitchClosesTheDropdownAndAsksForTheSetupThenLaterSwitchesAreInstant()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        var recorder = new ModeRowRecorder();
        var menu = Menu(harness, recorder);

        Select(BreakMode.Strength, menu, recorder);
        // The dropdown closes.
        Assert.Equal(1, recorder.Closes);
        // Settings is asked to open at the setup.
        Assert.Equal<ModeSwitchAction>([ModeSwitchAction.OpenSetup(BreakMode.Strength)], recorder.Actions);
        // The mode waits for the setup to be confirmed.
        Assert.Equal(BreakMode.Movement, harness.Settings.Mode);
        Assert.Equal(BreakMode.Movement, menu.State.BreakMode);

        ModeSwitch.ConfirmStrengthSetup(new StrengthSetupChoices(), harness.Settings);
        harness.Coordinator.SettingsChanged();
        Select(BreakMode.Movement, menu, recorder);
        Assert.Equal(BreakMode.Movement, harness.Settings.Mode);

        Select(BreakMode.Strength, menu, recorder);
        // A later switch changes the mode.
        Assert.Equal(BreakMode.Strength, harness.Settings.Mode);
        Assert.Equal(BreakMode.Strength, menu.State.BreakMode);
        // And leaves the dropdown open.
        Assert.Equal(1, recorder.Closes);
        // With no further settings action.
        Assert.Equal<ModeSwitchAction>([ModeSwitchAction.OpenSetup(BreakMode.Strength)], recorder.Actions);
    }

    /// <summary>The default action opens the settings window and names the mode whose setup to show.</summary>
    [Fact]
    public void testTheDefaultSetupActionOpensSettingsNamingTheMode()
    {
        var requested = new List<string?>();
        void Record(string? mode) => requested.Add(mode);
        OpenSettingsRequests.Requested += Record;
        try
        {
            MenuBarViewModel.OpenSetup(ModeSwitchAction.OpenSetup(BreakMode.Strength));
        }
        finally
        {
            OpenSettingsRequests.Requested -= Record;
        }
        Assert.Contains(BreakMode.Strength.RawValue(), requested);
    }

    // Header subtitle

    [Fact]
    public void testTheStrengthHeaderNamesWhereInTheDayTheNextBreakFalls()
    {
        var harness = StrengthHarness();
        harness.Run(seconds: 10 * 60);
        var menu = Menu(harness, new ModeRowRecorder());

        Assert.Equal("Next break in 45 min", menu.State.Title);
        Assert.Equal("Strength · A day · break 1 of 3", menu.State.Subtitle);
    }

    [Fact]
    public void testTheSubtitleStrings()
    {
        var strength = new ModeDayProgress(DayLetter: StrengthDayLetter.DayB, BreakNumber: 2, BreaksPerDay: 3);
        Assert.Equal("Strength · B day · break 2 of 3", strength.MenuSubtitle());
        var endRange = new ModeDayProgress(DayLetter: StrengthDayLetter.DayA, BreakNumber: null, BreaksPerDay: 3);
        Assert.Equal("Strength · end-range break", endRange.MenuSubtitle());
    }

    /// <summary>Movement keeps its header as it was: the title alone.</summary>
    [Fact]
    public void testTheMovementHeaderHasNoSubtitle()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        harness.Run(seconds: 10 * 60);
        Assert.Equal("", Menu(harness, new ModeRowRecorder()).State.Subtitle);
    }

    // Away

    [Fact]
    public void testStrengthAwayUnderTheResetSettingSaysTheTimerRestarts()
    {
        var harness = StrengthHarness(settings => settings.AwayBehaviour = AwayBehaviour.Reset);
        harness.Run(seconds: 50 * 60);
        harness.Coordinator.Inject(new SchedulerEvent.Idle(Seconds: 6 * 60));
        harness.Run(seconds: 20 * 60);
        var menu = Menu(harness, new ModeRowRecorder());

        Assert.Equal(MenuBarMode.Away, menu.State.Mode);
        Assert.Equal("Timer restarts when you’re back. Strength break 1 of 3 is still next.", menu.State.Subtitle);
    }

    /// <summary>
    /// The pause setting holds the countdown where it stood when the user went: 44 minutes into
    /// the 55-minute bout, so 11 left.
    /// </summary>
    [Fact]
    public void testStrengthAwayUnderThePauseSettingSaysWhatTheCountdownHolds()
    {
        var harness = StrengthHarness(settings => settings.AwayBehaviour = AwayBehaviour.Pause);
        harness.Run(seconds: 50 * 60);
        harness.Coordinator.Inject(new SchedulerEvent.Idle(Seconds: 6 * 60));
        harness.Run(seconds: 20 * 60);
        var menu = Menu(harness, new ModeRowRecorder());

        Assert.Equal(MenuBarMode.Away, menu.State.Mode);
        Assert.Equal(
            "Countdown paused with 11 min left. Strength break 1 of 3 is still next.",
            menu.State.Subtitle);
    }

    [Fact]
    public void testTheAwayStrings()
    {
        var strength = new ModeDayProgress(DayLetter: StrengthDayLetter.DayA, BreakNumber: 2, BreaksPerDay: 3);
        Assert.Equal(
            "Timer restarts when you’re back. Strength break 2 of 3 is still next.",
            strength.AwaySubtitle(behaviour: AwayBehaviour.Reset, minutesLeft: 23));
        Assert.Equal(
            "Countdown paused with 23 min left. Strength break 2 of 3 is still next.",
            strength.AwaySubtitle(behaviour: AwayBehaviour.Pause, minutesLeft: 23));
        var endRange = new ModeDayProgress(DayLetter: StrengthDayLetter.DayA, BreakNumber: null, BreaksPerDay: 3);
        Assert.Equal("Timer restarts when you’re back.", endRange.AwaySubtitle(behaviour: AwayBehaviour.Reset, minutesLeft: 23));
        Assert.Equal("Countdown paused with 23 min left.", endRange.AwaySubtitle(behaviour: AwayBehaviour.Pause, minutesLeft: 23));
    }

    // Make due

    [Fact]
    public void testTheMakeDueSummaryReadsTheOffers()
    {
        var joined = string.Join(" · ", MenuBarState.MakeDueMinutes.Select(minutes => minutes.ToString(CultureInfo.InvariantCulture))) + " min";
        Assert.Equal(MenuBarState.MakeDueSummary, joined);
    }
}
