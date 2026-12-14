using Movez.Core.Modes;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Debug.Fixtures;

/// <summary>
/// What the tray menu snapshot is drawn from: the menu's state, and whether the health and safety
/// notice is still waiting, in which case the menu offers only the notice. Swift's
/// <c>MenuSnapshot</c>'s inputs, which <c>screen-states.json</c> records for every menu surface.
/// </summary>
public sealed record MenuSnapshot(MenuBarState State, bool PendingNotice = false);

/// <summary>
/// The tray icon at the moments worth looking at, drawn large enough to judge, wearing one mode's
/// glyph: Swift's <c>MenuIconStrip</c>'s inputs.
/// </summary>
public sealed record MenuIconStrip
{
    public MenuIconStrip(ModeDefinition? definition = null)
    {
        Definition = definition ?? BreakModeExtensions.Fallback.Definition();
    }

    /// <summary>The mode whose glyph sits in the circle.</summary>
    public ModeDefinition Definition { get; }

    /// <summary>One icon in the strip: its mode, how much of the bout has gone, and what it is labelled.</summary>
    public sealed record Sample(MenuBarMode Mode, double Fraction, string Caption, string Label);

    public static IReadOnlyList<Sample> Samples { get; } =
    [
        new(MenuBarMode.Sitting, 0, "fresh bout", "55m"),
        new(MenuBarMode.Sitting, 0.42, "42% elapsed", "32m"),
        new(MenuBarMode.Sitting, 0.9, "90% elapsed", "6m"),
        new(MenuBarMode.Paused, 0, "paused", "‖ 42m"),
        new(MenuBarMode.Away, 0, "away", "—"),
        new(MenuBarMode.OffHours, 0, "off hours", ""),
    ];

    /// <summary>Drawn well above the tray's 18 pt so the arc and the glyph are actually judgeable.</summary>
    public const double DrawSize = 54;
}

/// <summary>
/// The tray icon in every mode at one moment, large and then at its real size: Swift's
/// <c>MenuIconSheet</c>'s inputs.
/// </summary>
public sealed record MenuIconSheet(MenuBarMode Mode)
{
    /// <summary>The state every icon on the sheet is drawn from.</summary>
    public MenuBarState IconState => new()
    {
        Mode = Mode,
        MinutesRemaining = Mode == MenuBarMode.Paused ? 42 : 32,
        ElapsedFraction = 0.42,
    };

    public string Title => Mode switch
    {
        MenuBarMode.Sitting => "Sitting · 42% of the bout elapsed · 32 min left",
        MenuBarMode.Paused => "Paused · dashed ring, no progress · 42 min left in the pause",
        MenuBarMode.OffHours => "Off hours · ring and glyph quieter, no label",
        _ => "Away · solid ring, label —",
    };
}

/// <summary>Every mode's badge in every size the design uses. It has no inputs: the sheet draws <see cref="SnapshotFixtures.SheetModes"/>.</summary>
public sealed record ModeBadgeSheet;

/// <summary>
/// The design-system gallery's own state: the controls it shows switched on and off and a picked
/// preset and focus. Swift's <c>GalleryView</c> holds these as <c>@State</c>; they are its only
/// inputs.
/// </summary>
public sealed record GalleryInputs
{
    public bool ToggleOn { get; init; } = true;

    public bool ToggleOff { get; init; }

    public string Preset { get; init; } = "55/5";

    public string Focus { get; init; } = "More upper back";
}
