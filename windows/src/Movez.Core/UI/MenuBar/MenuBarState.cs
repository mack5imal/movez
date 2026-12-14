using System.Globalization;
using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.MenuBar;

/// <summary>How long "Pause for" and "Extend pause" offer to stay quiet.</summary>
public enum PauseOption
{
    [RawValue("fifteenMinutes")] FifteenMinutes,
    [RawValue("thirtyMinutes")] ThirtyMinutes,
    [RawValue("oneHour")] OneHour,
    [RawValue("twoHours")] TwoHours,
    [RawValue("restOfDay")] RestOfDay,
}

public static class PauseOptionExtensions
{
    public static IReadOnlyList<PauseOption> AllCases => RawValues.AllCases<PauseOption>();

    /// <summary>A pause already running can only be pushed out by a fixed amount.</summary>
    public static IReadOnlyList<PauseOption> Extendable { get; } =
        [PauseOption.FifteenMinutes, PauseOption.ThirtyMinutes, PauseOption.OneHour];

    public static string Id(this PauseOption option) => RawValues.Of(option);

    public static string Label(this PauseOption option) => option switch
    {
        PauseOption.FifteenMinutes => "15 m",
        PauseOption.ThirtyMinutes => "30 m",
        PauseOption.OneHour => "1 h",
        PauseOption.TwoHours => "2 h",
        _ => "Rest of day",
    };

    /// <summary>Null means "until the working day ends".</summary>
    public static int? Seconds(this PauseOption option) => option switch
    {
        PauseOption.FifteenMinutes => 15 * 60,
        PauseOption.ThirtyMinutes => 30 * 60,
        PauseOption.OneHour => 60 * 60,
        PauseOption.TwoHours => 2 * 60 * 60,
        _ => null,
    };
}

/// <summary>Swift's <c>MenuBarState.Mode</c>: which of the four menus the dropdown shows.</summary>
/// <remarks>
/// Top level rather than nested, because C# cannot nest a type under the same name as the
/// <see cref="MenuBarState.Mode"/> property that holds it.
/// </remarks>
public enum MenuBarMode
{
    [RawValue("sitting")] Sitting,
    [RawValue("paused")] Paused,
    [RawValue("offHours")] OffHours,

    /// <summary>Away from the desk. <see cref="MenuBarState.MinutesRemaining"/> carries the minutes gone, not the minutes left.</summary>
    [RawValue("away")] Away,
}

/// <summary>One action row in the dropdown: Swift's <c>MenuBarState.Row</c>.</summary>
public enum MenuBarRow
{
    TakeBreak,
    MakeDue,
    PauseFor,
    EndSession,
    Resume,
    ExtendPause,
    StartSession,
}

/// <summary>Everything the menu bar draws, as plain values.</summary>
/// <remarks>
/// The dropdown takes this rather than the view model, so a snapshot can render any mode exactly
/// without a coordinator, a scheduler or a history store anywhere near it. The properties are
/// declared in Swift's order: <c>ScreenStateReplayTests</c> writes them out field by field and
/// compares them with the Mac's.
/// </remarks>
public sealed record MenuBarState
{
    /// <summary>The minutes the menu offers to bring the next break forward by.</summary>
    public static readonly IReadOnlyList<int> MakeDueMinutes = [5, 10, 15, 30];

    /// <summary>
    /// The "Make due in" row's offers read as one phrase, which is what a screen reader says for
    /// the row; a test holds it to <see cref="MakeDueMinutes"/>.
    /// </summary>
    public const string MakeDueSummary = "5 · 10 · 15 · 30 min";

    public MenuBarMode Mode { get; set; } = MenuBarMode.Sitting;

    /// <summary>
    /// The mode the next break is built in; the tray icon wears its glyph and the mode row shows
    /// it selected.
    /// </summary>
    public BreakMode BreakMode { get; set; } = BreakModeExtensions.Fallback;

    /// <summary>The modes the mode row offers, in the order the definitions list them.</summary>
    public ValueList<ModeDefinition> Modes { get; set; } = new(ModeDefinition.All);

    public int MinutesRemaining { get; set; }

    /// <summary>0 at the start of a sitting bout, 1 when the break falls due.</summary>
    public double ElapsedFraction { get; set; }

    public string Title { get; set; } = "";

    public string Subtitle { get; set; } = "";

    public string Stats { get; set; } = "";

    public string LongestBout { get; set; } = "";

    /// <summary>Shown under the day's numbers when nothing can be saved.</summary>
    public string? StorageWarning { get; set; }

    public bool IsAdHocSession { get; set; }

    /// <summary>A break, heads-up or micro-break is on screen; the countdown label says so instead.</summary>
    public bool IsBreaking { get; set; }

