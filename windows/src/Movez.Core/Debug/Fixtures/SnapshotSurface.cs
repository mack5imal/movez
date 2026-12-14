using Movez.Core.Library;

namespace Movez.Core.Debug.Fixtures;

/// <summary>
/// Every surface the snapshot renderer can draw, with the Mac's raw values, so a Windows PNG and
/// its Mac twin in <c>build/snapshots/</c> share a name and <c>screen-states.json</c> is keyed the
/// same way.
/// </summary>
public enum SnapshotSurface
{
    [RawValue("gallery")] Gallery,
    [RawValue("overlay-full")] OverlayFull,
    [RawValue("overlay-leadin")] OverlayLeadIn,
    [RawValue("overlay-paused")] OverlayPaused,
    [RawValue("overlay-side")] OverlaySide,
    [RawValue("overlay-long-name")] OverlayLongName,
    [RawValue("overlay-strength-set")] OverlayStrengthSet,
    [RawValue("overlay-strength-warmup")] OverlayStrengthWarmUp,
    [RawValue("overlay-strength-leadin")] OverlayStrengthLeadIn,
    [RawValue("overlay-strength-rest")] OverlayStrengthRest,
    [RawValue("overlay-strength-cooldown")] OverlayStrengthCoolDown,
    [RawValue("overlay-strength-side")] OverlayStrengthSide,
    [RawValue("overlay-strength-hold")] OverlayStrengthHold,
    [RawValue("overlay-strength-paused")] OverlayStrengthPaused,
    [RawValue("overlay-strength-reduced-motion")] OverlayStrengthReducedMotion,
    [RawValue("overlay-strength-long-dose")] OverlayStrengthLongDose,
    [RawValue("overlay-strength-relaxed")] OverlayStrengthRelaxed,
    [RawValue("overlay-endrange")] OverlayEndRange,
    [RawValue("overlay-endrange-leadin")] OverlayEndRangeLeadIn,
    [RawValue("overlay-endrange-side")] OverlayEndRangeSide,
    [RawValue("overlay-endrange-paused")] OverlayEndRangePaused,
    [RawValue("headsup")] HeadsUp,
    [RawValue("headsup-deferred")] HeadsUpDeferred,
    [RawValue("micro-countin")] MicroCountIn,
    [RawValue("micro-first-leadin")] MicroFirstLeadIn,
    [RawValue("micro-running")] MicroRunning,
    [RawValue("micro-leadin")] MicroLeadIn,
    [RawValue("micro-second")] MicroSecond,
    [RawValue("micro-side")] MicroSide,
    [RawValue("headsup-strength")] HeadsUpStrength,
    [RawValue("headsup-strength-endrange")] HeadsUpStrengthEndRange,
    [RawValue("headsup-strength-deferred")] HeadsUpStrengthDeferred,
    [RawValue("micro-strength-countin")] MicroStrengthCountIn,
    [RawValue("micro-strength-leadin")] MicroStrengthLeadIn,
    [RawValue("micro-strength-running")] MicroStrengthRunning,
    [RawValue("micro-strength-side")] MicroStrengthSide,
    [RawValue("micro-strength-second")] MicroStrengthSecond,
    [RawValue("micro-strength-long-text")] MicroStrengthLongText,
    [RawValue("toast")] Toast,
    [RawValue("menu-sitting")] MenuSitting,
    [RawValue("menu-paused")] MenuPaused,
    [RawValue("menu-offhours")] MenuOffHours,
    [RawValue("menu-away")] MenuAway,
    [RawValue("menu-strength")] MenuStrength,
    [RawValue("menu-strength-paused")] MenuStrengthPaused,
    [RawValue("menu-strength-offhours")] MenuStrengthOffHours,
    [RawValue("menu-strength-away")] MenuStrengthAway,
    [RawValue("menu-icon")] MenuIcon,
    [RawValue("menu-icon-strength")] MenuIconStrength,
    [RawValue("menu-icons")] MenuIcons,
    [RawValue("menu-icons-paused")] MenuIconsPaused,
    [RawValue("menu-icons-offhours")] MenuIconsOffHours,
    [RawValue("mode-badges")] ModeBadges,
    [RawValue("menu-notice")] MenuNotice,
    [RawValue("settings")] Settings,
    [RawValue("settings-hours")] SettingsHours,
    [RawValue("settings-library")] SettingsLibrary,
    [RawValue("settings-exceptions")] SettingsExceptions,
    [RawValue("settings-custom")] SettingsCustom,
    [RawValue("settings-strength")] SettingsStrength,
    [RawValue("settings-strength-library")] SettingsStrengthLibrary,
    [RawValue("settings-strength-setup")] SettingsStrengthSetup,
    [RawValue("debug")] Debug,
    [RawValue("notice")] Notice,
    [RawValue("notice-end")] NoticeEnd,
    [RawValue("notice-read")] NoticeRead,
}

