using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;

namespace Movez.Core.Settings;

/// <summary>
/// Every user-steerable setting, backed by an <see cref="ISettingsBackend"/>: the Mac's
/// <c>movez</c> UserDefaults suite becomes <c>settings.json</c> in the data folder, under the same
/// keys.
/// </summary>
/// <remarks>
/// Each key has a default that matches the brief, and nothing is stored until the user changes it.
/// Every assignment writes its key straight away, as Swift's <c>didSet</c> does, and raises
/// <see cref="PropertyChanged"/>, which is what Swift's <c>@Published</c> gives the UI.
/// </remarks>
public sealed partial class SettingsStore : INotifyPropertyChanged
{
    /// <summary>The keys, spelled as the Mac's defaults spell them.</summary>
    public static class Key
    {
        public const string Preset = "preset";
        public const string CustomSitMinutes = "customSitMinutes";
        public const string MicroEnabled = "microEnabled";
        public const string WorkingHours = "workingHours";
        public const string Equipment = "equipment";
        public const string DifficultyCap = "difficultyCap";
        public const string ExcludedMovementIds = "excludedMovementIds";
        public const string Focus = "focus";
        public const string WallAvailable = "wallAvailable";
        public const string FloorAvailable = "floorAvailable";
        public const string StairsAvailable = "stairsAvailable";
        public const string SuppressMic = "suppressMic";
        public const string SuppressCapture = "suppressCapture";
        public const string SuppressFullscreen = "suppressFullscreen";
        public const string FullscreenExceptions = "fullscreenExceptions";
        public const string AwayThresholdMinutes = "awayThresholdMinutes";
        public const string AwayBehaviour = "awayBehaviour";
        public const string SoundsEnabled = "soundsEnabled";
        public const string LaunchAtLogin = "launchAtLogin";
        public const string DebugTimeScale = "debugTimeScale";
        public const string DebugExpanded = "debugExpanded";
        public const string AcceptedNoticeVersion = "acceptedNoticeVersion";
        public const string AcceptedNoticeAt = "acceptedNoticeAt";

        // The mode and Strength's own settings. New keys only: an upgrade finds none of them and
        // reads the defaults, so every movement-mode key above keeps the value it had.
        public const string Mode = "mode";
        public const string StrengthSetUp = "strengthSetUp";
        public const string StrengthEquipment = "strengthEquipment";
        public const string StrengthSolidWallNearby = "strengthSolidWallNearby";
        public const string StrengthBreaksPerDay = "strengthBreaksPerDay";
        public const string StrengthDifficultyCap = "strengthDifficultyCap";
        public const string StrengthFocus = "strengthFocus";
        public const string StrengthExcludedIds = "strengthExcludedIds";
    }

    /// <summary>The range the "Count me away after" select offers, in minutes.</summary>
    public static readonly (int LowerBound, int UpperBound) AwayThresholdRange = (2, 10);

    /// <summary>The strength breaks a day the Settings segments offer.</summary>
    public static readonly (int LowerBound, int UpperBound) StrengthBreaksRange = (1, 4);

    /// <summary>The strength breaks a day the owner chose as the default.</summary>
    public const int StrengthBreaksDefault = 3;

    /// <summary>
    /// Strength starts at Beginner, below the movement cap's Moderate: loaded work is the riskier
    /// place to start too high.
    /// </summary>
    public const int StrengthDifficultyDefault = 1;

    private readonly ISettingsBackend defaults;

    private PresetId preset;
    private int customSitMinutes;
    private bool microEnabled;
    private WorkingHours workingHours;
    private IReadOnlySet<Equipment> equipment;
    private int difficultyCap;
    private IReadOnlySet<string> excludedMovementIds;
    private Focus focus;
    private bool wallAvailable;
    private bool floorAvailable;
    private bool stairsAvailable;
    private bool suppressMic;
    private bool suppressCapture;
    private bool suppressFullscreen;
    private IReadOnlyList<string> fullscreenExceptions;
    private int awayThresholdMinutes;
    private AwayBehaviour awayBehaviour;
    private bool soundsEnabled;
    private bool launchAtLogin;
    private double debugTimeScale = 1;
    private bool debugExpanded;
    private string? acceptedNoticeVersion;
    private DateTimeOffset? acceptedNoticeAt;
    private BreakMode mode;
    private bool strengthSetUp;
    private IReadOnlySet<StrengthEquipment> strengthEquipment;
    private bool strengthSolidWallNearby;
    private int strengthBreaksPerDay;
    private int strengthDifficultyCap;
    private StrengthFocus strengthFocus;
    private IReadOnlySet<string> strengthExcludedIds;

