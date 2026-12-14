using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Notice;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Movez.Core.UI.MenuBar;
using Movez.Core.UI.Notice;
using Movez.Core.UI.Settings;

namespace Movez.Core.Debug.Fixtures;

/// <summary>
/// The tray menu, settings, notice and debug states the snapshots render: the port of the second
/// half of <c>SnapshotFixtures.swift</c> and of <c>StrengthSettingsFixtures.swift</c>.
/// </summary>
public static partial class SnapshotFixtures
{
    // The menu states, frozen at the moments the handoff draws: 32 minutes to the next break, a
    // 42-minute pause, and a Saturday.

    public static readonly DailyStats MenuStats = new(3, 1, 1, 72 * 60);
    public static readonly DailyStats MenuOffHoursStats = new(6, 2, 1, 95 * 60);

    public static MenuBarState MenuSitting() => new()
    {
        Mode = MenuBarMode.Sitting,
        MinutesRemaining = 32,
        // 32 of a 55-minute bout left.
        ElapsedFraction = 1 - 32.0 / 55,
        Title = MenuBarState.TitleFor(MenuBarMode.Sitting, 32),
        Stats = MenuBarState.StatsLine("Today", MenuStats),
        LongestBout = MenuBarState.LongestBoutLine(MenuStats.LongestBoutSeconds),
    };

    public static MenuBarState MenuPaused() => new()
    {
        Mode = MenuBarMode.Paused,
        MinutesRemaining = 42,
        Title = MenuBarState.TitleFor(MenuBarMode.Paused, 42),
        Subtitle = MenuBarState.PausedSubtitle(MenuResumeAt, 23),
        Stats = MenuBarState.StatsLine("Today", MenuStats),
        LongestBout = MenuBarState.LongestBoutLine(MenuStats.LongestBoutSeconds),
    };

    /// <summary>
    /// Just back from an hour away, inside the quiet minute that judges the absence: the state that
    /// used to read "Next break in 0 min".
    /// </summary>
    public static MenuBarState MenuAway() => new()
    {
        Mode = MenuBarMode.Away,
        MinutesRemaining = 68,
        Title = MenuBarState.AwayTitle(68 * 60),
        Subtitle = MenuBarState.AwaySubtitle,
        Stats = MenuBarState.StatsLine("Today", MenuStats),
        LongestBout = MenuBarState.LongestBoutLine(MenuStats.LongestBoutSeconds),
    };

    public static MenuBarState MenuOffHours() => new()
    {
        Mode = MenuBarMode.OffHours,
        Title = MenuBarState.TitleFor(MenuBarMode.OffHours, 0),
        Subtitle = MenuBarState.OffHoursSubtitle(MenuMondayNine, MenuSaturday),
        Stats = MenuBarState.StatsLine("Friday", MenuOffHoursStats),
        LongestBout = MenuBarState.LongestBoutLine(MenuOffHoursStats.LongestBoutSeconds),
    };

    /// <summary>
    /// The Strength menu at the same moments, on an A day with the second of three strength breaks
    /// next. Only the mode, and the header and away subtitles it brings, differ.
    /// </summary>
    public static readonly ModeDayProgress MenuStrengthProgress = new(StrengthDayLetter.DayA, 2, 3);

    public static MenuBarState MenuStrength() => StrengthMenu(MenuSitting()) with { Subtitle = MenuStrengthProgress.MenuSubtitle() };

    public static MenuBarState MenuStrengthPaused() => StrengthMenu(MenuPaused());

    public static MenuBarState MenuStrengthOffHours() => StrengthMenu(MenuOffHours());

    /// <summary>Seven minutes away under the default away setting, which restarts the timer.</summary>
    public static MenuBarState MenuStrengthAway() => StrengthMenu(MenuAway()) with
    {
        MinutesRemaining = 7,
        Title = MenuBarState.AwayTitle(7 * 60),
        Subtitle = MenuStrengthProgress.AwaySubtitle(AwayBehaviour.Reset, 0),
    };

    private static MenuBarState StrengthMenu(MenuBarState state) =>
        state with { BreakMode = RawValues.From<BreakMode>(StrengthMode.Id) ?? BreakModeExtensions.Fallback };

    /// <summary>15:00, when the paused countdown picks up again.</summary>
    public static DateTimeOffset MenuResumeAt => MenuDate(9, 11, 15);

    /// <summary>Saturday 12 September 2026, and the Monday morning that follows it.</summary>
    public static DateTimeOffset MenuSaturday => MenuDate(9, 12, 10, 41);

    public static DateTimeOffset MenuMondayNine => MenuDate(9, 14, 9);

    // The settings window as the handoff draws it: a kettlebell to hand, Moderate, three movements
    // excluded, upper-back focus, two fullscreen exceptions and a three-minute away threshold.