    public string BreakLabel { get; set; } = "";

    public bool PauseExpanded { get; set; }

    public bool ExtendExpanded { get; set; }

    /// <summary>
    /// The scheduler is plainly sitting, the one state in which it moves the due time. Anywhere
    /// else "Make due in" did nothing when clicked, so it is not offered (DECISIONS 84).
    /// </summary>
    public bool MakeDueAvailable { get; set; } = true;

    /// <summary>False while a full break is on screen: the break the row would start is already running.</summary>
    public bool TakeBreakAvailable { get; set; } = true;

    /// <summary>
    /// False while a full break is on screen: the scheduler does not pause a running break, and
    /// the overlay has its own Pause (DECISIONS 84).
    /// </summary>
    public bool PauseAvailable { get; set; } = true;

    /// <summary>
    /// A pause with no end the clock knows. On the Mac it is a Focus pause; Windows never starts
    /// one (DECISIONS 94), but the menu keeps the field so it reads the ported scheduler whole.
    /// </summary>
    public bool PauseIndefinite { get; set; }

    /// <summary>
    /// The action rows for this state, in order. Kept here rather than in the view so a test can
    /// hold each row to the states where the scheduler acts on it.
    /// </summary>
    public IReadOnlyList<MenuBarRow> Rows
    {
        get
        {
            switch (Mode)
            {
                // Away offers what sitting does: someone reading this menu is back at the desk.
                case MenuBarMode.Sitting or MenuBarMode.Away:
                    var rows = new List<MenuBarRow>();
                    if (TakeBreakAvailable)
                    {
                        rows.Add(MenuBarRow.TakeBreak);
                    }
                    if (MakeDueAvailable)
                    {
                        rows.Add(MenuBarRow.MakeDue);
                    }
                    // A session started by hand ends by hand; pausing it would be the long way round.
                    if (IsAdHocSession)
                    {
                        rows.Add(MenuBarRow.EndSession);
                    }
                    else if (PauseAvailable)
                    {
                        rows.Add(MenuBarRow.PauseFor);
                    }
                    return rows;
                case MenuBarMode.Paused:
                    return PauseIndefinite
                        ? [MenuBarRow.Resume, MenuBarRow.TakeBreak]
                        : [MenuBarRow.Resume, MenuBarRow.ExtendPause, MenuBarRow.TakeBreak];
                default:
                    return [MenuBarRow.StartSession, MenuBarRow.TakeBreak];
            }
        }
    }

    /// <summary>"32m" · "‖ 42m" · "" — the text beside the tray icon.</summary>
    /// <remarks>
    /// The pause glyph rides in the text rather than in the icon: the handoff's menu bar reads
    /// "◌ ‖ 42m", and drawing it twice would be a stutter.
    /// </remarks>
    public string LabelText
    {
        get
        {
            if (IsBreaking)
            {
                return BreakLabel;
            }
            return Mode switch
            {
                MenuBarMode.Sitting => Invariant($"{MinutesRemaining}m"),
                // A pause with no end has no minutes, and "‖ 0m" read as about to resume.
                MenuBarMode.Paused => PauseIndefinite ? "‖" : Invariant($"‖ {MinutesRemaining}m"),
                MenuBarMode.OffHours => "",
                // A dash rather than a number: the countdown is not running, and it is not nothing
                // either, which is what an empty label means off hours.
                _ => "—",
            };
        }
    }

    /// <summary>The header disc shows what is left; the tray icon shows what has gone.</summary>
    public double DiscProgress => Math.Max(0, Math.Min(1, 1 - ElapsedFraction));

    public string DiscNumerals => Mode == MenuBarMode.Sitting ? Invariant($"{MinutesRemaining}") : "";

    public TimerDiscMode DiscMode => Mode switch
    {
        MenuBarMode.Sitting => new TimerDiscMode.Full(),
        MenuBarMode.Paused => new TimerDiscMode.Dashed(),
        // Away is empty, not dashed: dashed is the paused ring, and being away is not a pause.
        _ => new TimerDiscMode.Empty(),
    };

    /// <summary>Off hours, the only break available is one the user asks for.</summary>
    public static string TakeBreakLabel => "Take a break now";

    /// <summary>
    /// Paused, the row is present but quiet: taking a break by hand is always allowed, it just
    /// should not be the thing the eye lands on.
    /// </summary>
    public bool TakeBreakDimmed => Mode == MenuBarMode.Paused;

    // The strings. Swift's static title(mode:…) is TitleFor here: C# cannot give a method the
    // name of the Title property.

