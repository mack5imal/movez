using System.ComponentModel;
using Movez.Core.App;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;

namespace Movez.Core.UI.MenuBar;

/// <summary>
/// The app-wide request to open the settings window, which the tray menu's "Settings…" row and a
/// mode that needs its setup both make: the port of the Mac's <c>movezOpenSettings</c> notification.
/// </summary>
/// <remarks>
/// The settings window subscribes; the mode rides along, as the notification's
/// <c>modeSetupKey</c> does, so the window can show that mode's setup sheet.
/// </remarks>
public static class OpenSettingsRequests
{
    /// <summary>The key the Mac's notification carries the mode under, kept for the logs.</summary>
    public const string ModeSetupKey = "modeSetup";

    /// <summary>Raised with the raw value of the mode whose setup to show, or null for plain Settings.</summary>
    public static event Action<string?>? Requested;

    public static void Post(string? modeSetup = null) => Requested?.Invoke(modeSetup);
}

/// <summary>
/// Turns the coordinator into the two things the tray needs: the glyph and its countdown, and the
/// menu behind them.
/// </summary>
/// <remarks>
/// It reads the coordinator and never writes to it except through the intents, which is what keeps
/// the menu honest: every number it shows is the scheduler's, not its own. The Mac rebuilds on the
/// coordinator's <c>objectWillChange</c> at the next turn of the run loop; here the coordinator's
/// <see cref="AppCoordinator.PropertyChanged"/> is passed through <c>dispatch</c>, which the app
/// points at its dispatcher and tests leave running inline.
/// </remarks>
public sealed class MenuBarViewModel : INotifyPropertyChanged
{
    private readonly AppCoordinator coordinator;

    /// <summary>Told when a mode request needs a setup shown instead of switching.</summary>
    private readonly Action<ModeSwitchAction> onModeAction;

    private readonly Action onQuit;
    private MenuBarState state = new();

    public MenuBarViewModel(
        AppCoordinator coordinator,
        Action<ModeSwitchAction>? onModeAction = null,
        Action<Action>? dispatch = null,
        Action? onQuit = null)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        this.coordinator = coordinator;
        this.onModeAction = onModeAction ?? OpenSetup;
        this.onQuit = onQuit ?? (() => { });
        var post = dispatch ?? (action => action());
        coordinator.PropertyChanged += (_, _) => post(Refresh);
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public MenuBarState State
    {
        get => state;
        private set
        {
            state = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        }
    }

    public string LabelText => State.LabelText;

    /// <summary>
    /// The menu's actions. <paramref name="closeMenu"/> dismisses the menu; it is handed in by the
    /// view that hosts it, because only the view knows how to close its flyout.
    /// </summary>
    public MenuBarActions Actions(Action? closeMenu = null)
    {
        var close = closeMenu ?? (() => { });
        return new MenuBarActions
        {
            TakeBreakNow = TakeBreakNow,
            MakeDue = MakeDue,
            Pause = Pause,
            Resume = Resume,
            ExtendPause = ExtendPause,
            StartSession = StartSession,
            EndSession = EndSession,
            SelectMode = id => SelectMode(id, close),
            TogglePauseOptions = TogglePauseOptions,
            ToggleExtendOptions = ToggleExtendOptions,
            OpenSettings = OpenSettings,
            Quit = Quit,
        };
    }

    // Intents

    public void TakeBreakNow()
    {
        coordinator.TakeBreakNow();
        CollapseRows();
    }

    public void MakeDue(int minutes)
    {
        coordinator.MakeDue(minutes * 60);
        Refresh();
    }

    public void Pause(PauseOption option)
    {
        coordinator.Pause(option.Seconds());
        CollapseRows();
    }

    public void Resume()
    {
        coordinator.Resume();
        CollapseRows();
    }

    public void ExtendPause(PauseOption option)
    {
        coordinator.ExtendPause(option.Seconds() ?? 0);
        Refresh();
    }

    public void StartSession()
    {
        coordinator.StartSession();
        CollapseRows();
    }

    public void EndSession()
    {
        coordinator.EndSession();
        CollapseRows();
    }

    /// <summary>The mode row's click, through the same switch Settings uses.</summary>
    /// <remarks>
    /// A mode that is ready switches at once, from the next break. One that still needs its setup
    /// (Strength, the first time) leaves the mode where it was, closes the menu and asks for
    /// Settings to open at the setup: the setup is a sheet in the settings window, and a menu left
    /// open over it would sit on top of the question being asked.
    /// </remarks>
    public void SelectMode(string id, Action closeMenu)
    {
        ArgumentNullException.ThrowIfNull(closeMenu);
        if (RawValues.From<BreakMode>(id) is not { } mode || mode == coordinator.Settings.Mode)
        {
            return;
        }
        if (ModeSwitch.Request(mode, coordinator.Settings) is { } action)
        {
            closeMenu();
            onModeAction(action);
        }
        else
        {
            coordinator.SettingsChanged();
            Refresh();
        }
    }