/// <summary>Which table of fixtures draws a surface. Swift's <c>SnapshotSurface.Family</c>.</summary>
public enum SnapshotFamily
{
    Gallery,
    Panel,
    Micro,
    StrengthPanel,
    Menu,
    ModeSheet,
    Settings,
    Notice,
    Overlay,
    StrengthOverlay,
}

/// <summary>A surface's size in points.</summary>
public readonly record struct SnapshotSize(double Width, double Height);

public static class SnapshotSurfaceExtensions
{
    /// <summary>A 1440×900 display, which is what the handoff's overlay screenshots are drawn on.</summary>
    public static readonly SnapshotSize Screen = new(1440, 900);

    /// <summary>Enough of a desktop around a floating panel to show where on it the panel sits.</summary>
    public static readonly SnapshotSize PanelCanvas = new(680, 420);

    public static readonly SnapshotSize ToastCanvas = new(680, 320);

    /// <summary>Enough desktop to show the menu hanging from its bar.</summary>
    public static readonly SnapshotSize MenuCanvas = new(560, 460);

    /// <summary>The Settings window, as the Mac's <c>SettingsScreen.size</c>.</summary>
    public static readonly SnapshotSize SettingsScreen = new(760, 700);

    /// <summary>The health and safety notice, as the Mac's <c>NoticeScreen.size</c>.</summary>
    public static readonly SnapshotSize NoticeScreen = new(720, 760);

    public static IReadOnlyList<SnapshotSurface> AllCases => RawValues.AllCases<SnapshotSurface>();

    public static string RawValue(this SnapshotSurface surface) => RawValues.Of(surface);

    public static SnapshotSurface? From(string raw) => RawValues.From<SnapshotSurface>(raw);

    /// <summary>The point size the surface is rendered at.</summary>
    public static SnapshotSize Size(this SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.Gallery => new SnapshotSize(1400, 2900),
        SnapshotSurface.Toast => ToastCanvas,
        SnapshotSurface.MenuIcon or SnapshotSurface.MenuIconStrength => new SnapshotSize(880, 260),
        SnapshotSurface.MenuIcons or SnapshotSurface.MenuIconsPaused or SnapshotSurface.MenuIconsOffHours => new SnapshotSize(1280, 640),
        SnapshotSurface.ModeBadges => new SnapshotSize(1280, 1000),
        SnapshotSurface.Debug => new SnapshotSize(SettingsScreen.Width, 1_500),
        _ => surface.Family() switch
        {
            SnapshotFamily.Panel or SnapshotFamily.Micro or SnapshotFamily.StrengthPanel => PanelCanvas,
            SnapshotFamily.Menu => MenuCanvas,
            SnapshotFamily.Settings => SettingsScreen,
            SnapshotFamily.Notice => NoticeScreen,
            _ => Screen,
        },
    };

