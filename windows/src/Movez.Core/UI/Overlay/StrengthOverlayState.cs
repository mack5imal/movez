using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Strength;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.Overlay;

/// <summary>Everything a strength or end-range break's overlay draws, as plain values.</summary>
/// <remarks>
/// A sibling of <see cref="OverlayState"/> rather than more fields on it: a strength break has a
/// rep meter, a rest and a dose, and no end screen, so sharing one value would leave half of either
/// unused and let a Movement view read a strength field by mistake. The properties are declared in
/// Swift's order, which is the order the reference dump writes.
/// </remarks>
public sealed record StrengthOverlayState
{
    /// <summary>"Warm-up"</summary>
    public const string WarmUpKicker = "Warm-up";

    /// <summary>"Cool-down"</summary>
    public const string CoolDownKicker = "Cool-down";

    /// <summary>"Rest"</summary>
    public const string RestHeadline = "Rest";

    /// <summary>The segment on screen, null once the break has closed.</summary>
    public StrengthSessionTimeline.Kind? Segment { get; set; }

    /// <summary>The break has ended on its own; the overlay dismisses itself, with no end screen.</summary>
    public bool IsClosed { get; set; }

    // Header

    /// <summary>
    /// The mode the break was built in, whose badge leads the header. An end-range break belongs to
    /// Strength, so it wears the same badge.
    /// </summary>
    public ModeDefinition Mode { get; set; } = ModeDefinition.Strength;

    public string Eyebrow { get; set; } = "";

    public string HeaderTrailing { get; set; } = "";

    // Body

    /// <summary>"Set 2 of 3", "Warm-up", "Cool-down"; empty on an end-range block.</summary>
    public string Kicker { get; set; } = "";

    /// <summary>"Rest" during a rest, which shows the next set underneath it.</summary>
    public string Headline { get; set; } = "";

    public string MovementName { get; set; } = "";

    /// <summary>The dose line, after the display rule: "10 each side".</summary>
    public string Dose { get; set; } = "";

    /// <summary>The dose's modifier line: "Alternating · 2 s hold".</summary>
    public string? DoseModifier { get; set; }

    public string Instruction { get; set; } = "";

    /// <summary>"Up next: Push-up · 10 reps", during a rest.</summary>
    public string UpNext { get; set; } = "";

    /// <summary>The rep meter, on a set whose dose it counts and the lead-in before one; null means no meter.</summary>
    public RepPacerState? Pacer { get; set; }

    /// <summary>"Rep 7 of 12" or "Switch sides", beside the meter.</summary>
    public string Counter { get; set; } = "";

    public bool IsSideBlock { get; set; }

    public BreakSide Side { get; set; } = BreakSide.None;

    /// <summary>The system's reduce-motion setting: the meter is the stepped ladder and the body does not crossfade.</summary>
    public bool ReduceMotion { get; set; }

    // Disc
    public string DiscNumerals { get; set; } = "";

    public string DiscLabel { get; set; } = "";

    public double DiscProgress { get; set; }

    public TimerDiscMode DiscMode { get; set; } = new TimerDiscMode.Full();

    // Strip and actions
    public ValueList<StripItem> Strip { get; set; } = new([]);

    public bool IsPaused { get; set; }

    public bool SnoozeAvailable { get; set; } = true;

    public bool SkipEnabled { get; set; }

    public int SkipsToday { get; set; }

    /// <summary>
    /// The body a rep-counted set has: the meter beside a left-aligned column. Everything else,
    /// rests included, is one centred column.
    /// </summary>
    public bool ShowsMeter => Pacer is not null && !IsRest;

    public bool IsRest => Segment?.Value == StrengthSessionTimeline.Kind.KindCase.Rest;

    public string SkipLabel => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Skip · {SkipsToday} today");

    public string PauseLabel => IsPaused ? "Resume" : "Pause";

    /// <summary>"Set 2 of 3"</summary>
    public static string SetKicker(int number, int total) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Set {number} of {total}");

    /// <summary>"Up next: Push-up · 10 reps"</summary>
    public static string UpNextLine(string movement, string dose) =>
        dose.Length == 0 ? $"Up next: {movement}" : $"Up next: {movement} · {dose}";
}