    /// <summary>Asks the settings window to open at a mode's setup.</summary>
    public static void OpenSetup(ModeSwitchAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        OpenSettingsRequests.Post(action.SetupMode.RawValue());
    }

    public void TogglePauseOptions() =>
        State = State with { PauseExpanded = !State.PauseExpanded, ExtendExpanded = false };

    public void ToggleExtendOptions() =>
        State = State with { ExtendExpanded = !State.ExtendExpanded, PauseExpanded = false };

    public static void OpenSettings() => OpenSettingsRequests.Post();

    public void Quit() => onQuit();

    private void CollapseRows()
    {
        State = State with { PauseExpanded = false, ExtendExpanded = false };
        Refresh();
    }

    // Building the state

    public void Refresh()
    {
        var now = coordinator.Clock.Now;
        var menu = coordinator.MenuState;
        var schedulerState = coordinator.Scheduler.State;
        var next = new MenuBarState
        {
            PauseExpanded = State.PauseExpanded,
            ExtendExpanded = State.ExtendExpanded,
            Mode = Mode(menu.Mode),
            BreakMode = menu.BreakMode,
            IsAdHocSession = coordinator.Scheduler.Snapshot.AdHocSession,
            StorageWarning = coordinator.StorageProblem,
            IsBreaking = schedulerState.IsBreakSurfaceVisible,
            BreakLabel = BreakLabel(schedulerState),
            MakeDueAvailable = schedulerState is SchedulerState.Sitting,
        };
        if (schedulerState is SchedulerState.FullBreak)
        {
            next.TakeBreakAvailable = false;
            next.PauseAvailable = false;
        }

        switch (next.Mode)
        {
            case MenuBarMode.Sitting:
                ApplySitting(next, now);
                break;
            case MenuBarMode.Paused:
                ApplyPaused(next, now);
                break;
            case MenuBarMode.OffHours:
                ApplyOffHours(next, now);
                break;
            default:
                ApplyAway(next, now);
                break;
        }
        // The coordinator publishes every two seconds; the tray only changes once a minute.
        // Assigning an identical state would redraw the tray icon for nothing.
        if (next == State)
        {
            return;
        }
        State = next;
    }

    private void ApplySitting(MenuBarState next, DateTimeOffset now)
    {
        var countdown = Countdown(coordinator.Scheduler.State, coordinator.Scheduler.Snapshot, coordinator.Scheduler.Config, now);
        next.MinutesRemaining = Minutes(countdown.Remaining);
        next.ElapsedFraction = IconFraction(countdown.Remaining, countdown.Length);
        next.Title = countdown.WaitingTitle ?? MenuBarState.TitleFor(MenuBarMode.Sitting, next.MinutesRemaining);
        // Movement routines have no names to preview, and the title already says when the break
        // is. A mode that plans its day names where in the day the next break falls.
        next.Subtitle = coordinator.MenuState.DayProgress?.MenuSubtitle() ?? "";
        // The bout in progress counts too: a skip leaves it running, and it is measured into the
        // history only when it ends, which a morning of skips never does (APP-5).
        var stats = coordinator.History.Stats(now);
        if (coordinator.RunningBoutSeconds(now) is { } running)
        {
            stats.LongestBoutSeconds = Math.Max(stats.LongestBoutSeconds, running);
        }
        ApplyStats(next, "Today", stats);
    }

    /// <summary>
    /// What the sitting header counts down to, how long that countdown is, and, for a break that is
    /// already due and waiting, the title that says so.
    /// </summary>
    public readonly record struct CountdownInfo(int Remaining, int Length, string? WaitingTitle = null);

    /// <summary>
    /// A snooze leaves the original due time behind it, in the past: the break comes back when the
    /// snooze ends, so that is what the countdown runs to (UI-6). A break that has fallen due and is
    /// waiting for a keystroke or for a call to end has nothing to count down.
    /// </summary>
    public static CountdownInfo Countdown(SchedulerState state, SchedulerSnapshot snapshot, SchedulerConfig config, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        var toBreak = new CountdownInfo(snapshot.SecondsUntilFullBreak(now) ?? 0, config.SitSeconds);
        return state switch
        {
            SchedulerState.Snoozed snoozed =>
                new CountdownInfo(Math.Max(0, (int)SwiftDate.Interval(snoozed.Until, now)), config.SnoozeSeconds),
            SchedulerState.PendingFull => new CountdownInfo(0, config.SitSeconds, MenuBarState.WaitingTitle(null)),
            SchedulerState.Suppressed { DeferredFullDue: not null } =>
                new CountdownInfo(0, config.SitSeconds, MenuBarState.WaitingTitle(snapshot.DeferredReason ?? SuppressionReason.Microphone)),
            _ => toBreak,
        };
    }

