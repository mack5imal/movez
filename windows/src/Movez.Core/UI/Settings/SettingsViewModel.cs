using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.UI.Notice;
using SettingsStore = Movez.Core.Settings.SettingsStore;
using StrengthSetupChoices = Movez.Core.Settings.StrengthSetupChoices;
using StrengthFocus = Movez.Core.Settings.StrengthFocus;
using StrengthFocusExtensions = Movez.Core.Settings.StrengthFocusExtensions;

namespace Movez.Core.UI.Settings;

/// <summary>Everything the settings window can do, in one place.</summary>
/// <remarks>
/// Every write goes through here rather than straight at the store, because each one has to reach
/// the scheduler as well: settings apply live, and the scheduler re-plans the bout that is already
/// running rather than starting it over.
/// <para>
/// The fields are declared in Swift's order, under Swift's names: <c>ScreenStateReplayTests</c>
/// writes them out and compares them with the Mac's. That is why the Combine subscriptions survive
/// as <see cref="Cancellable"/>s and the version is read from a <c>bundleInfo</c> table.
/// </para>
/// <para>
/// The Mac's Settings has no Focus filter row (the filter is set up in macOS, DECISIONS 86), and the
/// Windows one has none either (DECISIONS 94). The "Focus" row this model does keep is the movement
/// focus, the body region the routines lean towards (DECISIONS 34), which both apps share.
/// </para>
/// </remarks>
public sealed partial class SettingsViewModel : INotifyPropertyChanged, IDisposable
{
    /// <summary>The sheets the window can show over itself.</summary>
    public enum Sheet
    {
        [RawValue("workingHours")] WorkingHours,
        [RawValue("library")] Library,
        [RawValue("exceptions")] Exceptions,

        /// <summary>The selected mode's own library browser (Strength's; Movement keeps <see cref="Library"/>).</summary>
        [RawValue("modeLibrary")] ModeLibrary,

        /// <summary>
        /// A mode's first-switch setup. Named for the role rather than the mode, since nothing
        /// outside <c>Modes/</c> names a mode case.
        /// </summary>
        [RawValue("modeSetup")] ModeSetup,
    }

    /// <summary>
    /// The keys <see cref="BundleInfo"/> holds the version under: the Mac's Info.plist keys, kept so
    /// both apps' snapshots and settings states read the same table.
    /// </summary>
    public const string ShortVersionKey = "CFBundleShortVersionString";

    public const string BuildKey = "CFBundleVersion";

    private readonly SettingsStore settings;
    private readonly MovementLibrary library;

    /// <summary>
    /// The strength library the Strength browser lists. Null where it is not loaded, in which case
    /// the browser shows an empty list rather than the movement library.
    /// </summary>
    private readonly StrengthLibrary? strengthLibrary;

    private readonly ILaunchAtLoginService launchAtLogin;
    private readonly Action onChange;

    /// <summary>
    /// Opens the health and safety notice, read-only. Null where there is no notice window: a
    /// snapshot, or a test that does not care.
    /// </summary>
    private readonly Action? onOpenNotice;

    /// <summary>Told when a mode request needs a setup shown instead of switching.</summary>
    private readonly Action<ModeSwitchAction> onModeAction;

    private readonly List<IDisposable> debugCancellables = [];

    /// <summary>The inspector behind <see cref="Debug"/>, kept so it can be started and stopped with the window.</summary>
    private DebugViewModel? debugSource;

    private bool isWindowVisible;

    /// <summary>
    /// Forwards the store's own changes, so a change made elsewhere (the tray menu's mode row)
    /// redraws an open window.
    /// </summary>
    private readonly Cancellable storeCancellable;

    private Sheet? openSheet;

    /// <summary>The working hours being edited. Nothing is written until Apply passes validation.</summary>
    private WorkingHours hoursDraft;

    private string? hoursError;
    private string librarySearch = "";
    private Bucket? libraryBucket;
    private StrengthBucket? strengthLibraryBucket;