    public static string TitleFor(MenuBarMode mode, int minutesRemaining, bool indefinite = false) => mode switch
    {
        MenuBarMode.Sitting => Invariant($"Next break in {minutesRemaining} min"),
        MenuBarMode.Paused => indefinite ? "Paused" : Invariant($"Paused · {minutesRemaining} min left"),
        MenuBarMode.OffHours => "Off hours",
        _ => AwayTitle(minutesRemaining * 60),
    };

    /// <summary>"Away 42 min", and "Away 3 h 20 m" once minutes alone stop being readable.</summary>
    public static string AwayTitle(int seconds)
    {
        var minutes = Math.Max(0, seconds) / 60;
        return minutes < 120 ? Invariant($"Away {minutes} min") : $"Away {AppCoordinator.Duration(seconds)}";
    }

    /// <summary>
    /// A break that has fallen due and is waiting: for the user's next keystroke, or for a call,
    /// screen share or fullscreen app to end. "Next break in 0 min" said it was starting now.
    /// </summary>
    public static string WaitingTitle(SuppressionReason? reason) =>
        reason is { } known ? $"Break waiting for {known.Phrase()}" : "Break due";

    /// <summary>Not "paused": a pause is something the user asks for, with an end the menu can name.</summary>
    public const string AwaySubtitle = "Your countdown is on hold";

    /// <summary>
    /// "Countdown resumes at 15:00 with 23 min left", or without the time when the pause has no
    /// end the clock knows.
    /// </summary>
    public static string PausedSubtitle(DateTimeOffset? resumesAt, int remainingMinutes) =>
        resumesAt is { } at
            ? Invariant($"Countdown resumes at {MovezClock.Label(at)} with {remainingMinutes} min left")
            : Invariant($"Countdown resumes with {remainingMinutes} min left");

    /// <summary>"Breaks resume Monday at 9:00" — or today, or tomorrow, which read better than the day name.</summary>
    public static string OffHoursSubtitle(DateTimeOffset? nextStart, DateTimeOffset now, SchedulerCalendar? calendar = null)
    {
        if (nextStart is not { } start)
        {
            return "No working days are switched on";
        }
        return $"Breaks resume {DayPhrase(start, now, calendar)} at {MovezClock.Label(start)}";
    }

    /// <summary>"today", "tomorrow" or the English weekday name, judged in the calendar's zone.</summary>
    public static string DayPhrase(DateTimeOffset date, DateTimeOffset now, SchedulerCalendar? calendar = null)
    {
        var days = calendar ?? SchedulerCalendar.AutoupdatingCurrent;
        if (days.IsDateInSameDay(date, now))
        {
            return "today";
        }
        if (days.IsDateInSameDay(date, days.AddingDays(1, now)))
        {
            return "tomorrow";
        }
        // Swift's "EEEE" in the app's English: the day names are the invariant culture's.
        return TimeZoneInfo.ConvertTime(date, days.TimeZone).ToString("dddd", CultureInfo.InvariantCulture);
    }

    /// <summary>"Today · 1 snoozed · 1 skipped", or the last working day's name off hours.</summary>
    public static string StatsLine(string day, DailyStats stats) => $"{day} · {stats.Summary}";

    public static string LongestBoutLine(int seconds) => $"Longest sitting bout {AppCoordinator.Duration(seconds)}";

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>What the menu can ask the app to do. Defaults do nothing, which is what snapshots want.</summary>
public sealed class MenuBarActions
{
    public Action TakeBreakNow { get; set; } = () => { };

    public Action<int> MakeDue { get; set; } = _ => { };

    public Action<PauseOption> Pause { get; set; } = _ => { };

    public Action Resume { get; set; } = () => { };

    public Action<PauseOption> ExtendPause { get; set; } = _ => { };

    public Action StartSession { get; set; } = () => { };

    public Action EndSession { get; set; } = () => { };

    /// <summary>The mode row, with the id of the segment clicked.</summary>
    public Action<string> SelectMode { get; set; } = _ => { };

    public Action TogglePauseOptions { get; set; } = () => { };

    public Action ToggleExtendOptions { get; set; } = () => { };

    public Action OpenSettings { get; set; } = () => { };

    public Action Quit { get; set; } = () => { };
}

/// <summary>
/// A keyboard shortcut, in the two forms the menu needs: the key the view binds, and the glyphs the
/// row prints on the right.
/// </summary>
/// <remarks>
/// The Mac's ⌘, and ⌘Q. The tray flyout keeps the same keys, so the two apps' menus read alike;
/// the Windows window binds them with Ctrl.
/// </remarks>
public sealed record MenuShortcutSpec(char Key, string Label)
{
    public static MenuShortcutSpec Settings { get; } = new(',', "⌘,");

    public static MenuShortcutSpec Quit { get; } = new('q', "⌘Q");
}
