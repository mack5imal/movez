using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Settings;
using Movez.Core.Tests.Library;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Settings;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.UI.Settings;

/// <summary>
/// The Strength parts of the settings window: the STRENGTH section, the strength library browser
/// and the first-switch setup sheet. The sheet's copy test needs the WPF views, so it is ported in
/// <c>Movez.App.Tests.Settings.StrengthSettingsWindowTests</c>.
/// </summary>
public sealed class StrengthSettingsWindowTests
{
    private static readonly HashSet<string> StrengthKeys = new(StringComparer.Ordinal)
    {
        SettingsStore.Key.StrengthSetUp, SettingsStore.Key.StrengthEquipment,
        SettingsStore.Key.StrengthSolidWallNearby, SettingsStore.Key.StrengthBreaksPerDay,
        SettingsStore.Key.StrengthDifficultyCap, SettingsStore.Key.StrengthFocus,
        SettingsStore.Key.StrengthExcludedIds,
    };

    private static StrengthLibrary Strength => TestLibraries.BundledStrength;

    private static SettingsViewModel MakeViewModel(InMemorySettingsBackend? suite = null, Action<ModeSwitchAction>? onModeAction = null) =>
        new(
            new SettingsStore(suite ?? ScratchSettings.Make()),
            RoutineTestSupport.Library,
            Strength,
            new FakeLaunchAtLogin(),
            onModeAction: onModeAction ?? (_ => { }));

    /// <summary>The keys whose stored value differs between two reads of the suite.</summary>
    private static HashSet<string> ChangedKeys(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        var keys = new HashSet<string>(before.Keys, StringComparer.Ordinal);
        keys.UnionWith(after.Keys);
        keys.RemoveWhere(key =>
            before.TryGetValue(key, out var lhs) == after.TryGetValue(key, out var rhs) && lhs == rhs);
        return keys;
    }

    // Changes made outside the window

    /// <summary>
    /// The menu bar's mode row writes straight to the shared store, so an open Settings window
    /// must hear about it to swap MOVEMENTS for STRENGTH and move the MODE control.
    /// </summary>
    [Fact]
    public void testAModeChangeMadeOnTheStoreRepublishesTheViewModel()
    {
        var viewModel = MakeViewModel();
        var published = 0;
        viewModel.PropertyChanged += (_, _) => published += 1;

        viewModel.Settings.Mode = BreakMode.Strength;

        Assert.True(published > 0);
    }

    // The STRENGTH section

    [Fact]
    public void testEveryStrengthSectionControlWritesOnlyStrengthKeys()
    {
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite);
        viewModel.Settings.StrengthSetUp = true;
        viewModel.Settings.Mode = BreakMode.Strength;
        var before = suite.DictionaryRepresentation();

        // The section's controls, in the order it draws them.
        viewModel.ToggleStrengthEquipment(StrengthEquipment.Dumbbells);
        viewModel.ToggleStrengthEquipment(StrengthEquipment.Kettlebell);
        viewModel.SetStrengthSolidWallNearby(false);
        viewModel.SetStrengthBreaksPerDay(4);
        viewModel.SetStrengthDifficultyCap(3);
        viewModel.SetStrengthFocus(StrengthFocus.MoreArms);
        var first = Strength.Movements[0].Id;
        viewModel.SetStrengthExcluded(first, true);