    /// <summary>
    /// Reads every setting from <paramref name="defaults"/>, or from a fresh in-memory backend,
    /// which gives the defaults a new install gets.
    /// </summary>
    public SettingsStore(ISettingsBackend? defaults = null)
    {
        defaults ??= new InMemorySettingsBackend();
        this.defaults = defaults;

        preset = Raw<PresetId>(defaults, Key.Preset) ?? PresetId.FiftyFiveFive;
        customSitMinutes = Int(defaults, Key.CustomSitMinutes) ?? 45;
        microEnabled = Bool(defaults, Key.MicroEnabled) ?? true;
        workingHours = ReadWorkingHours(defaults) ?? WorkingHours.Standard;
        equipment = RawSet<Equipment>(defaults, Key.Equipment);
        difficultyCap = Int(defaults, Key.DifficultyCap) ?? 2;
        excludedMovementIds = new HashSet<string>(Strings(defaults, Key.ExcludedMovementIds) ?? [], StringComparer.Ordinal);
        focus = Raw<Focus>(defaults, Key.Focus) ?? Focus.None;
        wallAvailable = Bool(defaults, Key.WallAvailable) ?? true;
        floorAvailable = Bool(defaults, Key.FloorAvailable) ?? true;
        stairsAvailable = Bool(defaults, Key.StairsAvailable) ?? true;
        suppressMic = Bool(defaults, Key.SuppressMic) ?? true;
        suppressCapture = Bool(defaults, Key.SuppressCapture) ?? true;
        suppressFullscreen = Bool(defaults, Key.SuppressFullscreen) ?? true;
        fullscreenExceptions = Strings(defaults, Key.FullscreenExceptions) ?? [];
        awayThresholdMinutes = Int(defaults, Key.AwayThresholdMinutes) ?? 3;
        awayBehaviour = Raw<AwayBehaviour>(defaults, Key.AwayBehaviour) ?? AwayBehaviour.Reset;
        soundsEnabled = Bool(defaults, Key.SoundsEnabled) ?? true;
        launchAtLogin = Bool(defaults, Key.LaunchAtLogin) ?? false;
        // Earlier builds saved the scale. It is dropped, not read back.
        if (defaults.Read(Key.DebugTimeScale) is not null)
        {
            defaults.Write(Key.DebugTimeScale, null);
        }
        debugExpanded = Bool(defaults, Key.DebugExpanded) ?? false;
        acceptedNoticeVersion = String(defaults, Key.AcceptedNoticeVersion);
        acceptedNoticeAt = Date(defaults, Key.AcceptedNoticeAt);

        mode = Raw<BreakMode>(defaults, Key.Mode) ?? BreakModeExtensions.Fallback;
        strengthSetUp = Bool(defaults, Key.StrengthSetUp) ?? false;
        strengthEquipment = RawSet<StrengthEquipment>(defaults, Key.StrengthEquipment);
        strengthSolidWallNearby = Bool(defaults, Key.StrengthSolidWallNearby) ?? true;
        var storedBreaks = Int(defaults, Key.StrengthBreaksPerDay) ?? StrengthBreaksDefault;
        strengthBreaksPerDay = Math.Min(Math.Max(storedBreaks, StrengthBreaksRange.LowerBound), StrengthBreaksRange.UpperBound);
        strengthDifficultyCap = Int(defaults, Key.StrengthDifficultyCap) ?? StrengthDifficultyDefault;
        strengthFocus = Raw<StrengthFocus>(defaults, Key.StrengthFocus) ?? StrengthFocus.None;
        strengthExcludedIds = new HashSet<string>(Strings(defaults, Key.StrengthExcludedIds) ?? [], StringComparer.Ordinal);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public PresetId Preset
    {
        get => preset;
        set => Set(ref preset, value, Key.Preset, JsonValue.Create(RawValues.Of(value)));
    }

    public int CustomSitMinutes
    {
        get => customSitMinutes;
        set => Set(ref customSitMinutes, value, Key.CustomSitMinutes, JsonValue.Create(value));
    }

    public bool MicroEnabled
    {
        get => microEnabled;
        set => Set(ref microEnabled, value, Key.MicroEnabled, JsonValue.Create(value));
    }

    public WorkingHours WorkingHours
    {
        get => workingHours;
        set => Set(ref workingHours, value, Key.WorkingHours, EncodeWorkingHours(value));
    }

    public IReadOnlySet<Equipment> Equipment
    {
        get => equipment;
        set => Set(ref equipment, value, Key.Equipment, SortedArray(value.Select(item => RawValues.Of(item))));
    }

    public int DifficultyCap
    {
        get => difficultyCap;
        set => Set(ref difficultyCap, value, Key.DifficultyCap, JsonValue.Create(value));
    }

    public IReadOnlySet<string> ExcludedMovementIds
    {
        get => excludedMovementIds;
        set => Set(ref excludedMovementIds, value, Key.ExcludedMovementIds, SortedArray(value));
    }

    public Focus Focus
    {
        get => focus;
        set => Set(ref focus, value, Key.Focus, JsonValue.Create(RawValues.Of(value)));
    }

    /// <summary>
    /// Whether there is a wall to lean on, floor the user is willing to get down on, and stairs
    /// nearby. All three default to yes, which serves the whole library.
    /// </summary>
    public bool WallAvailable
    {
        get => wallAvailable;
        set => Set(ref wallAvailable, value, Key.WallAvailable, JsonValue.Create(value));
    }

    public bool FloorAvailable
    {
        get => floorAvailable;
        set => Set(ref floorAvailable, value, Key.FloorAvailable, JsonValue.Create(value));
    }

    public bool StairsAvailable
    {
        get => stairsAvailable;
        set => Set(ref stairsAvailable, value, Key.StairsAvailable, JsonValue.Create(value));
    }

    public bool SuppressMic
    {
        get => suppressMic;
        set => Set(ref suppressMic, value, Key.SuppressMic, JsonValue.Create(value));
    }

    public bool SuppressCapture
    {
        get => suppressCapture;
        set => Set(ref suppressCapture, value, Key.SuppressCapture, JsonValue.Create(value));
    }

    public bool SuppressFullscreen
    {
        get => suppressFullscreen;
        set => Set(ref suppressFullscreen, value, Key.SuppressFullscreen, JsonValue.Create(value));
    }

    public IReadOnlyList<string> FullscreenExceptions
    {
        get => fullscreenExceptions;
        set => Set(ref fullscreenExceptions, value, Key.FullscreenExceptions, new JsonArray([.. value.Select(item => (JsonNode?)item)]));
    }

    public int AwayThresholdMinutes
    {
        get => awayThresholdMinutes;
        set => Set(ref awayThresholdMinutes, value, Key.AwayThresholdMinutes, JsonValue.Create(value));
    }

    public AwayBehaviour AwayBehaviour
    {
        get => awayBehaviour;
        set => Set(ref awayBehaviour, value, Key.AwayBehaviour, JsonValue.Create(RawValues.Of(value)));
    }

    public bool SoundsEnabled
    {
        get => soundsEnabled;
        set => Set(ref soundsEnabled, value, Key.SoundsEnabled, JsonValue.Create(value));
    }

    public bool LaunchAtLogin
    {
        get => launchAtLogin;
        set => Set(ref launchAtLogin, value, Key.LaunchAtLogin, JsonValue.Create(value));
    }

    /// <summary>
    /// How fast the debug clock runs. Held in memory only, so every launch starts at 1×: a saved
    /// 60× relaunched straight into a clock hours ahead of the wall (DECISIONS 85).
    /// </summary>
    public double DebugTimeScale
    {
        get => debugTimeScale;
        set
        {
            debugTimeScale = value;
            Changed();
        }
    }

    public bool DebugExpanded
    {
        get => debugExpanded;
        set => Set(ref debugExpanded, value, Key.DebugExpanded, JsonValue.Create(value));
    }

    /// <summary>
    /// The version of the health and safety notice the user accepted, and when. Null until they
    /// have; a newer notice version asks again.
    /// </summary>
    public string? AcceptedNoticeVersion
    {
        get => acceptedNoticeVersion;
        set => Set(ref acceptedNoticeVersion, value, Key.AcceptedNoticeVersion, value is null ? null : JsonValue.Create(value));
    }

    /// <summary>
    /// Stored to the tick, in round-trip form, so the moment reads back exactly as UserDefaults
    /// keeps a <c>Date</c>.
    /// </summary>
    public DateTimeOffset? AcceptedNoticeAt
    {
        get => acceptedNoticeAt;
        set => Set(
            ref acceptedNoticeAt,
            value,
            Key.AcceptedNoticeAt,
            value is { } date ? JsonValue.Create(date.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture)) : null);
    }

