using System.Reflection;
using System.Text.RegularExpressions;
using Movez.Core.Audio;
using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Settings;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.UI.Settings;

/// <summary>The settings window's view model: every control the Movement sections draw.</summary>
public sealed class SettingsWindowTests
{
    private static MovementLibrary Library => RoutineTestSupport.Library;

    private static SettingsViewModel MakeViewModel(FakeLaunchAtLogin? launchAtLogin = null, Action? onChange = null) =>
        new(
            new SettingsStore(ScratchSettings.Make()),
            Library,
            launchAtLogin: launchAtLogin ?? new FakeLaunchAtLogin(),
            onChange: onChange ?? (() => { }));

    // Preset and the custom stepper

    [Fact]
    public void testCustomShowsItsStepperAndTheStepperStaysOnTheLadder()
    {
        var viewModel = MakeViewModel();
        Assert.Equal(PresetId.FiftyFiveFive, viewModel.Settings.Preset);

        viewModel.SetPreset(PresetId.Custom);
        Assert.Equal(PresetId.Custom, viewModel.Settings.Preset);
        Assert.Equal("45 min", viewModel.CustomSitLabel);

        viewModel.StepCustomMinutes(1);
        Assert.Equal(50, viewModel.Settings.CustomSitMinutes);
        viewModel.StepCustomMinutes(-3);
        Assert.Equal(35, viewModel.Settings.CustomSitMinutes);

        viewModel.SetCustomMinutes(7);
        Assert.True(viewModel.Settings.CustomSitMinutes == 15, "the ladder starts at 15");
        viewModel.SetCustomMinutes(500);
        Assert.True(viewModel.Settings.CustomSitMinutes == 120, "and stops at 120");
        viewModel.SetCustomMinutes(63);
        Assert.True(viewModel.Settings.CustomSitMinutes == 60, "in steps of five");
    }

    [Fact]
    public void testTheMicroToggleIsHiddenForBoutsTooShortToNeedIt()
    {
        var viewModel = MakeViewModel();
        Assert.True(viewModel.Settings.MicroToggleAvailable, "55/5");

        viewModel.SetPreset(PresetId.TwentyFiveFive);
        Assert.False(viewModel.Settings.MicroToggleAvailable, "a 25-minute bout is already short");

        viewModel.SetPreset(PresetId.Custom);
        viewModel.SetCustomMinutes(40);
        Assert.False(viewModel.Settings.MicroToggleAvailable);
        viewModel.SetCustomMinutes(45);
        Assert.True(viewModel.Settings.MicroToggleAvailable);
    }

    // Working hours

    [Fact]
    public void testWorkingHoursSummarisesAndRefusesABackwardsDay()
    {
        var viewModel = MakeViewModel();
        Assert.Equal("Mon–Fri · 9:00–18:00", viewModel.WorkingHoursSummary);

        viewModel.BeginEditingHours();
        Assert.Equal(SettingsViewModel.Sheet.WorkingHours, viewModel.OpenSheet);

        // Days is indexed by weekday − 1, so Sunday is 0 and Friday is 5.
        var draft = viewModel.HoursDraft;
        draft.SetDay(5, draft.Days[5] with { EndMinutes = 13 * 60 });
        viewModel.HoursDraft = draft;
        viewModel.ApplyHours();
        Assert.Null(viewModel.HoursError);
        Assert.Null(viewModel.OpenSheet);
        Assert.Equal("Mon–Thu · 9:00–18:00, Fri · 9:00–13:00", viewModel.WorkingHoursSummary);
    }

    [Fact]
    public void testABackwardsDayShowsTheRuleAndChangesNothing()
    {
        var viewModel = MakeViewModel();
        var before = viewModel.Settings.WorkingHours;

        viewModel.BeginEditingHours();
        var draft = viewModel.HoursDraft;
        draft.SetDay(5, draft.Days[5] with { StartMinutes = 18 * 60, EndMinutes = 9 * 60 });
        viewModel.HoursDraft = draft;
        viewModel.ApplyHours();

        Assert.Equal("End must be after start (Fri)", viewModel.HoursError);
        Assert.True(viewModel.OpenSheet == SettingsViewModel.Sheet.WorkingHours, "the sheet stays open on a refusal");
        Assert.Equal(before, viewModel.Settings.WorkingHours);
    }

    // Movements

    [Fact]
    public void testEquipmentChipsAreTheFourTheIntakeSettled()
    {
        Assert.Equal(
            ["Band", "Kettlebell or dumbbell", "Roller", "Ball"],
            SettingsViewModel.EquipmentOptions.Select(item => item.DisplayName()));
        Assert.Equal(
            ["band", "kettlebell_or_dumbbell", "foam_roller", "ball"],
            SettingsViewModel.EquipmentOptions.Select(item => RawValues.Of(item)));
    }