    public static readonly IReadOnlyList<string> ExcludedFixtureIds = ["FLX-03", "STR-07", "BAL-12"];

    /// <summary>
    /// The Mac's two exceptions, kept as the Mac writes them so the two apps' settings states
    /// compare value for value.
    /// </summary>
    public static readonly IReadOnlyList<string> ExceptionFixtureIds = ["com.apple.iWork.Keynote", "us.zoom.xos"];

    /// <summary>
    /// The frozen settings window, on a settings store of its own in memory, so the snapshots never
    /// drift with use. Null where the bundled library cannot be read.
    /// </summary>
    public static SettingsViewModel? SettingsViewModel(
        SettingsViewModel.Sheet? sheet = null,
        PresetId preset = PresetId.FiftyFiveFive,
        string search = "")
    {
        if (BundledLibrary.Value is not { } library)
        {
            return null;
        }
        var settings = new SettingsStore(new InMemorySettingsBackend())
        {
            Preset = preset,
            CustomSitMinutes = 45,
            // Band is what the handoff shows filled; the kettlebell is the intake's example.
            Equipment = new HashSet<Equipment> { Equipment.Band, Equipment.KettlebellOrDumbbell },
            DifficultyCap = 2,
            ExcludedMovementIds = new HashSet<string>(ExcludedFixtureIds, StringComparer.Ordinal),
            Focus = Focus.MoreUpperBack,
            FullscreenExceptions = ExceptionFixtureIds.ToList(),
            AwayThresholdMinutes = 3,
        };
        settings.AcceptNotice("1.0", NoticeAcceptedAt);

        return new SettingsViewModel(settings, library, StrengthLibrary, new FakeLaunchAtLogin())
        {
            BundleInfo = FrozenBundleInfo,
            LibrarySearch = search,
            HoursDraft = settings.WorkingHours,
            OpenSheet = sheet,
        };
    }

