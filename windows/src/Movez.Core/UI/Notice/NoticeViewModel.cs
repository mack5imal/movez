using System.ComponentModel;
using System.Globalization;
using Movez.Core.Notice;
using Movez.Core.Scheduler;
using Movez.Core.Settings;

namespace Movez.Core.UI.Notice;

/// <summary>What the notice window is showing and what its buttons do.</summary>
/// <remarks>
/// Two modes. At launch, before anything is scheduled, the notice has to be accepted: Quit is always
/// there, and "I understand and agree" only comes alive once the end of the notice has been on
/// screen, so nobody can accept a page they never saw. From Settings it is read-only. The fields are
/// declared in Swift's order: <c>ScreenStateReplayTests</c> writes them out and compares them with
/// the Mac's.
/// </remarks>
public sealed class NoticeViewModel : INotifyPropertyChanged
{
    public enum NoticeMode
    {
        Accept,
        Read,
    }

    private readonly HealthNotice notice;
    private readonly NoticeMode mode;
    private readonly SettingsStore settings;
    private readonly Func<DateTimeOffset> now;
    private readonly Action onAgree;
    private readonly Action onQuit;
    private readonly Action onClose;

    /// <summary>Set once the end of the notice has scrolled into view, and never unset.</summary>
    private bool reachedEnd;

    private bool agreed;

    public NoticeViewModel(
        HealthNotice notice,
        NoticeMode mode,
        SettingsStore settings,
        Func<DateTimeOffset>? now = null,
        Action? onAgree = null,
        Action? onQuit = null,
        Action? onClose = null)
    {
        this.notice = notice;
        this.mode = mode;
        this.settings = settings;
        this.now = now ?? (() => DateTimeOffset.UtcNow);
        this.onAgree = onAgree ?? (() => { });
        this.onQuit = onQuit ?? (() => { });
        this.onClose = onClose ?? (() => { });
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public HealthNotice Notice => notice;

    public NoticeMode Mode => mode;

    public bool ReachedEnd => reachedEnd;

    public bool CanAgree => mode == NoticeMode.Accept && reachedEnd && !agreed;

    public void EndReached()
    {
        reachedEnd = true;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReachedEnd)));
    }

    /// <summary>
    /// Records this version as accepted, now, and lets the app start. Only once: a second press
    /// while the window fades must not start a second coordinator.
    /// </summary>
    public void Agree()
    {
        if (!CanAgree)
        {
            return;
        }
        agreed = true;
        settings.AcceptNotice(notice.Version, now());
        onAgree();
    }

    public void Quit() => onQuit();

    public void Close() => onClose();

    /// <summary>"Notice version 1.0 · Effective October 19, 2026"</summary>
    public string VersionLine
    {
        get
        {
            var effective = notice.Effective.Length == 0 ? "" : $" · {notice.Effective}";
            return $"Notice version {notice.Version}{effective}";
        }
    }

    /// <summary>Under the buttons: why agree is not available yet.</summary>
    public string? Hint => mode == NoticeMode.Accept && !reachedEnd ? "Scroll to the end to continue." : null;

    /// <summary>Read mode's footer: "You accepted version 1.0 on Oct 26, 2026."</summary>
    public string? AcceptedLine =>
        mode == NoticeMode.Read && settings.AcceptedNoticeVersion is { } version && settings.AcceptedNoticeAt is { } date
            ? $"You accepted version {version} on {DateText(date)}."
            : null;

    /// <summary>
    /// "Oct 26, 2026", the same in Settings and here: Swift's day, abbreviated month and year as
    /// the Mac's US English sets them, in the machine's zone, whatever the PC's culture.
    /// </summary>
    public static string DateText(DateTimeOffset date) =>
        TimeZoneInfo.ConvertTime(date, SchedulerCalendar.AutoupdatingCurrent.TimeZone)
            .ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
}