        var changed = ChangedKeys(before, suite.DictionaryRepresentation());
        Assert.NotEmpty(changed);
        Assert.True(changed.IsSubsetOf(StrengthKeys), $"wrote {string.Join(", ", changed.Except(StrengthKeys))}");
        Assert.Equal("1 excluded", viewModel.StrengthExcludedLine);
    }

    [Fact]
    public void testTheModeSectionShowsTheChosenModesGroup()
    {
        var viewModel = MakeViewModel();
        Assert.Equal(ModeSettingsGroup.Movements, viewModel.Settings.Mode.Definition().SettingsGroup);
        viewModel.Settings.StrengthSetUp = true;
        viewModel.RequestMode(RawValues.Of(BreakMode.Strength));
        Assert.Equal(ModeSettingsGroup.Strength, viewModel.Settings.Mode.Definition().SettingsGroup);
        viewModel.RequestMode("not a mode");
        Assert.Equal(BreakMode.Strength, viewModel.Settings.Mode);
    }

    // The strength library browser

    [Fact]
    public void testTheBrowserListsTheWholeStrengthLibraryUnderItsOwnBuckets()
    {
        var viewModel = MakeViewModel();
        viewModel.OpenStrengthLibrary();

        Assert.Equal(SettingsViewModel.Sheet.ModeLibrary, viewModel.OpenSheet);
        Assert.Equal(151, viewModel.MatchingStrengthMovements().Count);
        Assert.Equal("151 shown", viewModel.StrengthShownLine);
        var chips = new List<string> { "All" };
        chips.AddRange(viewModel.StrengthBucketChips.Select(chip => RawValues.Of(chip.Bucket)));
        Assert.Equal(["All", "SQT", "HNG", "PSH", "PUL", "BIC", "TRI", "COR", "ACC", "END"], chips);
        // The design drew WRM and LEG; the library has no such buckets (SPEC reconciliation 10).
        Assert.DoesNotContain("WRM", chips);
        Assert.DoesNotContain("LEG", chips);
        Assert.Equal(
            Strength.Buckets.Select(bucket => bucket.Name),
            viewModel.StrengthBucketChips.Select(chip => chip.Name));
    }

    [Fact]
    public void testTheBucketChipAndSearchNarrowTheList()
    {
        var viewModel = MakeViewModel();
        var library = Strength;
        viewModel.StrengthLibraryBucket = StrengthBucket.End;
        Assert.Equal(library.MovementsIn(StrengthBucket.End).Count, viewModel.MatchingStrengthMovements().Count);
        Assert.All(viewModel.MatchingStrengthMovements(), movement => Assert.Equal(StrengthBucket.End, movement.Bucket));

        viewModel.StrengthLibraryBucket = null;
        var target = library.Movements[3];
        viewModel.LibrarySearch = target.Id.ToLowerInvariant();
        Assert.Equal([target.Id], viewModel.MatchingStrengthMovements().Select(movement => movement.Id));
    }

    [Fact]
    public void testARowsToggleExcludesTheMoveAndItsMetaComesFromTheLibrary()
    {
        var viewModel = MakeViewModel();
        var library = Strength;
        var loaded = library.Movements.FirstOrDefault(movement => movement.Equipment.Count == 2);
        Assert.NotNull(loaded);
        var bucketName = library.Buckets.FirstOrDefault(bucket => bucket.Id == loaded.Bucket)?.Name;
        Assert.NotNull(bucketName);

        Assert.StartsWith($"{bucketName} · Diff {loaded.Difficulty} · ", viewModel.StrengthMeta(loaded), StringComparison.Ordinal);
        Assert.Contains("dumbbell or kettlebell", viewModel.StrengthMeta(loaded), StringComparison.Ordinal);
        var perSide = library.Movements.FirstOrDefault(movement => movement.PerSide);
        Assert.NotNull(perSide);
        Assert.Contains(" · /side", viewModel.StrengthMeta(perSide), StringComparison.Ordinal);
        var micro = library.Movements.FirstOrDefault(movement => movement.MicroEligible);
        Assert.NotNull(micro);
        Assert.EndsWith(" · micro", viewModel.StrengthMeta(micro), StringComparison.Ordinal);
        var bodyweight = library.Movements.FirstOrDefault(movement => movement.IsBodyweight && !movement.PerSide && !movement.MicroEligible);
        Assert.NotNull(bodyweight);
        var bodyweightName = viewModel.StrengthBucketName(bodyweight.Bucket);
        Assert.Equal($"{bodyweightName} · Diff {bodyweight.Difficulty}", viewModel.StrengthMeta(bodyweight));

        viewModel.SetStrengthExcluded(loaded.Id, true);
        Assert.True(viewModel.IsStrengthExcluded(loaded.Id));
        Assert.True(viewModel.Settings.ExcludedMovementIds.Count == 0, "the movement exclusions are untouched");
        viewModel.SetStrengthExcluded(loaded.Id, false);
        Assert.False(viewModel.IsStrengthExcluded(loaded.Id));
    }

    // The first-switch sheet

    [Fact]
    public void testTheFirstRequestOpensTheSheetAtTheAgreedDefaults()
    {
        var actions = new List<ModeSwitchAction>();
        var viewModel = MakeViewModel(onModeAction: actions.Add);
        viewModel.StrengthSetupDraft = viewModel.StrengthSetupDraft with { BreaksPerDay = 1 };

        viewModel.RequestMode(BreakMode.Strength);

        Assert.Equal(SettingsViewModel.Sheet.ModeSetup, viewModel.OpenSheet);
        Assert.Equal([ModeSwitchAction.OpenSetup(BreakMode.Strength)], actions);
        Assert.Equal(BreakMode.Movement, viewModel.Settings.Mode);
        Assert.True(viewModel.StrengthSetupDraft.DifficultyCap == 1, "Beginner");
        Assert.Equal(3, viewModel.StrengthSetupDraft.BreaksPerDay);
        Assert.Empty(viewModel.StrengthSetupDraft.Equipment);
        Assert.True(viewModel.StrengthSetupDraft.SolidWallNearby);
    }

    [Fact]
    public void testSwitchToStrengthIsEnabledWithNothingTickedAndSavesTheChoices()
    {
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite);
        viewModel.RequestMode(BreakMode.Strength);
        Assert.True(SettingsViewModel.StrengthSetupCanConfirm, "allowed with nothing ticked");

        viewModel.StrengthSetupDraft = viewModel.StrengthSetupDraft with { SolidWallNearby = false, BreaksPerDay = 2, DifficultyCap = 2 };
        viewModel.ConfirmStrengthSetupSheet();

        Assert.Null(viewModel.OpenSheet);
        var settings = new SettingsStore(suite);
        Assert.Equal(BreakMode.Strength, settings.Mode);
        Assert.True(settings.StrengthSetUp);
        Assert.Empty(settings.StrengthEquipment);
        Assert.False(settings.StrengthSolidWallNearby);
        Assert.Equal(2, settings.StrengthBreaksPerDay);
        Assert.Equal(2, settings.StrengthDifficultyCap);
    }

    [Fact]
    public void testTickedEquipmentIsSavedOnlyOnConfirm()
    {
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite);
        viewModel.RequestMode(BreakMode.Strength);
        viewModel.ToggleSetupEquipment(StrengthEquipment.Kettlebell);
        viewModel.ToggleSetupEquipment(StrengthEquipment.Dumbbells);
        viewModel.ToggleSetupEquipment(StrengthEquipment.Dumbbells);
        Assert.True(viewModel.Settings.StrengthEquipment.Count == 0, "a draft until Switch to Strength");

        viewModel.ConfirmStrengthSetupSheet();
        Assert.Equal([StrengthEquipment.Kettlebell], new SettingsStore(suite).StrengthEquipment);
    }

    [Fact]
    public void testNotNowClosesTheSheetAndChangesNothing()
    {
        var suite = ScratchSettings.Make();
        var viewModel = MakeViewModel(suite);
        viewModel.RequestMode(BreakMode.Strength);
        viewModel.ToggleSetupEquipment(StrengthEquipment.Dumbbells);
        viewModel.StrengthSetupDraft = viewModel.StrengthSetupDraft with { BreaksPerDay = 4 };
        var before = suite.DictionaryRepresentation();

        viewModel.DeclineStrengthSetup();

        Assert.Null(viewModel.OpenSheet);
        Assert.Empty(ChangedKeys(before, suite.DictionaryRepresentation()));
        Assert.Equal(BreakMode.Movement, viewModel.Settings.Mode);
        Assert.False(viewModel.Settings.StrengthSetUp);
    }

    [Fact]
    public void testASetupRequestFromTheDropdownOpensTheSheet()
    {
        var viewModel = MakeViewModel();
        viewModel.Show(ModeSwitchAction.OpenSetup(BreakMode.Strength));
        Assert.Equal(SettingsViewModel.Sheet.ModeSetup, viewModel.OpenSheet);
        viewModel.DeclineStrengthSetup();
        viewModel.Show(ModeSwitchAction.OpenSetup(BreakMode.Movement));
        Assert.True(viewModel.OpenSheet is null, "only Strength has a setup sheet");
    }
}
