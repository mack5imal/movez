using System.Text.Json.Nodes;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;

namespace Movez.Core.Tests.Settings;

/// <summary>
/// Swift's <c>ScratchDefaults</c>: a settings backend of the test's own, never the user's real
/// <c>settings.json</c>.
/// </summary>
public static class ScratchSettings
{
    public static InMemorySettingsBackend Make() => new();
}

public class SettingsStoreTests
{
    private static (SettingsStore Settings, InMemorySettingsBackend Suite) MakeStore()
    {
        var suite = ScratchSettings.Make();
        return (new SettingsStore(suite), suite);
    }

    [Fact]
    public void testDefaults()
    {
        var (settings, _) = MakeStore();
        Assert.Equal(PresetId.FiftyFiveFive, settings.Preset);
        Assert.Equal(45, settings.CustomSitMinutes);
        Assert.True(settings.MicroEnabled);
        Assert.Equal(WorkingHours.Standard, settings.WorkingHours);
        Assert.Empty(settings.Equipment);
        Assert.Equal(2, settings.DifficultyCap);
        Assert.Empty(settings.ExcludedMovementIds);
        Assert.Equal(Focus.None, settings.Focus);
        Assert.True(settings.WallAvailable);
        Assert.True(settings.FloorAvailable);
        Assert.True(settings.StairsAvailable);
        Assert.Empty(settings.UnavailableRequirements);
        Assert.True(settings.SuppressMic);
        Assert.True(settings.SuppressCapture);
        Assert.True(settings.SuppressFullscreen);
        Assert.Empty(settings.FullscreenExceptions);
        Assert.Equal(3, settings.AwayThresholdMinutes);
        Assert.Equal(AwayBehaviour.Reset, settings.AwayBehaviour);
        Assert.Equal(AwayBehaviour.Reset, settings.SchedulerConfig.AwayBehaviour);
        Assert.True(settings.SoundsEnabled);
        Assert.False(settings.LaunchAtLogin);
        Assert.Equal(1, settings.DebugTimeScale);
        Assert.False(settings.DebugExpanded);
    }

    [Fact]
    public void testEverySettingSurvivesARelaunch()
    {
        var (settings, suite) = MakeStore();
        settings.Preset = PresetId.EightyFiveFive;
        settings.CustomSitMinutes = 75;
        settings.MicroEnabled = false;
        settings.Equipment = new HashSet<Equipment> { Equipment.Band, Equipment.Ball };
        settings.DifficultyCap = 3;
        settings.ExcludedMovementIds = new HashSet<string> { "FLX-01", "STR-09" };
        settings.Focus = Focus.MoreHandsEyes;
        settings.WallAvailable = false;
        settings.FloorAvailable = false;
        settings.StairsAvailable = false;
        settings.SuppressMic = false;
        settings.FullscreenExceptions = ["us.zoom.xos"];
        settings.AwayThresholdMinutes = 6;
        settings.AwayBehaviour = AwayBehaviour.Pause;
        settings.SoundsEnabled = false;
        settings.LaunchAtLogin = true;
        settings.DebugTimeScale = 60;
        settings.DebugExpanded = true;
        var hours = WorkingHours.Standard;
        hours.SetDay(6, new DayHours(Enabled: true, StartMinutes: 10 * 60, EndMinutes: 14 * 60));
        settings.WorkingHours = hours;

        var reloaded = new SettingsStore(suite);
        Assert.Equal(PresetId.EightyFiveFive, reloaded.Preset);
        Assert.Equal(75, reloaded.CustomSitMinutes);
        Assert.False(reloaded.MicroEnabled);
        Assert.True(reloaded.Equipment.SetEquals([Equipment.Band, Equipment.Ball]));
        Assert.Equal(3, reloaded.DifficultyCap);
        Assert.True(reloaded.ExcludedMovementIds.SetEquals(["FLX-01", "STR-09"]));
        Assert.Equal(Focus.MoreHandsEyes, reloaded.Focus);
        Assert.True(reloaded.UnavailableRequirements.SetEquals([Requirement.Wall, Requirement.Floor, Requirement.Stairs]));
        Assert.False(reloaded.SuppressMic);
        Assert.Equal(["us.zoom.xos"], reloaded.FullscreenExceptions);
        Assert.Equal(6, reloaded.AwayThresholdMinutes);
        Assert.Equal(AwayBehaviour.Pause, reloaded.AwayBehaviour);
        Assert.False(reloaded.SoundsEnabled);
        Assert.True(reloaded.LaunchAtLogin);
        Assert.True(reloaded.DebugTimeScale == 1, "the debug clock is never saved (DECISIONS 85)");
        Assert.True(reloaded.DebugExpanded);
        Assert.Equal(hours, reloaded.WorkingHours);
    }

    /// <summary>
    /// "More balance" was removed as a focus. A user who had chosen it gets no focus rather than a
    /// crash or a stuck picker.
    /// </summary>
    [Fact]
    public void testARemovedFocusReadsAsNone()
    {
        var (_, suite) = MakeStore();
        suite.Write("focus", JsonValue.Create("moreBalance"));
        Assert.Equal(Focus.None, new SettingsStore(suite).Focus);
    }

    [Fact]
    public void testSchedulerConfigDerivation()
    {
        var (settings, _) = MakeStore();
        Assert.Equal(55 * 60, settings.SchedulerConfig.SitSeconds);
        Assert.True(settings.SchedulerConfig.MicroEnabled);

        settings.Preset = PresetId.TwentyFiveFive;
        Assert.Equal(25 * 60, settings.SchedulerConfig.SitSeconds);
        Assert.False(settings.SchedulerConfig.MicroEnabled, "25/5 never serves micro-breaks");

        settings.Preset = PresetId.Custom;
        settings.CustomSitMinutes = 35;
        Assert.Equal(35 * 60, settings.SchedulerConfig.SitSeconds);
        Assert.False(settings.SchedulerConfig.MicroEnabled, "a 35-minute bout is too short for a micro-break");

        settings.CustomSitMinutes = 90;
        Assert.True(settings.SchedulerConfig.MicroEnabled);

        settings.AwayThresholdMinutes = 7;
        Assert.Equal(7 * 60, settings.SchedulerConfig.AwayThresholdSeconds);
        Assert.Equal(settings.WorkingHours, settings.SchedulerConfig.WorkingHours);
    }

    [Fact]
    public void testMicroToggleAvailability()
    {
        var (settings, _) = MakeStore();
        Assert.True(settings.MicroToggleAvailable);

        settings.Preset = PresetId.TwentyFiveFive;
        Assert.False(settings.MicroToggleAvailable);

        settings.Preset = PresetId.Custom;
        settings.CustomSitMinutes = 40;
        Assert.False(settings.MicroToggleAvailable);
        settings.CustomSitMinutes = 45;
        Assert.True(settings.MicroToggleAvailable);
    }

    [Fact]
    public void testAwayThresholdRange()
    {
        Assert.Equal((2, 10), SettingsStore.AwayThresholdRange);
    }
}