    /// <summary>
    /// How much of the icon's ring has gone, in hundredths. The 18 pt ring cannot draw anything
    /// finer, and a fraction that moved on every two-second tick made the state unequal on every
    /// publish, so the tray icon redrew all day for nothing (UI-16).
    /// </summary>
    public static double IconFraction(int remaining, int length)
    {
        if (length <= 0)
        {
            return 0;
        }
        var fraction = 1 - (double)remaining / length;
        // Swift's rounded() rounds halves away from zero.
        return Math.Round(Math.Max(0, Math.Min(1, fraction)) * 100, MidpointRounding.AwayFromZero) / 100;
    }

    /// <summary>
    /// Away, the countdown on show would be counting down an interval nobody is sitting through,
    /// and it reached zero and stayed there while the user was gone. The absence is the number
    /// worth showing instead.
    /// </summary>
    private void ApplyAway(MenuBarState next, DateTimeOffset now)
    {
        var away = coordinator.MenuState.AwaySeconds ?? 0;
        next.MinutesRemaining = Minutes(away);
        next.ElapsedFraction = 0;
        next.Title = MenuBarState.AwayTitle(away);
        if (coordinator.MenuState.DayProgress is { } progress)
        {
            // What the pause setting is holding: the countdown as it stood when the user went.
            var snapshot = coordinator.Scheduler.Snapshot;
            var held = snapshot.RemainingAtAwaySeconds
                ?? snapshot.SecondsUntilFullBreak(now)
                ?? coordinator.Scheduler.Config.SitSeconds;
            next.Subtitle = progress.AwaySubtitle(coordinator.Scheduler.Config.AwayBehaviour, Minutes(held));
        }
        else
        {
            next.Subtitle = MenuBarState.AwaySubtitle;
        }
        ApplyStats(next, "Today", coordinator.History.Stats(now));
    }

    private void ApplyPaused(MenuBarState next, DateTimeOffset now)
    {
        var until = coordinator.MenuState.PausedUntil;
        var pauseLeft = until is { } end ? Math.Max(0, (int)SwiftDate.Interval(end, now)) : 0;
        var held = coordinator.Scheduler.Snapshot.RemainingAtPauseSeconds
            ?? coordinator.Settings.SchedulerConfig.SitSeconds;
        next.MinutesRemaining = Minutes(pauseLeft);
        next.PauseIndefinite = until is null;
        next.Title = MenuBarState.TitleFor(MenuBarMode.Paused, next.MinutesRemaining, until is null);
        next.Subtitle = MenuBarState.PausedSubtitle(until, Minutes(held));
        ApplyStats(next, "Today", coordinator.History.Stats(now));
    }

    /// <summary>Off hours the numbers on show are the last working day's, not an empty today.</summary>
    private void ApplyOffHours(MenuBarState next, DateTimeOffset now)
    {
        var config = coordinator.Settings.SchedulerConfig;
        next.Title = MenuBarState.TitleFor(MenuBarMode.OffHours, 0);
        next.Subtitle = MenuBarState.OffHoursSubtitle(coordinator.Scheduler.NextWorkingStart(now), now, config.Calendar);
        var last = coordinator.History.LastRecordedDay();
        var day = last is null ? "Today" : Capitalized(MenuBarState.DayPhrase(last.Date, now, config.Calendar));
        ApplyStats(next, day, last?.Stats ?? coordinator.History.Stats(now));
    }

    private static void ApplyStats(MenuBarState next, string day, History.DailyStats stats)
    {
        next.Stats = MenuBarState.StatsLine(day, stats);
        next.LongestBout = MenuBarState.LongestBoutLine(stats.LongestBoutSeconds);
    }

    /// <summary>Swift's <c>capitalized</c> on a one-word phrase: "today" reads "Today".</summary>
    private static string Capitalized(string word) =>
        word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();

    /// <summary>
    /// A break on screen is still the sitting menu: there is nothing else the user would want from
    /// the tray while one is running.
    /// </summary>
    public static MenuBarMode Mode(MenuMode menuMode) => menuMode switch
    {
        MenuMode.Paused => MenuBarMode.Paused,
        MenuMode.OffHours => MenuBarMode.OffHours,
        MenuMode.Away => MenuBarMode.Away,
        _ => MenuBarMode.Sitting,
    };

    public static string BreakLabel(SchedulerState state) => state switch
    {
        SchedulerState.MicroCountIn or SchedulerState.MicroRunning => "micro",
        SchedulerState.HeadsUp or SchedulerState.FullBreak => "break",
        _ => "",
    };

    /// <summary>Minutes, rounded up, so a countdown never shows "0 min" while it is still running.</summary>
    public static int Minutes(int seconds) => (int)Math.Ceiling(Math.Max(0, seconds) / 60.0);
}