    /// <summary>
    /// The mode the next break is served in. Change it through <see cref="ModeSwitch"/>, which
    /// holds back a first switch until the mode has been set up.
    /// </summary>
    public BreakMode Mode
    {
        get => mode;
        set => Set(ref mode, value, Key.Mode, JsonValue.Create(RawValues.Of(value)));
    }

    /// <summary>
    /// Whether the user has confirmed the Strength setup once. Until then a switch to Strength
    /// opens the setup and leaves the mode alone.
    /// </summary>
    public bool StrengthSetUp
    {
        get => strengthSetUp;
        set => Set(ref strengthSetUp, value, Key.StrengthSetUp, JsonValue.Create(value));
    }

    public IReadOnlySet<StrengthEquipment> StrengthEquipment
    {
        get => strengthEquipment;
        set => Set(ref strengthEquipment, value, Key.StrengthEquipment, SortedArray(value.Select(item => RawValues.Of(item))));
    }

    public bool StrengthSolidWallNearby
    {
        get => strengthSolidWallNearby;
        set => Set(ref strengthSolidWallNearby, value, Key.StrengthSolidWallNearby, JsonValue.Create(value));
    }

    public int StrengthBreaksPerDay
    {
        get => strengthBreaksPerDay;
        set => Set(ref strengthBreaksPerDay, value, Key.StrengthBreaksPerDay, JsonValue.Create(value));
    }