    [Fact]
    public void testTogglingAChipAddsAndRemovesIt()
    {
        var viewModel = MakeViewModel();
        Assert.Empty(viewModel.Settings.Equipment);

        viewModel.ToggleEquipment(Equipment.Band);
        Assert.Equal([Equipment.Band], viewModel.Settings.Equipment);
        viewModel.ToggleEquipment(Equipment.Band);
        Assert.Empty(viewModel.Settings.Equipment);
    }

    [Fact]
    public void testDifficultySegmentsAreTheThreeCaps()
    {
        Assert.Equal([1, 2, 3], SettingsViewModel.DifficultyOptions.Select(option => option.Value));
        Assert.Equal(["Beginner", "Moderate", "Advanced"], SettingsViewModel.DifficultyOptions.Select(option => option.Label));
    }

    /// <summary>Every focus is a body region. "More balance" went when balance joined every break.</summary>
    [Fact]
    public void testFocusOptionsAreExactlyTheSix()
    {
        Assert.Equal(
            ["None", "More upper back", "More hips", "More neck and shoulders", "More hands and eyes", "More core"],
            SettingsViewModel.FocusOptions.Select(option => option.Label));
        Assert.Equal(
            [Focus.None, Focus.MoreUpperBack, Focus.MoreHips, Focus.MoreNeckShoulders, Focus.MoreHandsEyes, Focus.MoreCore],
            SettingsViewModel.FocusOptions.Select(option => option.Value));
    }

    // The library browser

    [Fact]
    public void testSearchFindsEveryHipAndNothingElse()
    {
        var viewModel = MakeViewModel();
        viewModel.LibrarySearch = "HIP";
        var found = viewModel.MatchingMovements();

        Assert.NotEmpty(found);
        foreach (var movement in found)
        {
            Assert.True(
                movement.Name.ToLowerInvariant().Contains("hip", StringComparison.Ordinal)
                    || movement.Id.ToLowerInvariant().Contains("hip", StringComparison.Ordinal),
                movement.Name);
        }
        var expected = Library.Movements.Where(movement =>
            movement.Name.ToLowerInvariant().Contains("hip", StringComparison.Ordinal)
                || movement.Id.ToLowerInvariant().Contains("hip", StringComparison.Ordinal));
        Assert.True(
            found.Select(movement => movement.Id).SequenceEqual(expected.Select(movement => movement.Id)),
            "case-insensitive, and nothing missed");
    }

    [Fact]
    public void testTheBucketFilterNarrowsTheSearch()
    {
        var viewModel = MakeViewModel();
        viewModel.LibrarySearch = "hip";
        viewModel.LibraryBucket = Bucket.Flx;
        Assert.All(viewModel.MatchingMovements(), movement => Assert.Equal(Bucket.Flx, movement.Bucket));
    }

    [Fact]
    public void testExcludingAMovementCountsItAndKeepsItOutOfEveryRoutine()
    {
        var viewModel = MakeViewModel();
        Assert.Equal("0 excluded", viewModel.ExcludedLine);

        viewModel.SetExcluded("CIR-02", true);
        Assert.Equal("1 excluded", viewModel.ExcludedLine);
        Assert.Contains("CIR-02", viewModel.Settings.ExcludedMovementIds);

        var context = new RoutineContext { Excluded = viewModel.Settings.ExcludedMovementIds };
        var routine = RoutineTestSupport.Builder.Build(context);
        Assert.DoesNotContain("CIR-02", routine.MovementIds);

        viewModel.SetExcluded("CIR-02", false);
        Assert.Equal("0 excluded", viewModel.ExcludedLine);
    }

    // Staying out of the way

    [Fact]
    public void testAwayThresholdIsClampedToTheOfferedRange()
    {
        var viewModel = MakeViewModel();
        Assert.Equal(Enumerable.Range(2, 9), SettingsViewModel.AwayOptions.Select(option => option.Value));
        Assert.Equal("2 min", SettingsViewModel.AwayOptions[0].Label);

        viewModel.SetAwayMinutes(7);
        Assert.Equal(7, viewModel.Settings.AwayThresholdMinutes);
        Assert.Equal(420, viewModel.Settings.SchedulerConfig.AwayThresholdSeconds);

        viewModel.SetAwayMinutes(30);
        Assert.Equal(10, viewModel.Settings.AwayThresholdMinutes);
        viewModel.SetAwayMinutes(0);
        Assert.Equal(2, viewModel.Settings.AwayThresholdMinutes);
    }

