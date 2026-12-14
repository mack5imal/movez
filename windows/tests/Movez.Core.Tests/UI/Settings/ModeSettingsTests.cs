using System.Text.Json.Nodes;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Settings;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.UI.Settings;

/// <summary>
/// Swift's <c>ModeSettingsTests.MovementValues</c>. The sets are held as sorted, joined text so two
/// readings compare by value, as Swift's <c>Set</c>s do.
/// </summary>
internal sealed record MovementValues(
    PresetId Preset,
    int CustomSitMinutes,
    bool MicroEnabled,
    WorkingHours WorkingHours,
    string Equipment,
    int DifficultyCap,
    string Excluded,
    Focus Focus,
    bool Wall,
    bool Floor,
    bool Stairs);

/// <summary>Swift's <c>ModeSettingsTests.StrengthValues</c>, with its sets held as sorted text.</summary>
internal sealed record StrengthValues(
    bool SetUp,
    string Equipment,
    bool Wall,
    int Breaks,
    int Cap,
    StrengthFocus Focus,
    string Excluded);

public sealed class ModeSettingsTests
{
    /// <summary>
    /// Every key a movement-mode setting is stored under. The mode itself is shared by both modes,
    /// so it is in neither list.
    /// </summary>
    private static readonly IReadOnlyList<string> MovementKeys =
    [
        SettingsStore.Key.Preset, SettingsStore.Key.CustomSitMinutes, SettingsStore.Key.MicroEnabled,
        SettingsStore.Key.WorkingHours, SettingsStore.Key.Equipment, SettingsStore.Key.DifficultyCap,
        SettingsStore.Key.ExcludedMovementIds, SettingsStore.Key.Focus, SettingsStore.Key.WallAvailable,
        SettingsStore.Key.FloorAvailable, SettingsStore.Key.StairsAvailable,
    ];

    private static readonly IReadOnlyList<string> StrengthKeys =
    [
        SettingsStore.Key.StrengthSetUp, SettingsStore.Key.StrengthEquipment,
        SettingsStore.Key.StrengthSolidWallNearby, SettingsStore.Key.StrengthBreaksPerDay,
        SettingsStore.Key.StrengthDifficultyCap, SettingsStore.Key.StrengthFocus,
        SettingsStore.Key.StrengthExcludedIds,
    ];

    private static SettingsViewModel MakeViewModel(
        InMemorySettingsBackend? suite = null,
        Action<ModeSwitchAction>? onModeAction = null) =>
        new(
            new SettingsStore(suite ?? ScratchSettings.Make()),
            RoutineTestSupport.Library,
            launchAtLogin: new FakeLaunchAtLogin(),
            onModeAction: onModeAction ?? (_ => { }));

    // The mode

    [Fact]
    public void testAFreshInstallIsInMovementModeAndStrengthPersists()
    {
        var suite = ScratchSettings.Make();
        var settings = new SettingsStore(suite);
        Assert.Equal(BreakMode.Movement, settings.Mode);
        Assert.True(suite.Read(SettingsStore.Key.Mode) is null, "nothing is stored until the mode changes");
        Assert.False(settings.StrengthSetUp);

        settings.Mode = BreakMode.Strength;
        Assert.Equal(BreakMode.Strength, new SettingsStore(suite).Mode);
    }

    [Fact]
    public void testAnUnknownStoredModeReadsAsMovement()
    {
        var suite = ScratchSettings.Make();
        suite.Write(SettingsStore.Key.Mode, JsonValue.Create("hundreds"));
        Assert.Equal(BreakMode.Movement, new SettingsStore(suite).Mode);
    }