    /// <summary>What the first-switch sheet will save. Nothing reaches the store until Switch to Strength.</summary>
    private StrengthSetupChoices strengthSetupDraft = new();

    private string? launchAtLoginError;

    /// <summary>The debug tools, once they are attached. Absent in contexts with no coordinator.</summary>
    private DebugState? debug;

    private DebugActions debugActions = new();

    /// <summary>
    /// Where the version and build number are read from: the installed app, except in a snapshot,
    /// which freezes it so the image never changes with the build number.
    /// </summary>
    private IReadOnlyDictionary<string, string> bundleInfo = InstalledBundleInfo();

    public SettingsViewModel(
        SettingsStore settings,
        MovementLibrary library,
        StrengthLibrary? strengthLibrary = null,
        ILaunchAtLoginService? launchAtLogin = null,
        Action? openNotice = null,
        Action<ModeSwitchAction>? onModeAction = null,
        Action? onChange = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
        this.library = library;
        this.strengthLibrary = strengthLibrary;
        this.launchAtLogin = launchAtLogin ?? new UnavailableLaunchAtLogin();
        onOpenNotice = openNotice;
        this.onModeAction = onModeAction ?? (_ => { });
        this.onChange = onChange ?? (() => { });
        hoursDraft = settings.WorkingHours;
        // The views read most values through Settings, which this object does not own, so a write
        // that bypasses the setters here would otherwise leave the window stale. It deliberately
        // skips onChange: that hook tells the coordinator the user changed something here, and
        // calling it would echo the change back.
        PropertyChangedEventHandler forward = (_, _) => Publish(nameof(Settings));
        settings.PropertyChanged += forward;
        storeCancellable = new Cancellable(() => settings.PropertyChanged -= forward);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SettingsStore Settings => settings;

    public MovementLibrary Library => library;

    public StrengthLibrary? StrengthLibrary => strengthLibrary;

    public ILaunchAtLoginService LaunchAtLogin => launchAtLogin;

    public Sheet? OpenSheet
    {
        get => openSheet;
        set => Set(ref openSheet, value);
    }

    public WorkingHours HoursDraft
    {
        get => hoursDraft;
        set => Set(ref hoursDraft, value);
    }

    public string? HoursError
    {
        get => hoursError;
        set => Set(ref hoursError, value);
    }

    public string LibrarySearch
    {
        get => librarySearch;
        set => Set(ref librarySearch, value);
    }

    public Bucket? LibraryBucket
    {
        get => libraryBucket;
        set => Set(ref libraryBucket, value);
    }

    public StrengthBucket? StrengthLibraryBucket
    {
        get => strengthLibraryBucket;
        set => Set(ref strengthLibraryBucket, value);
    }

    public StrengthSetupChoices StrengthSetupDraft
    {
        get => strengthSetupDraft;
        set => Set(ref strengthSetupDraft, value);
    }

    public string? LaunchAtLoginError
    {
        get => launchAtLoginError;
        set => Set(ref launchAtLoginError, value);
    }

    public DebugState? Debug
    {
        get => debug;
        set => Set(ref debug, value);
    }

    public DebugActions DebugActions
    {
        get => debugActions;
        set => debugActions = value;
    }

    public IReadOnlyDictionary<string, string> BundleInfo
    {
        get => bundleInfo;
        set => bundleInfo = value;
    }

    // The health and safety notice

    /// <summary>"Accepted Oct 26, 2026 · version 1.0", or nothing before it has been accepted.</summary>
    public string? NoticeDetail =>
        settings.AcceptedNoticeVersion is { } version && settings.AcceptedNoticeAt is { } date
            ? $"Accepted {NoticeViewModel.DateText(date)} · version {version}"
            : null;

    public void OpenNotice() => onOpenNotice?.Invoke();

    // The option tables

    public static readonly IReadOnlyList<(PresetId Value, string Label)> PresetOptions =
    [
        (PresetId.TwentyFiveFive, "25 / 5"),
        (PresetId.FiftyFiveFive, "55 / 5"),
        (PresetId.EightyFiveFive, "85 / 5"),
        (PresetId.Custom, "Custom"),
    ];

    public static readonly IReadOnlyList<(int Value, string Label)> DifficultyOptions =
    [
        (1, "Beginner"),
        (2, "Moderate"),
        (3, "Advanced"),
    ];

    public static IReadOnlyList<Equipment> EquipmentOptions => EquipmentExtensions.AllCases;

    public static IReadOnlyList<(Focus Value, string Label)> FocusOptions =>
        RawValues.AllCases<Focus>().Select(focus => (focus, focus.DisplayName())).ToList();

    public static readonly IReadOnlyList<(AwayBehaviour Value, string Label)> AwayBehaviourOptions =
    [
        (AwayBehaviour.Reset, "Reset timer"),
        (AwayBehaviour.Pause, "Pause timer"),
    ];

    public static IReadOnlyList<(int Value, string Label)> AwayOptions
    {
        get
        {
            var (lower, upper) = SettingsStore.AwayThresholdRange;
            return Enumerable.Range(lower, upper - lower + 1)
                .Select(minutes => (minutes, string.Create(CultureInfo.InvariantCulture, $"{minutes} min")))
                .ToList();
        }
    }

    // Derived text

    /// <summary>"Movez 0.5.0 (38) · library v4.2 · 174 movements"</summary>
    /// <remarks>
    /// Every part is read from what is installed rather than written down here: the app version
    /// and build number from the app, the library version and size from the JSON. A bump of either
    /// shows up on its own.
    /// </remarks>
    public string VersionLine => VersionLineFor(bundleInfo, library);

    public static string VersionLineFor(IReadOnlyDictionary<string, string> info, MovementLibrary library)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(library);
        var version = info.GetValueOrDefault(ShortVersionKey) ?? "?";
        var build = info.TryGetValue(BuildKey, out var number) ? $" ({number})" : "";
        return string.Create(CultureInfo.InvariantCulture,
            $"Movez {version}{build} · library v{library.Version} · {library.Movements.Count} movements");
    }