    public int StrengthDifficultyCap
    {
        get => strengthDifficultyCap;
        set => Set(ref strengthDifficultyCap, value, Key.StrengthDifficultyCap, JsonValue.Create(value));
    }

    public StrengthFocus StrengthFocus
    {
        get => strengthFocus;
        set => Set(ref strengthFocus, value, Key.StrengthFocus, JsonValue.Create(RawValues.Of(value)));
    }

    public IReadOnlySet<string> StrengthExcludedIds
    {
        get => strengthExcludedIds;
        set => Set(ref strengthExcludedIds, value, Key.StrengthExcludedIds, SortedArray(value));
    }

    /// <summary>What the user has said they do not have, so no movement that needs it is served.</summary>
    public IReadOnlySet<Requirement> UnavailableRequirements
    {
        get
        {
            var unavailable = new HashSet<Requirement>();
            if (!WallAvailable)
            {
                unavailable.Add(Requirement.Wall);
            }
            if (!FloorAvailable)
            {
                unavailable.Add(Requirement.Floor);
            }
            if (!StairsAvailable)
            {
                unavailable.Add(Requirement.Stairs);
            }
            return unavailable;
        }
    }

    /// <summary>The scheduler config these settings imply.</summary>
    public SchedulerConfig SchedulerConfig
    {
        get
        {
            var config = SchedulerConfig.From(Preset, CustomSitMinutes, MicroEnabled);
            config.WorkingHours = WorkingHours;
            config.AwayThresholdSeconds = AwayThresholdMinutes * 60;
            config.AwayBehaviour = AwayBehaviour;
            return config;
        }
    }

    /// <summary>
    /// The micro-break toggle is hidden for short sit intervals: the bout is already under the
    /// thirty-minute threshold a micro-break exists to break up.
    /// </summary>
    public bool MicroToggleAvailable => Preset switch
    {
        PresetId.TwentyFiveFive => false,
        PresetId.Custom => CustomSitMinutes > 40,
        _ => true,
    };