    [Fact]
    public void testStrengthDefaultsAndRelaunch()
    {
        var suite = ScratchSettings.Make();
        var settings = new SettingsStore(suite);
        Assert.Empty(settings.StrengthEquipment);
        Assert.True(settings.StrengthSolidWallNearby);
        Assert.Equal(3, settings.StrengthBreaksPerDay);
        Assert.Equal(1, settings.StrengthDifficultyCap);
        Assert.Equal(StrengthFocus.None, settings.StrengthFocus);
        Assert.Empty(settings.StrengthExcludedIds);

        settings.StrengthSetUp = true;
        settings.StrengthEquipment = new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell };
        settings.StrengthSolidWallNearby = false;
        settings.StrengthBreaksPerDay = 2;
        settings.StrengthDifficultyCap = 3;
        settings.StrengthFocus = StrengthFocus.MoreArms;
        settings.StrengthExcludedIds = new HashSet<string>(StringComparer.Ordinal) { "SQT-01" };

        var relaunched = new SettingsStore(suite);
        Assert.True(relaunched.StrengthSetUp);
        Assert.True(relaunched.StrengthEquipment.SetEquals([StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell]));
        Assert.False(relaunched.StrengthSolidWallNearby);
        Assert.Equal(2, relaunched.StrengthBreaksPerDay);
        Assert.Equal(3, relaunched.StrengthDifficultyCap);
        Assert.Equal(StrengthFocus.MoreArms, relaunched.StrengthFocus);
        Assert.True(relaunched.StrengthExcludedIds.SetEquals(["SQT-01"]));
    }

    [Fact]
    public void testAStoredBreaksCountOutsideTheRangeIsClamped()
    {
        var suite = ScratchSettings.Make();
        suite.Write(SettingsStore.Key.StrengthBreaksPerDay, JsonValue.Create(9));
        Assert.Equal(4, new SettingsStore(suite).StrengthBreaksPerDay);
    }

    // The two modes' settings are separate

    [Fact]
    public void testChangingEveryStrengthSettingLeavesMovementSettingsAlone()
    {
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite);
        var settings = viewModel.Settings;
        SetMovementSettingsAwayFromDefaults(settings);
        var movementBefore = MovementValuesOf(settings);
        var movementKeysBefore = Stored(MovementKeys, suite);

        viewModel.ToggleStrengthEquipment(StrengthEquipment.Dumbbells);
        viewModel.ToggleStrengthEquipment(StrengthEquipment.Kettlebell);
        viewModel.SetStrengthSolidWallNearby(false);
        viewModel.SetStrengthBreaksPerDay(1);
        viewModel.SetStrengthDifficultyCap(2);
        viewModel.SetStrengthFocus(StrengthFocus.MoreBackAndShoulders);
        viewModel.SetStrengthExcluded("PSH-01", true);
        viewModel.ConfirmStrengthSetup(new StrengthSetupChoices { Equipment = new HashSet<StrengthEquipment> { StrengthEquipment.Kettlebell } });

        Assert.Equal(movementBefore, MovementValuesOf(settings));
        Assert.Equal(movementBefore, MovementValuesOf(new SettingsStore(suite)));
        Assert.Equal(movementKeysBefore, Stored(MovementKeys, suite));
    }

    [Fact]
    public void testChangingEveryMovementSettingLeavesStrengthSettingsAlone()
    {
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite);
        var settings = viewModel.Settings;
        viewModel.ConfirmStrengthSetup(new StrengthSetupChoices
        {
            Equipment = new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells },
            SolidWallNearby = false,
            BreaksPerDay = 4,
            DifficultyCap = 2,
        });
        viewModel.SetStrengthFocus(StrengthFocus.MoreCore);
        viewModel.SetStrengthExcluded("HNG-02", true);
        var strengthBefore = StrengthValuesOf(settings);
        var strengthKeysBefore = Stored(StrengthKeys, suite);

        viewModel.ToggleEquipment(Equipment.Band);
        viewModel.ToggleEquipment(Equipment.Ball);
        viewModel.SetWallAvailable(false);
        viewModel.SetFloorAvailable(false);
        viewModel.SetStairsAvailable(false);
        viewModel.SetDifficultyCap(3);
        viewModel.SetFocus(Focus.MoreHips);
        viewModel.SetExcluded("FLX-01", true);
        viewModel.SetPreset(PresetId.Custom);
        viewModel.SetCustomMinutes(75);
        viewModel.SetMicroEnabled(false);
        var hours = WorkingHours.Standard;
        hours.SetDay(6, new DayHours(Enabled: true, StartMinutes: 10 * 60, EndMinutes: 14 * 60));
        settings.WorkingHours = hours;

        Assert.Equal(strengthBefore, StrengthValuesOf(settings));
        Assert.Equal(strengthBefore, StrengthValuesOf(new SettingsStore(suite)));
        Assert.Equal(strengthKeysBefore, Stored(StrengthKeys, suite));
    }

    // The option tables

    [Fact]
    public void testStrengthOptionsAreTheAgreedOnes()
    {
        Assert.Equal(
            new List<string> { "None", "More legs and glutes", "More back and shoulders", "More core", "More arms" },
            SettingsViewModel.StrengthFocusOptions.Select(option => option.Label).ToList());
        Assert.Equal(new List<int> { 1, 2, 3, 4 }, SettingsViewModel.StrengthBreaksOptions.Select(option => option.Value).ToList());
        Assert.Equal(3, SettingsStore.StrengthBreaksDefault);
        Assert.Equal(3, new SettingsStore(ScratchSettings.Make()).StrengthBreaksPerDay);
        Assert.Equal(1, new SettingsStore(ScratchSettings.Make()).StrengthDifficultyCap);
        Assert.Equal(1, new StrengthSetupChoices().DifficultyCap);
        Assert.Equal(3, new StrengthSetupChoices().BreaksPerDay);
        Assert.Equal(
            new List<string> { "Dumbbells", "Kettlebell" },
            SettingsViewModel.StrengthEquipmentOptions.Select(item => item.DisplayName()).ToList());
        Assert.Equal(
            new List<string> { "Movement", "Strength" },
            SettingsViewModel.ModeOptions.Select(definition => definition.DisplayName).ToList());
    }

    // The first switch

    [Fact]
    public void testTheFirstStrengthRequestOpensTheSetupAndKeepsMovement()
    {
        var actions = new List<ModeSwitchAction>();
        var viewModel = MakeViewModel(onModeAction: actions.Add);

        viewModel.RequestMode(BreakMode.Strength);

        Assert.Equal(BreakMode.Movement, viewModel.Settings.Mode);
        Assert.False(viewModel.Settings.StrengthSetUp);
        Assert.Equal(new List<ModeSwitchAction> { ModeSwitchAction.OpenSetup(BreakMode.Strength) }, actions);
    }

    [Fact]
    public void testConfirmingTheSetupWithNoEquipmentSwitchesToStrength()
    {
        var actions = new List<ModeSwitchAction>();
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite, actions.Add);
        viewModel.RequestMode(BreakMode.Strength);

        viewModel.ConfirmStrengthSetup(new StrengthSetupChoices
        {
            Equipment = new HashSet<StrengthEquipment>(),
            SolidWallNearby = false,
            BreaksPerDay = 2,
        });

        var settings = new SettingsStore(suite);
        Assert.Equal(BreakMode.Strength, settings.Mode);
        Assert.True(settings.StrengthSetUp);
        Assert.Empty(settings.StrengthEquipment);
        Assert.False(settings.StrengthSolidWallNearby);
        Assert.Equal(2, settings.StrengthBreaksPerDay);
        Assert.Equal(1, settings.StrengthDifficultyCap);
        Assert.Single(actions);
    }

    [Fact]
    public void testNotNowLeavesTheModeAndFlagUnchanged()
    {
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite);
        var keys = StrengthKeys.Append(SettingsStore.Key.Mode).ToList();
        var keysBefore = Stored(keys, suite);

        viewModel.RequestMode(BreakMode.Strength);
        viewModel.DeclineStrengthSetup();

        Assert.Equal(BreakMode.Movement, viewModel.Settings.Mode);
        Assert.False(viewModel.Settings.StrengthSetUp);
        Assert.Equal(keysBefore, Stored(keys, suite));
    }

    [Fact]
    public void testOnceSetUpARequestSwitchesStraightAway()
    {
        var actions = new List<ModeSwitchAction>();
        var changes = 0;
        var suite = ScratchSettings.Make();
        _ = new SettingsStore(suite) { StrengthSetUp = true };
        var viewModel = new SettingsViewModel(
            new SettingsStore(suite),
            RoutineTestSupport.Library,
            launchAtLogin: new FakeLaunchAtLogin(),
            onModeAction: actions.Add,
            onChange: () => changes += 1);

        viewModel.RequestMode(BreakMode.Strength);
        Assert.Equal(BreakMode.Strength, viewModel.Settings.Mode);
        viewModel.RequestMode(BreakMode.Movement);
        Assert.Equal(BreakMode.Movement, viewModel.Settings.Mode);
        viewModel.RequestMode(BreakMode.Strength);

        Assert.Equal(BreakMode.Strength, viewModel.Settings.Mode);
        Assert.Equal(BreakMode.Strength, new SettingsStore(suite).Mode);
        Assert.Empty(actions);
        Assert.True(changes == 3, "every switch reaches the coordinator");
    }

    [Fact]
    public void testSwitchingBackToMovementNeverNeedsASetup()
    {
        var suite = ScratchSettings.Make();
        var settings = new SettingsStore(suite)
        {
            Mode = BreakMode.Strength,
        };
        Assert.Null(ModeSwitch.Request(BreakMode.Movement, settings));
        Assert.Equal(BreakMode.Movement, settings.Mode);
    }

    // Helpers

    private static void SetMovementSettingsAwayFromDefaults(SettingsStore settings)
    {
        settings.Preset = PresetId.EightyFiveFive;
        settings.CustomSitMinutes = 70;
        settings.MicroEnabled = false;
        var hours = WorkingHours.Standard;
        hours.SetDay(5, new DayHours(Enabled: true, StartMinutes: 9 * 60, EndMinutes: 12 * 60));
        settings.WorkingHours = hours;
        settings.Equipment = new HashSet<Equipment> { Equipment.Band, Equipment.FoamRoller };
        settings.DifficultyCap = 3;
        settings.ExcludedMovementIds = new HashSet<string>(StringComparer.Ordinal) { "FLX-01", "STR-09" };
        settings.Focus = Focus.MoreCore;
        settings.WallAvailable = false;
        settings.FloorAvailable = false;
        settings.StairsAvailable = false;
    }

    private static string Sorted(IEnumerable<string> values) =>
        string.Join(",", values.Order(StringComparer.Ordinal));

    private static MovementValues MovementValuesOf(SettingsStore settings) =>
        new(
            settings.Preset, settings.CustomSitMinutes,
            settings.MicroEnabled, settings.WorkingHours,
            Sorted(settings.Equipment.Select(item => RawValues.Of(item))), settings.DifficultyCap,
            Sorted(settings.ExcludedMovementIds), settings.Focus,
            settings.WallAvailable, settings.FloorAvailable, settings.StairsAvailable);

    private static StrengthValues StrengthValuesOf(SettingsStore settings) =>
        new(
            settings.StrengthSetUp, Sorted(settings.StrengthEquipment.Select(item => RawValues.Of(item))),
            settings.StrengthSolidWallNearby, settings.StrengthBreaksPerDay,
            settings.StrengthDifficultyCap, settings.StrengthFocus,
            Sorted(settings.StrengthExcludedIds));

    /// <summary>
    /// The raw stored values, as JSON text, so a key that is written with a different value, added
    /// or removed shows up as a change even when the property reads the same.
    /// </summary>
    private static SortedDictionary<string, string> Stored(IEnumerable<string> keys, InMemorySettingsBackend suite)
    {
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            if (suite.Read(key) is { } value)
            {
                values[key] = value.ToJsonString();
            }
        }
        return values;
    }
}