    [Fact]
    public void testExceptionsAreAddedOnceAndCountedInWords()
    {
        var viewModel = MakeViewModel();
        Assert.Equal("0 exceptions", viewModel.ExceptionsLine);

        viewModel.AddException("com.apple.iWork.Keynote");
        Assert.Equal("1 exception", viewModel.ExceptionsLine);
        viewModel.AddException("com.apple.iWork.Keynote");
        Assert.True(viewModel.Settings.FullscreenExceptions.Count == 1, "no duplicates");
        viewModel.AddException("");
        Assert.True(viewModel.Settings.FullscreenExceptions.Count == 1, "and no empty entry");

        viewModel.AddException("us.zoom.xos");
        Assert.Equal("2 exceptions", viewModel.ExceptionsLine);
        viewModel.RemoveException("us.zoom.xos");
        Assert.Equal(["com.apple.iWork.Keynote"], viewModel.Settings.FullscreenExceptions);
    }

    // General

    [Fact]
    public void testSoundsOffMeansNothingIsPlayed()
    {
        var viewModel = MakeViewModel();
        var recorder = new RecordingChimePlayer();
        var settings = viewModel.Settings;
        var player = new GatedChimePlayer(recorder, () => settings.SoundsEnabled);

        player.Play(Chime.HeadsUp);
        Assert.Equal([Chime.HeadsUp], recorder.Played);

        viewModel.SetSounds(false);
        player.Play(Chime.Completion);
        Assert.True(recorder.Played.SequenceEqual([Chime.HeadsUp]), "the toggle is read at play time");
    }

    [Fact]
    public void testLaunchAtLoginRegistersAndSurfacesARefusal()
    {
        var service = new FakeLaunchAtLogin();
        var viewModel = MakeViewModel(launchAtLogin: service);

        viewModel.SetLaunchAtLogin(true);
        Assert.Equal([true], service.Calls);
        Assert.True(viewModel.Settings.LaunchAtLogin);
        Assert.Null(viewModel.LaunchAtLoginError);

        service.Failure = LaunchAtLoginException.Refused;
        viewModel.SetLaunchAtLogin(false);
        Assert.Equal("macOS refused the login item", viewModel.LaunchAtLoginError);
        Assert.True(viewModel.Settings.LaunchAtLogin, "the toggle follows the system, not the tap");
    }

    /// <summary>
    /// The installed app's version and build, read from the Movez assembly as the Mac reads its
    /// Info.plist: the core and the app are built with the same version and build number.
    /// </summary>
    private static (string Version, string Build) InstalledVersion()
    {
        var version = typeof(SettingsViewModel).Assembly.GetName().Version;
        return version is null
            ? ("", "")
            : ($"{version.Major}.{version.Minor}.{version.Build}", version.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void testTheFooterSaysWhatIsInstalled()
    {
        var viewModel = MakeViewModel();
        var (version, build) = InstalledVersion();
        Assert.Equal(
            $"Movez {version} ({build}) · library v{viewModel.Library.Version} · {viewModel.Library.Movements.Count} movements",
            viewModel.VersionLine);
    }

    [Fact]
    public void testTheFooterIsBuiltFromWhatItIsGiven()
    {
        var library = LibraryLoader.LoadBundled();
        var line = SettingsViewModel.VersionLineFor(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [SettingsViewModel.ShortVersionKey] = "0.7.2",
                [SettingsViewModel.BuildKey] = "51",
            },
            library);
        Assert.Equal($"Movez 0.7.2 (51) · library v{library.Version} · {library.Movements.Count} movements", line);
    }

    /// <summary>
    /// The version is set once in Directory.Build.props and the build number is stamped from the
    /// commit count; neither should ever reach the app as a placeholder.
    /// </summary>
    [Fact]
    public void testTheAppVersionIsPreReleaseSemverAndTheBuildNumberIsStamped()
    {
        var (version, build) = InstalledVersion();
        Assert.True(Regex.IsMatch(version, @"^0\.\d+\.\d+$"), version);
        var informational = typeof(SettingsViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        Assert.StartsWith(version, informational, StringComparison.Ordinal);
        Assert.True(int.Parse(build, System.Globalization.CultureInfo.InvariantCulture) > 1, "the build number should be the commit count");
    }

    // Every write reaches the scheduler

    [Fact]
    public void testEverySettingAsksTheSchedulerToRePlan()
    {
        var changes = 0;
        var viewModel = MakeViewModel(onChange: () => changes += 1);

        viewModel.SetPreset(PresetId.EightyFiveFive);
        viewModel.SetMicroEnabled(false);
        viewModel.ToggleEquipment(Equipment.Ball);
        viewModel.SetDifficultyCap(3);
        viewModel.SetFocus(Focus.MoreHips);
        viewModel.SetExcluded("BRE-01", true);
        viewModel.SetSuppressMic(false);
        viewModel.SetSuppressCapture(false);
        viewModel.SetSuppressFullscreen(false);
        viewModel.SetAwayMinutes(5);
        viewModel.SetSounds(false);

        Assert.Equal(11, changes);
    }
}
