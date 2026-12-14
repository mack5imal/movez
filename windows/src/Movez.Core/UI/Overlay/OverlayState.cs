using System.Globalization;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.Overlay;

/// <summary>Which half of a per-side block is running.</summary>
public enum BreakSide
{
    [RawValue("none")] None,
    [RawValue("left")] Left,
    [RawValue("right")] Right,
}

public static class BreakSideExtensions
{
    /// <summary>
    /// Spelled out rather than derived from the raw value, so the words on the toggle are the
    /// design's and a renamed case cannot change them.
    /// </summary>
    public static string Label(this BreakSide side) => side switch
    {
        BreakSide.Left => "Left",
        BreakSide.Right => "Right",
        _ => "",
    };

    public static int Index(this BreakSide side) => side == BreakSide.Right ? 1 : 0;
}

/// <summary>Where the overlay's view model is in its break. Swift's <c>OverlayState.Phase</c>.</summary>
/// <remarks>
/// The view has nothing to draw for a finished break: it leaves the screen as it ends, with no end
/// screen (DECISIONS 76).
/// </remarks>
public enum OverlayPhase
{
    Running,
    Complete,
}

/// <summary>Everything the overlay draws, as plain values.</summary>
/// <remarks>
/// The view takes this rather than the view model, so a snapshot can render any state exactly
/// without a clock, a scheduler or a history store anywhere near it. Swift's is a struct whose
/// fields are set one by one; this is a record with settable properties, copied with <c>with</c>.
/// The properties are declared in Swift's order, which is the order the reference dump writes.
/// </remarks>
public sealed record OverlayState
{
    /// <summary>
    /// The heads-up's and the overlay's eyebrow. Routines have no names: they are drawn at random,
    /// and a title could only describe whichever region the draw landed on.
    /// </summary>
    public const string MovementBreakEyebrow = "MOVEMENT BREAK";

    // Header

    /// <summary>The mode the break was built in, whose badge leads the header.</summary>
    public ModeDefinition Mode { get; set; } = ModeDefinition.Movement;

    public string Eyebrow { get; set; } = "";

    public string HeaderTrailing { get; set; } = "";

    // Disc
    public string DiscNumerals { get; set; } = "";

    public string DiscLabel { get; set; } = "NEXT →";

    public double DiscProgress { get; set; }

    public TimerDiscMode DiscMode { get; set; } = new TimerDiscMode.Full();

    // Body
    public string MovementName { get; set; } = "";

    public string Instruction { get; set; } = "";

    public bool IsSideBlock { get; set; }

    public BreakSide Side { get; set; } = BreakSide.None;

    // Strip and actions
    public ValueList<StripItem> Strip { get; set; } = new([]);

    public bool SnoozeAvailable { get; set; } = true;

    public bool DoneAvailable { get; set; }

    public bool SkipEnabled { get; set; }

    public bool IsPaused { get; set; }

    public int SkipsToday { get; set; }

    public string SkipLabel => string.Create(CultureInfo.InvariantCulture, $"Skip · {SkipsToday} today");

    public string PauseLabel => IsPaused ? "Resume" : "Pause";

    /// <summary>The counts small enough to spell out are: "Four", not "4".</summary>
    public static string NumberWord(int count) => count switch
    {
        1 => "One",
        2 => "Two",
        3 => "Three",
        4 => "Four",
        5 => "Five",
        6 => "Six",
        _ => count.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>"4:12" from seconds, always m:ss.</summary>
    public static string Clock(int seconds)
    {
        seconds = Math.Max(0, seconds);
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    /// <summary>
    /// "−0:05": time until something starts, which wears a minus (U+2212) so it never reads as the
    /// time a movement has left.
    /// </summary>
    public static string UntilStart(int seconds) => $"−{Clock(seconds)}";
}

/// <summary>What the overlay can ask the app to do. Defaults do nothing, which is what snapshots want.</summary>
public sealed class OverlayActions
{
    public Action Next { get; set; } = () => { };

    public Action Snooze { get; set; } = () => { };

    public Action Done { get; set; } = () => { };

    public Action Skip { get; set; } = () => { };

    public Action Pause { get; set; } = () => { };

    public Action<BreakSide> ChooseSide { get; set; } = _ => { };
}