    public string ExcludedLine => string.Create(CultureInfo.InvariantCulture, $"{settings.ExcludedMovementIds.Count} excluded");

    public string ExceptionsLine
    {
        get
        {
            var count = settings.FullscreenExceptions.Count;
            return string.Create(CultureInfo.InvariantCulture, $"{count} exception{(count == 1 ? "" : "s")}");
        }
    }

    public string WorkingHoursSummary => settings.WorkingHours.Summary();

    /// <summary>"Micro-break every 30 min": the cadence comes from the config, not from a literal.</summary>
    public string MicroRowLabel =>
        string.Create(CultureInfo.InvariantCulture, $"Micro-break every {settings.SchedulerConfig.MicroEverySeconds / 60} min");

    public static string MicroRowDetail => "· 1 min";

    public string CustomSitLabel => string.Create(CultureInfo.InvariantCulture, $"{settings.CustomSitMinutes} min");

    // Schedule

    public void SetPreset(PresetId preset)
    {
        settings.Preset = preset;
        Changed();
    }

    /// <summary>The custom stepper walks 15–120 in fives; anything else is clamped onto that ladder.</summary>
    public void SetCustomMinutes(int minutes)
    {
        settings.CustomSitMinutes = SchedulerConfig.ClampCustom(minutes);
        Changed();
    }

    public void StepCustomMinutes(int steps) =>
        SetCustomMinutes(settings.CustomSitMinutes + steps * SchedulerConfig.CustomSitStepMinutes);

    public void SetMicroEnabled(bool enabled)
    {
        settings.MicroEnabled = enabled;
        Changed();
    }

    // Working hours

    public void BeginEditingHours()
    {
        HoursDraft = settings.WorkingHours;
        HoursError = null;
        OpenSheet = Sheet.WorkingHours;
    }

    public void ApplyHours()
    {
        if (HoursMessage(hoursDraft.Validate()) is { } message)
        {
            HoursError = message;
            return;
        }
        settings.WorkingHours = hoursDraft;
        HoursError = null;
        OpenSheet = null;
        Changed();
    }