    /// <summary>
    /// The version and build the settings footer shows in every snapshot: the Mac's frozen pair, so
    /// a snapshot never changes with the build number and the two apps' states compare.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> FrozenBundleInfo = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Movez.Core.UI.Settings.SettingsViewModel.ShortVersionKey] = "0.5.0",
        [Movez.Core.UI.Settings.SettingsViewModel.BuildKey] = "61",
    };

    /// <summary>When the snapshot user accepted the notice: a fixed day, so the image never drifts.</summary>
    public static DateTimeOffset NoticeAcceptedAt => MenuDate(10, 26, 9);

    /// <summary>The notice window in either mode. Null where the bundled notice cannot be read.</summary>
    public static NoticeViewModel? NoticeViewModel(NoticeViewModel.NoticeMode mode, bool reachedEnd = false)
    {
        HealthNotice notice;
        try
        {
            notice = HealthNotice.LoadBundled();
        }
        catch (HealthNoticeException)
        {
            return null;
        }
        var settings = new SettingsStore(new InMemorySettingsBackend());
        if (mode == Movez.Core.UI.Notice.NoticeViewModel.NoticeMode.Read)
        {
            settings.AcceptNotice(notice.Version, NoticeAcceptedAt);
        }
        var viewModel = new NoticeViewModel(notice, mode, settings);
        if (reachedEnd)
        {
            viewModel.EndReached();
        }
        return viewModel;
    }

    // The debug tools with something in them: a morning's worth of transitions, a held
    // microphone, and the clock running at sixty times.

    /// <summary>09:00 on the fixture's Friday, which every transition below hangs off.</summary>
    public static DateTimeOffset DebugMorning => MenuDate(9, 11, 9);

    public static DebugState DebugState()
    {
        var morning = DebugMorning;
        var snapshot = new SchedulerSnapshot(morning, "2026-09-11")
        {
            State = new SchedulerState.Sitting(),
            NextFullDueAt = SwiftDate.Adding(morning, 55 * 60),
            NextMicroDueAt = SwiftDate.Adding(morning, 30 * 60),
            LastCompletedBreakAt = SwiftDate.Adding(morning, -5 * 60),
            DoneToday = 3,
            SnoozedToday = 1,
            SkipsToday = 1,
        };
        foreach (var transition in DebugTransitions)
        {
            snapshot.Transitions = snapshot.Transitions.Appending(transition);
        }

        return new DebugState
        {
            TimeScale = 60,
            Rows = DebugViewModel.Rows(new DebugViewModel.InspectorInput(
                snapshot,
                SwiftDate.Adding(morning, 23 * 60),
                2,
                true,
                412,
                "mic=on")),
            Transitions = new ValueList<string>(snapshot.Transitions.NewestFirst.Select(transition => transition.Line())),
        };
    }

    /// <summary>Nine transitions: a morning that ran, was interrupted by a call, and recovered.</summary>
    public static IReadOnlyList<Transition> DebugTransitions
    {
        get
        {
            var anchor = DebugMorning;
            Transition Step(double minutes, SchedulerState from, SchedulerState to, string reason) =>
                new(SwiftDate.Adding(anchor, minutes * 60), from, to, reason);
            var sitting = new SchedulerState.Sitting();
            var pending = new SchedulerState.PendingFull(anchor);
            var headsUp = new SchedulerState.HeadsUp(anchor, null);
            var breaking = new SchedulerState.FullBreak(anchor);
            var countIn = new SchedulerState.MicroCountIn(anchor);
            var running = new SchedulerState.MicroRunning(anchor);
            var call = new SchedulerState.Suppressed(anchor, null);

            return
            [
                Step(0, new SchedulerState.OffHours(), sitting, "working hours started"),
                Step(55, sitting, pending, "full break due"),
                Step(55.2, pending, headsUp, "input paused for 12 s"),
                Step(56.2, headsUp, breaking, "heads-up elapsed"),
                Step(61, breaking, sitting, "break completed"),
                Step(91, sitting, countIn, "micro-break due"),
                Step(91.5, countIn, running, "micro-break started"),
                Step(92.5, running, sitting, "micro-break finished"),
                Step(104, sitting, call, "call or screen share"),
            ];
        }
    }

    public static SettingsViewModel? DebugSettingsViewModel()
    {
        if (SettingsViewModel() is not { } viewModel)
        {
            return null;
        }
        viewModel.Settings.DebugExpanded = true;
        viewModel.Debug = DebugState();
        return viewModel;
    }

    // The Strength settings states, built on the same frozen settings window as the Movement ones
    // so the shared sections match pixel for pixel.

    /// <summary>
    /// Settings with Strength selected, as the design draws it: dumbbells, a wall, three breaks,
    /// Moderate, no focus and two moves excluded.
    /// </summary>
    public static SettingsViewModel? StrengthSettingsViewModel(SettingsViewModel.Sheet? sheet = null)
    {
        if (SettingsViewModel(sheet) is not { } viewModel)
        {
            return null;
        }
        var settings = viewModel.Settings;
        settings.StrengthSetUp = true;
        settings.StrengthEquipment = new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells };
        settings.StrengthSolidWallNearby = true;
        settings.StrengthBreaksPerDay = 3;
        settings.StrengthDifficultyCap = 2;
        settings.StrengthFocus = StrengthFocus.None;
        // The first two moves of the library rather than named ones, so fixture code never has to
        // follow a library revision.
        settings.StrengthExcludedIds = new HashSet<string>(
            (StrengthLibrary?.Movements ?? new ValueList<StrengthMovement>([])).Take(2).Select(movement => movement.Id),
            StringComparer.Ordinal);
        settings.Mode = RawValues.From<BreakMode>(StrengthMode.Id) ?? BreakModeExtensions.Fallback;
        return viewModel;
    }

    /// <summary>
    /// The first switch: Movement settings with the setup sheet over them, dumbbells ticked and the
    /// rest at the setup's defaults.
    /// </summary>
    public static SettingsViewModel? StrengthSetupViewModel()
    {
        if (SettingsViewModel() is not { } viewModel)
        {
            return null;
        }
        viewModel.BeginStrengthSetup();
        viewModel.ToggleSetupEquipment(StrengthEquipment.Dumbbells);
        return viewModel;
    }

    // Modes

    public static ModeDefinition MovementMode => BreakModeExtensions.Fallback.Definition();

    public static ModeDefinition StrengthMode => ModeDefinition.Strength;

    /// <summary>
    /// 100s and PT exist only so the badge and icon sheets can show all four of the design's
    /// glyphs. They are fixtures, never in <see cref="ModeDefinitionTable.Standard"/>, so nothing
    /// can select them.
    /// </summary>
    public static ModeDefinition HundredsMode { get; } = new()
    {
        Id = "hundreds",
        DisplayName = "100s",
        EyebrowWord = "100s",
        BadgeGlyph = "mode.hundreds",
        MenuBarGlyph = "mode.hundreds",
        SettingsGroup = new ModeSettingsGroup("hundreds", "100s"),
        IsSetUp = null,
    };

    public static ModeDefinition PersonalTrainingMode { get; } = new()
    {
        Id = "pt",
        DisplayName = "PT",
        EyebrowWord = "PT",
        BadgeGlyph = "mode.pt",
        MenuBarGlyph = "mode.pt",
        SettingsGroup = new ModeSettingsGroup("pt", "PT"),
        IsSetUp = null,
    };

    /// <summary>The four modes the design draws, in its order.</summary>
    public static IReadOnlyList<ModeDefinition> SheetModes => [MovementMode, StrengthMode, HundredsMode, PersonalTrainingMode];
}
