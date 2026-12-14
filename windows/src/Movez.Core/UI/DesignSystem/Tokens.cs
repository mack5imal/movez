namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// The design tokens a view model reads. Swift's <c>Tokens</c> also holds the colours and type,
/// which belong to the app; only the numbers that decide a view model's output live here.
/// </summary>
public static partial class Tokens
{
    // The tray icon's template ink at each state, as the alphas of Swift's iconTrack, iconPaused,
    // iconOffhours and iconAway.
    public const double IconTrackAlpha = 0.35;
    public const double IconPausedAlpha = 0.75;
    public const double IconOffhoursAlpha = 0.55;
    public const double IconAwayAlpha = 0.60;

    public static partial class Metric
    {
        /// <summary>The tray icon's size, in points.</summary>
        public const double MenuBarIcon = 18;

        /// <summary>The heads-up, micro-break and toast panels' width, in points.</summary>
        public const double PanelWidth = 400;

        /// <summary>The deferred heads-up widens to fit its badge.</summary>
        public const double PanelWidthDeferred = 420;
    }
}