    /// <summary>"End must be after start (Fri)": the rule, and which day broke it.</summary>
    public static string? HoursMessage(IReadOnlyList<WorkingHoursError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var days = errors.OfType<WorkingHoursError.EndNotAfterStart>().Select(error => error.WeekdayLabel).ToList();
        return days.Count == 0 ? null : $"End must be after start ({string.Join(", ", days)})";
    }

    // Movements

    public void ToggleEquipment(Equipment item)
    {
        settings.Equipment = Toggled(settings.Equipment, item);
        Changed();
    }

    public void SetWallAvailable(bool available)
    {
        settings.WallAvailable = available;
        Changed();
    }

    public void SetFloorAvailable(bool available)
    {
        settings.FloorAvailable = available;
        Changed();
    }

    public void SetStairsAvailable(bool available)
    {
        settings.StairsAvailable = available;
        Changed();
    }

    public void SetDifficultyCap(int cap)
    {
        settings.DifficultyCap = cap;
        Changed();
    }

    public void SetFocus(Focus focus)
    {
        settings.Focus = focus;
        Changed();
    }

    public void SetExcluded(string movementId, bool excluded)
    {
        settings.ExcludedMovementIds = Including(settings.ExcludedMovementIds, movementId, excluded);
        Changed();
    }

    public bool IsExcluded(string movementId) => settings.ExcludedMovementIds.Contains(movementId);

    /// <summary>Name or id, case-insensitive, inside the chosen bucket.</summary>
    public IReadOnlyList<Movement> MatchingMovements()
    {
        var query = librarySearch.Trim(' ', '\t').ToLowerInvariant();
        return library.Movements.Where(movement =>
            (libraryBucket is null || movement.Bucket == libraryBucket)
            && (query.Length == 0
                || movement.Name.ToLowerInvariant().Contains(query, StringComparison.Ordinal)
                || movement.Id.ToLowerInvariant().Contains(query, StringComparison.Ordinal))).ToList();
    }

    // Staying out of the way

    public void SetSuppressMic(bool on)
    {
        settings.SuppressMic = on;
        Changed();
    }

    public void SetSuppressCapture(bool on)
    {
        settings.SuppressCapture = on;
        Changed();
    }

    public void SetSuppressFullscreen(bool on)
    {
        settings.SuppressFullscreen = on;
        Changed();
    }

    public void SetAwayBehaviour(AwayBehaviour behaviour)
    {
        settings.AwayBehaviour = behaviour;
        Changed();
    }

    public void SetAwayMinutes(int minutes)
    {
        var (lower, upper) = SettingsStore.AwayThresholdRange;
        settings.AwayThresholdMinutes = Math.Min(upper, Math.Max(lower, minutes));
        Changed();
    }

    /// <summary>
    /// Adds an app the fullscreen check leaves alone. Listing the running apps to offer, and naming
    /// them, belongs to the app's window: it asks Windows, as the Mac's asks <c>NSWorkspace</c>.
    /// </summary>
    public void AddException(string appId)
    {
        if (string.IsNullOrEmpty(appId) || settings.FullscreenExceptions.Contains(appId))
        {
            return;
        }
        settings.FullscreenExceptions = [.. settings.FullscreenExceptions, appId];
        Changed();
    }

    public void RemoveException(string appId)
    {
        settings.FullscreenExceptions = settings.FullscreenExceptions.Where(id => id != appId).ToList();
        Changed();
    }

    // General

    public void SetSounds(bool on)
    {
        settings.SoundsEnabled = on;
        Changed();
    }

    /// <summary>
    /// A refusal is shown under the row rather than swallowed: a toggle that silently springs back
    /// is worse than a sentence saying why.
    /// </summary>
    public void SetLaunchAtLogin(bool on)
    {
        try
        {
            launchAtLogin.SetEnabled(on);
            settings.LaunchAtLogin = on;
            LaunchAtLoginError = null;
        }
#pragma warning disable CA1031 // Whatever the registration throws is a refusal to show the user.
        catch (Exception error)
#pragma warning restore CA1031
        {
            settings.LaunchAtLogin = launchAtLogin.IsEnabled;
            LaunchAtLoginError = error.Message;
        }
    }