    /// <summary>
    /// Which table of fixtures draws the surface. Every case is listed, so a new surface is given a
    /// family on purpose rather than falling through to the Movement overlay.
    /// </summary>
    public static SnapshotFamily Family(this SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.Gallery => SnapshotFamily.Gallery,
        SnapshotSurface.HeadsUp or SnapshotSurface.HeadsUpDeferred or SnapshotSurface.Toast => SnapshotFamily.Panel,
        SnapshotSurface.MicroCountIn or SnapshotSurface.MicroFirstLeadIn or SnapshotSurface.MicroRunning
            or SnapshotSurface.MicroLeadIn or SnapshotSurface.MicroSecond or SnapshotSurface.MicroSide => SnapshotFamily.Micro,
        SnapshotSurface.HeadsUpStrength or SnapshotSurface.HeadsUpStrengthEndRange or SnapshotSurface.HeadsUpStrengthDeferred
            or SnapshotSurface.MicroStrengthCountIn or SnapshotSurface.MicroStrengthLeadIn or SnapshotSurface.MicroStrengthRunning
            or SnapshotSurface.MicroStrengthSide or SnapshotSurface.MicroStrengthSecond
            or SnapshotSurface.MicroStrengthLongText => SnapshotFamily.StrengthPanel,
        SnapshotSurface.MenuSitting or SnapshotSurface.MenuPaused or SnapshotSurface.MenuOffHours or SnapshotSurface.MenuAway
            or SnapshotSurface.MenuNotice or SnapshotSurface.MenuStrength or SnapshotSurface.MenuStrengthPaused
            or SnapshotSurface.MenuStrengthOffHours or SnapshotSurface.MenuStrengthAway => SnapshotFamily.Menu,
        SnapshotSurface.MenuIcon or SnapshotSurface.MenuIconStrength or SnapshotSurface.MenuIcons or SnapshotSurface.MenuIconsPaused
            or SnapshotSurface.MenuIconsOffHours or SnapshotSurface.ModeBadges => SnapshotFamily.ModeSheet,
        SnapshotSurface.Settings or SnapshotSurface.SettingsHours or SnapshotSurface.SettingsLibrary or SnapshotSurface.SettingsExceptions
            or SnapshotSurface.SettingsCustom or SnapshotSurface.SettingsStrength or SnapshotSurface.SettingsStrengthLibrary
            or SnapshotSurface.SettingsStrengthSetup or SnapshotSurface.Debug => SnapshotFamily.Settings,
        SnapshotSurface.Notice or SnapshotSurface.NoticeEnd or SnapshotSurface.NoticeRead => SnapshotFamily.Notice,
        SnapshotSurface.OverlayFull or SnapshotSurface.OverlayLeadIn or SnapshotSurface.OverlayPaused or SnapshotSurface.OverlaySide
            or SnapshotSurface.OverlayLongName => SnapshotFamily.Overlay,
        SnapshotSurface.OverlayStrengthSet or SnapshotSurface.OverlayStrengthWarmUp or SnapshotSurface.OverlayStrengthLeadIn
            or SnapshotSurface.OverlayStrengthRest or SnapshotSurface.OverlayStrengthCoolDown or SnapshotSurface.OverlayStrengthSide
            or SnapshotSurface.OverlayStrengthHold or SnapshotSurface.OverlayStrengthPaused or SnapshotSurface.OverlayStrengthReducedMotion
            or SnapshotSurface.OverlayStrengthLongDose or SnapshotSurface.OverlayStrengthRelaxed or SnapshotSurface.OverlayEndRange
            or SnapshotSurface.OverlayEndRangeLeadIn or SnapshotSurface.OverlayEndRangeSide
            or SnapshotSurface.OverlayEndRangePaused => SnapshotFamily.StrengthOverlay,
        _ => throw new ArgumentOutOfRangeException(nameof(surface), surface, "a surface with no family"),
    };
}
