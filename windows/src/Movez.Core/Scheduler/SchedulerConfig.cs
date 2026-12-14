using Movez.Core.Library;

namespace Movez.Core.Scheduler;

/// <summary>What a stretch away from the desk does to the countdowns, which the user chooses.</summary>
/// <remarks>
/// Either way it is not a break: nobody is moving on movez's say-so, and counting it as one let a
/// day spent in meetings run up the record without a single movement done.
/// </remarks>
public enum AwayBehaviour
{
    /// <summary>Both countdowns start again from the return.</summary>
    [RawValue("reset")] Reset,

    /// <summary>Both countdowns stand still while the user is gone and carry on from where they were.</summary>
    [RawValue("pause")] Pause,
}

/// <summary>Every tunable the scheduler reads, with the defaults from research §6.</summary>
/// <remarks>
/// A record struct, so it is a value as Swift's struct is. Swift's <c>Calendar</c> is a
/// <see cref="SchedulerCalendar"/>, which defaults to following the machine's time zone.
/// </remarks>
public record struct SchedulerConfig
{
    /// <summary>Custom presets run 15–120 minutes in five-minute steps.</summary>
    public const int CustomSitRangeMinutesLower = 15;
    public const int CustomSitRangeMinutesUpper = 120;
    public const int CustomSitStepMinutes = 5;

    public SchedulerConfig()
    {
    }

    public int SitSeconds { get; set; } = 55 * 60;

    /// <summary>
    /// Five one-minute movements, each after a five-second lead-in. The scheduler never looks
    /// inside a routine, so the figure is restated here rather than read off one; a test holds the
    /// two together. This is the Movement break's length and the starting value: the coordinator
    /// replaces it with each next break's planned length through <c>.breakLength</c>, because a
    /// strength or end-range break runs for its own.
    /// </summary>
    public int BreakSeconds { get; set; } = 325;

    public bool MicroEnabled { get; set; } = true;
    public int MicroEverySeconds { get; set; } = 1800;
    public int MicroMinGapBeforeFullSeconds { get; set; } = 600;

    /// <summary>
    /// The longest a micro-break runs: two thirty-second movements, each after a five-second
    /// lead-in. A single per-side movement runs sixty-five, and the panel, which knows which it
    /// is, ends it then; this is the backstop, and the length the half rule is measured against.
    /// </summary>
    public int MicroSeconds { get; set; } = 70;

    public int MicroCountInSeconds { get; set; } = 30;
    public int HeadsUpSeconds { get; set; } = 60;
    public int InputPauseSeconds { get; set; } = 10;
    public int InputWaitCapSeconds { get; set; } = 60;
    public int SnoozeSeconds { get; set; } = 300;
    public int MaxSnoozesPerBreak { get; set; } = 2;
    public int SkipDelaySeconds { get; set; } = 3;
    public double CompletionFraction { get; set; } = 0.5;
    public int AwayThresholdSeconds { get; set; } = 180;
    public AwayBehaviour AwayBehaviour { get; set; } = AwayBehaviour.Reset;
    public int WakeQuietSeconds { get; set; } = 60;
    public int PostSuppressionGraceSeconds { get; set; } = 120;
    public int DeferredBadgeSeconds { get; set; } = 1800;
    public int DeferredSnoozeAllowance { get; set; } = 1;
    public WorkingHours WorkingHours { get; set; } = WorkingHours.Standard;
    public SchedulerCalendar Calendar { get; set; } = SchedulerCalendar.AutoupdatingCurrent;

    /// <summary>
    /// The smallest sit interval a break can be completed at, in seconds — used by the
    /// completion rule's time half. Truncated toward zero, as Swift's <c>Int(_:)</c> is.
    /// </summary>
    public readonly int CompletionSeconds => (int)(BreakSeconds * CompletionFraction);

    /// <summary>
    /// Builds the config a preset implies. The 25/5 preset never serves micro-breaks: its bouts
    /// are already under the 30-minute threshold the micro-break exists to break up.
    /// </summary>
    public static SchedulerConfig From(
        PresetId preset,
        int? customSitMinutes = null,
        bool microOn = true,
        SchedulerCalendar? calendar = null)
    {
        var config = new SchedulerConfig { Calendar = calendar ?? SchedulerCalendar.AutoupdatingCurrent };
        switch (preset)
        {
            case PresetId.TwentyFiveFive:
                config.SitSeconds = 25 * 60;
                config.MicroEnabled = false;
                break;
            case PresetId.FiftyFiveFive:
                config.SitSeconds = 55 * 60;
                config.MicroEnabled = microOn;
                break;
            case PresetId.EightyFiveFive:
                config.SitSeconds = 85 * 60;
                config.MicroEnabled = microOn;
                break;
            case PresetId.Custom:
                var minutes = ClampCustom(customSitMinutes ?? 55);
                config.SitSeconds = minutes * 60;
                config.MicroEnabled = microOn && minutes > 40;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(preset), preset, null);
        }
        return config;
    }

    public static int ClampCustom(int minutes)
    {
        var stepped = minutes / CustomSitStepMinutes * CustomSitStepMinutes;
        return Math.Min(CustomSitRangeMinutesUpper, Math.Max(CustomSitRangeMinutesLower, stepped));
    }

    /// <summary>
    /// A hash that is stable across launches, unlike <c>GetHashCode</c>. Part of the menu's break
    /// preview key, so a settings change rebuilds the preview. FNV-1a's constants over each figure's
    /// 64-bit pattern, wrapping as Swift's <c>&amp;*</c> does.
    /// </summary>
    public readonly ulong StableHash
    {
        get
        {
            var hash = 0xCBF2_9CE4_8422_2325UL;
            void Mix(int value) => hash = unchecked((hash ^ (ulong)(long)value) * 0x0000_0100_0000_01B3UL);
            Mix(SitSeconds);
            Mix(BreakSeconds);
            Mix(MicroEnabled ? 1 : 0);
            Mix(MicroEverySeconds);
            Mix(MicroMinGapBeforeFullSeconds);
            Mix(HeadsUpSeconds);
            Mix(SnoozeSeconds);
            Mix(MaxSnoozesPerBreak);
            Mix(AwayThresholdSeconds);
            Mix(AwayBehaviour == AwayBehaviour.Reset ? 0 : 1);
            Mix(PostSuppressionGraceSeconds);
            foreach (var day in WorkingHours.Days)
            {
                Mix(day.Enabled ? 1 : 0);
                Mix(day.StartMinutes);
                Mix(day.EndMinutes);
            }
            return hash;
        }
    }
}