    /// <summary>Reconciles the toggle with what the system actually thinks, which can change outside Movez.</summary>
    public void SyncLaunchAtLogin() => settings.LaunchAtLogin = launchAtLogin.IsEnabled;

    public void SetDebugExpanded(bool expanded)
    {
        settings.DebugExpanded = expanded;
        Publish(nameof(Settings));
        UpdateDebugSubscription();
    }

    /// <summary>
    /// Connects the debug tools to the window. Everything the section draws flows through
    /// <see cref="Debug"/>, so the section itself never reaches for a coordinator.
    /// </summary>
    public void Attach(DebugViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        debugSource = viewModel;
        DebugActions = viewModel.Actions;
        Debug = viewModel.State;
        UpdateDebugSubscription();
    }

    /// <summary>The window is on screen.</summary>
    public void WindowOpened()
    {
        isWindowVisible = true;
        UpdateDebugSubscription();
    }

    /// <summary>
    /// The window closed, by its close button or otherwise. A sheet left open is closed the way its
    /// own cancel button would close it: the Strength setup is declined and a working-hours draft
    /// is dropped, so the next open starts on the settings rather than on a stale question (UI-25).
    /// </summary>
    public void WindowClosed()
    {
        isWindowVisible = false;
        DeclineStrengthSetup();
        OpenSheet = null;
        HoursDraft = settings.WorkingHours;
        HoursError = null;
        UpdateDebugSubscription();
    }

    /// <summary>
    /// The inspector runs only while it can be seen: the window open and the Debug section
    /// expanded. Left running, its poll count republished this view model every couple of seconds
    /// for the rest of the run (UI-24).
    /// </summary>
    private void UpdateDebugSubscription()
    {
        if (debugSource is not { } source)
        {
            return;
        }
        var wanted = isWindowVisible && settings.DebugExpanded;
        if (wanted && debugCancellables.Count == 0)
        {
            source.Start();
            Debug = source.State;
            PropertyChangedEventHandler follow = (_, _) => Debug = source.State;
            source.PropertyChanged += follow;
            debugCancellables.Add(new Cancellable(() => source.PropertyChanged -= follow));
        }
        else if (!wanted)
        {
            foreach (var cancellable in debugCancellables)
            {
                cancellable.Dispose();
            }
            debugCancellables.Clear();
            source.Stop();
        }
    }

    /// <summary>Stops following the store and the inspector: the window that owned this model is gone.</summary>
    public void Dispose()
    {
        storeCancellable.Dispose();
        foreach (var cancellable in debugCancellables)
        {
            cancellable.Dispose();
        }
        debugCancellables.Clear();
    }

    private void Changed()
    {
        Publish(nameof(Settings));
        onChange();
    }

    private void Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        field = value;
        Publish(name);
    }

    private void Publish(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static HashSet<T> Toggled<T>(IReadOnlySet<T> set, T item)
    {
        var next = new HashSet<T>(set);
        if (!next.Remove(item))
        {
            next.Add(item);
        }
        return next;
    }

    private static HashSet<string> Including(IReadOnlySet<string> set, string id, bool included)
    {
        var next = new HashSet<string>(set, StringComparer.Ordinal);
        if (included)
        {
            next.Add(id);
        }
        else
        {
            next.Remove(id);
        }
        return next;
    }

    /// <summary>The running app's version, under the keys the Mac reads from its Info.plist.</summary>
    /// <remarks>
    /// It is read from this assembly rather than the entry one: every project in the solution is
    /// built with the same version and build number (Directory.Build.props), and the entry
    /// assembly is a test host under test, where the Mac's tests still read the app's bundle.
    /// </remarks>
    private static Dictionary<string, string> InstalledBundleInfo()
    {
        var info = new Dictionary<string, string>(StringComparer.Ordinal);
        var assembly = typeof(SettingsViewModel).Assembly;
        var version = assembly.GetName().Version;
        if (version is not null)
        {
            info[ShortVersionKey] = string.Create(CultureInfo.InvariantCulture, $"{version.Major}.{version.Minor}.{version.Build}");
            info[BuildKey] = version.Revision.ToString(CultureInfo.InvariantCulture);
        }
        return info;
    }
}

