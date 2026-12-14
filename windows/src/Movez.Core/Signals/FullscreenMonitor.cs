namespace Movez.Core.Signals;

/// <summary>
/// Whether the frontmost app is filling a whole display — a presentation, a fullscreen video call,
/// a game. The port of <c>Sources/movez/Signals/FullscreenMonitor.swift</c>.
/// </summary>
/// <remarks>
/// Windows says most of this itself: <c>SHQueryUserNotificationState</c> reports a fullscreen app
/// (<c>QUNS_BUSY</c>), a Direct3D exclusive-mode game (<c>QUNS_RUNNING_D3D_FULL_SCREEN</c>) and
/// presentation mode (<c>QUNS_PRESENTATION_MODE</c>), the same test the shell uses to hold back its
/// own notifications (DECISIONS 112). The Mac's window-bounds comparison is kept behind it, for a
/// borderless window that fills its monitor without the shell counting it. The app the exceptions
/// name is the foreground window's process name, the spelling the settings' exceptions list stores.
/// Everything that decides is pure, and the platform reads are handed in lazily.
/// </remarks>
public sealed class FullscreenMonitor : IFullscreenSource
{
    /// <summary>How far a window's bounds may differ from the screen's and still count as fullscreen.</summary>
    public const double Tolerance = 1;

    private readonly string? ownBundleId;
    private readonly Func<string?> frontmost;
    private readonly Func<NotificationState?> notificationState;
    private readonly Func<IReadOnlyList<Bounds>> windows;
    private readonly Func<IReadOnlyList<Screen>> screens;

    public FullscreenMonitor(
        string? ownBundleId,
        Func<string?> frontmost,
        Func<NotificationState?> notificationState,
        Func<IReadOnlyList<Bounds>> windows,
        Func<IReadOnlyList<Screen>> screens)
    {
        ArgumentNullException.ThrowIfNull(frontmost);
        ArgumentNullException.ThrowIfNull(notificationState);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(screens);
        this.ownBundleId = ownBundleId;
        this.frontmost = frontmost;
        this.notificationState = notificationState;
        this.windows = windows;
        this.screens = screens;
    }

    public FullscreenReading Reading(IReadOnlySet<string> exceptions)
    {
        ArgumentNullException.ThrowIfNull(exceptions);
        if (frontmost() is not { } bundleId)
        {
            return FullscreenReading.None;
        }
        return Reading(bundleId, ownBundleId, exceptions, windows, screens, notificationState);
    }

    /// <summary>
    /// <c>QUERY_USER_NOTIFICATION_STATE</c>, with the shell's own values.
    /// </summary>
    public enum NotificationState
    {
        NotPresent = 1,
        Busy = 2,
        RunningD3DFullScreen = 3,
        PresentationMode = 4,
        AcceptsNotifications = 5,
        QuietTime = 6,
        App = 7,
    }

    /// <summary>A rectangle in screen coordinates (origin top-left), as <c>CGRect</c> is used on the Mac.</summary>
    public readonly record struct Bounds(double X, double Y, double Width, double Height)
    {
        public double MinX => X;

        public double MinY => Y;
    }

    /// <summary>
    /// One display, with the height of the strip a camera housing takes off its top. No Windows
    /// display has one, so the inset is always zero there; it is kept so the Mac's rule is ported whole.
    /// </summary>
    public readonly record struct Screen(Bounds Frame, double TopInset = 0)
    {
        /// <summary>
        /// The rects a fullscreen window on this display can occupy: the frame, and on a notched
        /// panel also the safe area below the camera housing.
        /// </summary>
        public IReadOnlyList<Bounds> FullscreenRects
        {
            get
            {
                if (TopInset <= 0)
                {
                    return [Frame];
                }
                var safeArea = new Bounds(Frame.MinX, Frame.MinY + TopInset, Frame.Width, Frame.Height - TopInset);
                return [Frame, safeArea];
            }
        }
    }

    /// <summary>The states in which the shell itself says a fullscreen app is in front.</summary>
    public static bool IsFullscreenState(NotificationState? state) =>
        state is NotificationState.Busy or NotificationState.RunningD3DFullScreen or NotificationState.PresentationMode;

    /// <summary>
    /// The decision on its own, so it can be tested without a desktop. Movez itself and the user's
    /// exceptions are answered before anything is read; then the shell's state, and only when that
    /// says no, the window list, the expensive part. Names compare without case, as Windows file
    /// names do.
    /// </summary>
    public static FullscreenReading Reading(
        string? bundleId,
        string? ownBundleId,
        IReadOnlySet<string> exceptions,
        Func<IReadOnlyList<Bounds>> windows,
        Func<IReadOnlyList<Screen>> screens,
        Func<NotificationState?>? notificationState = null)
    {
        ArgumentNullException.ThrowIfNull(exceptions);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(screens);
        if (bundleId is not null
            && (string.Equals(bundleId, ownBundleId, StringComparison.OrdinalIgnoreCase)
                || exceptions.Any(exception => string.Equals(exception, bundleId, StringComparison.OrdinalIgnoreCase))))
        {
            return new FullscreenReading(false, bundleId);
        }
        if (IsFullscreenState(notificationState?.Invoke()))
        {
            return new FullscreenReading(true, bundleId);
        }
        var displays = screens();
        var fullscreen = windows().Any(window => IsFullscreen(window, displays));
        return new FullscreenReading(fullscreen, bundleId);
    }

    /// <summary>True when the window covers any screen entirely, or a notched screen's safe area, within a point.</summary>
    public static bool IsFullscreen(Bounds windowBounds, IReadOnlyList<Screen> screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        return screens.SelectMany(screen => screen.FullscreenRects).Any(rect =>
            Math.Abs(windowBounds.Width - rect.Width) <= Tolerance
            && Math.Abs(windowBounds.Height - rect.Height) <= Tolerance
            && Math.Abs(windowBounds.MinX - rect.MinX) <= Tolerance
            && Math.Abs(windowBounds.MinY - rect.MinY) <= Tolerance);
    }
}