    /// <summary>Records that the user accepted this version of the notice, now.</summary>
    public void AcceptNotice(string version, DateTimeOffset at)
    {
        AcceptedNoticeVersion = version;
        AcceptedNoticeAt = at;
    }

    /// <summary>Every assignment writes, even of the value already held, as Swift's <c>didSet</c> does.</summary>
    private void Set<T>(ref T field, T value, string key, JsonNode? encoded, [CallerMemberName] string? property = null)
    {
        field = value;
        defaults.Write(key, encoded);
        Changed(property);
    }

    private void Changed([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    private static JsonArray SortedArray(IEnumerable<string> values) =>
        new([.. values.Order(StringComparer.Ordinal).Select(item => (JsonNode?)item)]);

    // Reading. Each reader answers null for a missing key or a value of the wrong type, as
    // Swift's `defaults.object(forKey:) as? T` does, so the default stands.

    private static bool? Bool(ISettingsBackend defaults, string key) =>
        defaults.Read(key) is JsonValue value && value.TryGetValue<bool>(out var result) ? result : null;

    private static int? Int(ISettingsBackend defaults, string key) =>
        defaults.Read(key) is JsonValue value && value.TryGetValue<int>(out var result) ? result : null;

    private static string? String(ISettingsBackend defaults, string key) =>
        defaults.Read(key) is JsonValue value && value.TryGetValue<string>(out var result) ? result : null;

    private static TEnum? Raw<TEnum>(ISettingsBackend defaults, string key)
        where TEnum : struct, Enum =>
        String(defaults, key) is { } raw ? RawValues.From<TEnum>(raw) : null;

    private static List<string>? Strings(ISettingsBackend defaults, string key)
    {
        if (defaults.Read(key) is not JsonArray array)
        {
            return null;
        }
        var strings = new List<string>();
        foreach (var item in array)
        {
            if (item is not JsonValue value || !value.TryGetValue<string>(out var text))
            {
                // `stringArray(forKey:)` answers nil for an array holding anything but strings.
                return null;
            }
            strings.Add(text);
        }
        return strings;
    }

    /// <summary>The raw values that still name a case; one a later build dropped is skipped.</summary>
    private static HashSet<TEnum> RawSet<TEnum>(ISettingsBackend defaults, string key)
        where TEnum : struct, Enum =>
        [.. (Strings(defaults, key) ?? []).Select(RawValues.From<TEnum>).OfType<TEnum>()];

    private static DateTimeOffset? Date(ISettingsBackend defaults, string key) =>
        String(defaults, key) is { } text
        && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var date)
            ? date
            : null;

    /// <summary>The shape Swift's <c>JSONEncoder</c> writes for <c>WorkingHours</c>.</summary>
    private static JsonObject EncodeWorkingHours(WorkingHours hours) => new()
    {
        ["days"] = new JsonArray([.. hours.Days.Select(day => (JsonNode?)new JsonObject
        {
            ["enabled"] = day.Enabled,
            ["endMinutes"] = day.EndMinutes,
            ["startMinutes"] = day.StartMinutes,
        })]),
    };

    /// <summary>
    /// Decoding goes through the validating constructor, which falls back to nine to six for a
    /// saved blob with the wrong number of days. A blob that will not decode reads as no setting.
    /// </summary>
    private static WorkingHours? ReadWorkingHours(ISettingsBackend defaults)
    {
        if (defaults.Read(Key.WorkingHours) is not JsonObject json || json["days"] is not JsonArray days)
        {
            return null;
        }
        var parsed = new List<DayHours>();
        foreach (var item in days)
        {
            if (item is not JsonObject day
                || day["enabled"] is not JsonValue enabled || !enabled.TryGetValue<bool>(out var isEnabled)
                || day["startMinutes"] is not JsonValue start || !start.TryGetValue<int>(out var startMinutes)
                || day["endMinutes"] is not JsonValue end || !end.TryGetValue<int>(out var endMinutes))
            {
                return null;
            }
            parsed.Add(new DayHours(isEnabled, startMinutes, endMinutes));
        }
        return new WorkingHours(parsed);
    }
}