// Mode and Strength

public sealed partial class SettingsViewModel
{
    public static IReadOnlyList<ModeDefinition> ModeOptions => ModeDefinition.All;

    public static IReadOnlyList<StrengthEquipment> StrengthEquipmentOptions => RawValues.AllCases<StrengthEquipment>();

    public static IReadOnlyList<(int Value, string Label)> StrengthBreaksOptions
    {
        get
        {
            var (lower, upper) = SettingsStore.StrengthBreaksRange;
            return Enumerable.Range(lower, upper - lower + 1)
                .Select(count => (count, count.ToString(CultureInfo.InvariantCulture)))
                .ToList();
        }
    }

    public static IReadOnlyList<(StrengthFocus Value, string Label)> StrengthFocusOptions =>
        RawValues.AllCases<StrengthFocus>().Select(focus => (focus, StrengthFocusExtensions.DisplayName(focus))).ToList();

    public string StrengthExcludedLine => string.Create(CultureInfo.InvariantCulture, $"{settings.StrengthExcludedIds.Count} excluded");

    /// <summary>
    /// The mode control's only way in. A mode that still needs setting up is not switched to; the
    /// setup is asked for instead, and shown here in the window the request came from.
    /// </summary>
    public void RequestMode(BreakMode mode)
    {
        if (ModeSwitch.Request(mode, settings) is { } action)
        {
            Show(action);
            onModeAction(action);
        }
        else
        {
            Changed();
        }
    }

    /// <summary>The mode control binds to a definition id; an id with no mode behind it is ignored.</summary>
    public void RequestMode(string id)
    {
        if (RawValues.From<BreakMode>(id) is { } mode)
        {
            RequestMode(mode);
        }
    }

    /// <summary>
    /// Opens whatever sheet a mode request asked for, whether it came from this window's mode
    /// control or from the tray menu by way of the open-settings request.
    /// </summary>
    public void Show(ModeSwitchAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.OpensStrengthSetup)
        {
            BeginStrengthSetup();
        }
    }

    /// <summary>
    /// The setup always starts from the agreed defaults (three breaks, Beginner, a wall, nothing
    /// ticked), not from whatever an earlier abandoned setup left behind.
    /// </summary>
    public void BeginStrengthSetup()
    {
        StrengthSetupDraft = new StrengthSetupChoices();
        OpenSheet = Sheet.ModeSetup;
    }

    /// <summary>
    /// Switch to Strength is never disabled: no equipment is a valid answer, the user trains with
    /// bodyweight only (the spec overrules the design's "at least one" gate).
    /// </summary>
    public static bool StrengthSetupCanConfirm => true;

    public void ConfirmStrengthSetup(StrengthSetupChoices choices)
    {
        ModeSwitch.ConfirmStrengthSetup(choices, settings);
        Changed();
    }

    /// <summary>Switch to Strength in the sheet: saves the draft, switches and closes.</summary>
    public void ConfirmStrengthSetupSheet()
    {
        ConfirmStrengthSetup(strengthSetupDraft);
        OpenSheet = null;
    }

    /// <summary>"Not now": the setup closes and nothing is saved, so the mode stays where it was.</summary>
    public void DeclineStrengthSetup()
    {
        if (openSheet == Sheet.ModeSetup)
        {
            OpenSheet = null;
        }
    }

    public void ToggleSetupEquipment(StrengthEquipment item) =>
        StrengthSetupDraft = strengthSetupDraft with { Equipment = Toggled(strengthSetupDraft.Equipment, item) };

    public void ToggleStrengthEquipment(StrengthEquipment item)
    {
        settings.StrengthEquipment = Toggled(settings.StrengthEquipment, item);
        Changed();
    }

    public void SetStrengthSolidWallNearby(bool nearby)
    {
        settings.StrengthSolidWallNearby = nearby;
        Changed();
    }

    public void SetStrengthBreaksPerDay(int count)
    {
        var (lower, upper) = SettingsStore.StrengthBreaksRange;
        settings.StrengthBreaksPerDay = Math.Min(Math.Max(count, lower), upper);
        Changed();
    }

    public void SetStrengthDifficultyCap(int cap)
    {
        settings.StrengthDifficultyCap = cap;
        Changed();
    }

    public void SetStrengthFocus(StrengthFocus focus)
    {
        settings.StrengthFocus = focus;
        Changed();
    }

    public void SetStrengthExcluded(string movementId, bool excluded)
    {
        settings.StrengthExcludedIds = Including(settings.StrengthExcludedIds, movementId, excluded);
        Changed();
    }
}

