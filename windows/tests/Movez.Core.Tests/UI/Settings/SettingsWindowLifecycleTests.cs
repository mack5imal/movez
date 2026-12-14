using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.App;
using Movez.Core.Tests.Library;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Settings;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.UI.Settings;

/// <summary>What the settings window leaves behind when it closes, and what keeps running while it is shut.</summary>
/// <remarks>
/// The Mac test lets the main run loop deliver what was published. The debug view model's dispatch
/// hook runs inline by default here, so everything published has been delivered by the time a
/// call returns and there is nothing to wait for.
/// </remarks>
public sealed class SettingsWindowLifecycleTests
{
    private static SettingsViewModel MakeViewModel(SettingsStore? settings = null) =>
        new(
            settings ?? new SettingsStore(ScratchSettings.Make()),
            RoutineTestSupport.Library,
            TestLibraries.BundledStrength,
            new FakeLaunchAtLogin());

    // UI-25

    /// <summary>Closing with the window's close button is "Not now": the next open is not the setup again.</summary>
    [Fact]
    public void testClosingTheWindowDeclinesAnOpenStrengthSetup()
    {
        var viewModel = MakeViewModel();
        viewModel.RequestMode(BreakMode.Strength);
        Assert.Equal(SettingsViewModel.Sheet.ModeSetup, viewModel.OpenSheet);

        viewModel.WindowClosed();
        Assert.Null(viewModel.OpenSheet);
        Assert.True(viewModel.Settings.Mode != BreakMode.Strength, "nothing was confirmed");
    }

    [Fact]
    public void testClosingTheWindowDropsAHalfEditedWorkingHoursDraft()
    {
        var viewModel = MakeViewModel();
        var saved = viewModel.Settings.WorkingHours;
        viewModel.BeginEditingHours();
        var draft = viewModel.HoursDraft;
        draft.SetDay(5, draft.Days[5] with { StartMinutes = 18 * 60, EndMinutes = 9 * 60 });
        viewModel.HoursDraft = draft;
        viewModel.ApplyHours();
        Assert.NotNull(viewModel.HoursError);

        viewModel.WindowClosed();
        Assert.Null(viewModel.OpenSheet);
        Assert.Null(viewModel.HoursError);
        Assert.Equal(saved, viewModel.HoursDraft);
        Assert.Equal(saved, viewModel.Settings.WorkingHours);
    }

    // UI-24

    /// <summary>
    /// The inspector follows the coordinator only while someone can see it: the window open and
    /// the Debug section expanded. Otherwise it republished the whole settings view model every
    /// poll until quit.
    /// </summary>
    [Fact]
    public void testTheInspectorRunsOnlyWhileTheWindowIsOpenAndTheSectionExpanded()
    {
        var harness = new CoordinatorHarness(WorkingHours.AlwaysOn);
        var viewModel = MakeViewModel(harness.Settings);
        var debug = new DebugViewModel(harness.Coordinator);
        viewModel.Attach(debug);
        Assert.False(debug.IsActive, "attached to a window nobody has opened");

        viewModel.WindowOpened();
        Assert.False(debug.IsActive, "the section is collapsed");

        viewModel.SetDebugExpanded(true);
        Assert.True(debug.IsActive);
        harness.Run(10);
        Assert.True(viewModel.Debug == debug.State, "the open section shows the live inspector");

        viewModel.WindowClosed();
        Assert.False(debug.IsActive);
        var publishes = 0;
        void Count(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => publishes += 1;
        viewModel.PropertyChanged += Count;
        harness.Run(60);
        viewModel.PropertyChanged -= Count;
        Assert.True(publishes == 0, "a closed window is not republished on every tick");

        viewModel.WindowOpened();
        Assert.True(debug.IsActive, "reopening with the section expanded resumes it");
        Assert.True(viewModel.Debug == debug.State, "and shows the inspector as it is now");
    }
}