// What the Strength library browser reads: the library's own buckets, the filtered list and each
// row's meta line. Every code, name and bucket name comes from the strength library itself, so
// the browser never carries a movement of its own and stays right when the library is revised.

public sealed partial class SettingsViewModel
{
    /// <summary>
    /// The category chips after All, in the order the library declares its buckets, each with the
    /// library's own name for it.
    /// </summary>
    public IReadOnlyList<(StrengthBucket Bucket, string Name)> StrengthBucketChips =>
        (strengthLibrary?.Buckets ?? new ValueList<StrengthBucketInfo>([])).Select(info => (info.Id, info.Name)).ToList();

    /// <summary>"Squat &amp; lunge", as the library names the bucket.</summary>
    public string StrengthBucketName(StrengthBucket bucket) =>
        strengthLibrary?.Buckets.FirstOrDefault(info => info.Id == bucket)?.Name ?? RawValues.Of(bucket);

    /// <summary>Name or code, case-insensitive, inside the chosen bucket.</summary>
    public IReadOnlyList<StrengthMovement> MatchingStrengthMovements()
    {
        var query = librarySearch.Trim(' ', '\t').ToLowerInvariant();
        return (strengthLibrary?.Movements ?? new ValueList<StrengthMovement>([])).Where(movement =>
            (strengthLibraryBucket is null || movement.Bucket == strengthLibraryBucket)
            && (query.Length == 0
                || movement.Name.ToLowerInvariant().Contains(query, StringComparison.Ordinal)
                || movement.Id.ToLowerInvariant().Contains(query, StringComparison.Ordinal))).ToList();
    }

    public string StrengthShownLine => string.Create(CultureInfo.InvariantCulture, $"{MatchingStrengthMovements().Count} shown");

    public bool IsStrengthExcluded(string movementId) => settings.StrengthExcludedIds.Contains(movementId);

    /// <summary>"Squat &amp; lunge · Diff 1 · dumbbell or kettlebell · /side · micro"</summary>
    public string StrengthMeta(StrengthMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        var meta = string.Create(CultureInfo.InvariantCulture, $"{StrengthBucketName(movement.Bucket)} · Diff {movement.Difficulty}");
        if (EquipmentText(movement.Equipment) is { } equipment)
        {
            meta += $" · {equipment}";
        }
        if (movement.PerSide)
        {
            meta += " · /side";
        }
        if (movement.MicroEligible)
        {
            meta += " · micro";
        }
        return meta;
    }

    /// <summary>
    /// The equipment a loaded move takes, in the design's lower-case words; nothing for a
    /// bodyweight move.
    /// </summary>
    public static string? EquipmentText(IReadOnlyList<StrengthEquipment> equipment)
    {
        ArgumentNullException.ThrowIfNull(equipment);
        var words = RawValues.AllCases<StrengthEquipment>().Where(equipment.Contains)
            .Select(item => item == StrengthEquipment.Dumbbells ? "dumbbell" : "kettlebell").ToList();
        return words.Count == 0 ? null : string.Join(" or ", words);
    }

    public void OpenStrengthLibrary() => OpenSheet = Sheet.ModeLibrary;
}
