using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Strength;

namespace Movez.Core.UI.Panels;

/// <summary>One move of a micro-break as the panel shows it, whichever library it came from.</summary>
/// <remarks>
/// The panel only needs a name, an instruction, an optional dose and the move's timing, so both
/// kinds of micro-break are reduced to this rather than the panel learning two block types.
/// </remarks>
/// <param name="Dose">
/// The library dose as the panel shows it. Movement-mode moves have no dose, so it is null there and
/// the panel draws no dose line.
/// </param>
/// <param name="Seated">Done in a chair, which is what the count-in's posture words are made from.</param>
public sealed record MicroPanelMove(string Name, string Instructions, DoseText? Dose, bool PerSide, int Seconds, bool Seated)
{
    /// <summary>Seconds given to each side of a per-side move.</summary>
    public int SecondsPerSide => PerSide ? Seconds / 2 : Seconds;
}

/// <summary>
/// A micro-break as the panel runs it: its moves, each after a five-second lead-in, and the words
/// that depend on which library built it.
/// </summary>
/// <remarks>
/// Choosing between the two constructors by which mode built the micro-break is a mode branch, so
/// it is made in <c>Modes/</c> (<c>MicroPanelBreakModes.From</c>), never by the panel.
/// </remarks>
public sealed record MicroPanelBreak
{
    public const string SwitchAtChime = "Switch at the chime.";

    public ValueList<MicroPanelMove> Moves { get; }

    /// <summary>
    /// The count-in's posture: "seated" or "standing" for Movement, as before; "sitting",
    /// "standing" or "sitting then standing" for Strength, as the design writes it.
    /// </summary>
    public string Posture { get; }

    /// <summary>
    /// A strength per-side move must tell the user when to change sides, because the side switches
    /// at the halfway chime; Movement's instructions are shown as they were.
    /// </summary>
    public bool SwitchesAtChime { get; }

    /// <summary>
    /// The source's timeline, its own library's lead-in included, so the panel runs the moves to
    /// the same clock that decides which of them are recorded.
    /// </summary>
    public MicroTimeline Timeline { get; }

    /// <summary>A Movement micro-break, worded exactly as the panel worded it before modes existed.</summary>
    public MicroPanelBreak(MicroBreak micro)
    {
        Moves = new ValueList<MicroPanelMove>(micro.Blocks.Select(block => new MicroPanelMove(
            block.Movement.Name,
            block.Movement.Instructions,
            null,
            block.PerSide,
            block.Seconds,
            block.Movement.Settings.Count == 1 && block.Movement.Settings[0] == MovementSetting.Chair)));
        // A micro-break whose movements can only be done in a chair is done seated; one with
        // anything that can be done standing is standing.
        Posture = Moves.Count > 0 && Moves.All(move => move.Seated) ? "seated" : "standing";
        SwitchesAtChime = false;
        Timeline = micro.Timeline;
    }

    /// <summary>A strength micro-break: END moves, each with its dose under its name.</summary>
    public MicroPanelBreak(StrengthMicroBreak micro)
    {
        Moves = new ValueList<MicroPanelMove>(micro.Blocks.Select(block => new MicroPanelMove(
            block.Movement.Name,
            block.Movement.Instructions,
            new DoseText(block.ShownDose),
            block.PerSide,
            block.Seconds,
            StrengthPostures.Of(block.Movement) == StrengthPosture.Seated)));
        Posture = StrengthPostureWords(Moves.Select(move => move.Seated).ToList());
        SwitchesAtChime = true;
        Timeline = micro.Timeline;
    }

    /// <summary>65 s for one move, 70 s for two, lead-ins included.</summary>
    public int TotalSeconds => Timeline.TotalSeconds;

    /// <summary>The lead-in before each move.</summary>
    public int LeadInSeconds => Timeline.LeadInSeconds;

    /// <summary>Seconds into the running micro-break at which each move appears; its lead-in starts there.</summary>
    public int AppearsAt(int move) => Timeline.AppearsAt(move);

    /// <summary>Seconds into the running micro-break at which each move starts.</summary>
    public int StartsAt(int move) => Timeline.StartsAt(move);

    /// <summary>
    /// The instruction the panel shows for a move. Most strength instructions already end by saying
    /// which limb to switch at the chime, and those are left alone rather than said twice.
    /// </summary>
    public string Instructions(MicroPanelMove move)
    {
        if (!SwitchesAtChime || !move.PerSide || move.Instructions.Contains("chime", StringComparison.OrdinalIgnoreCase))
        {
            return move.Instructions;
        }
        return $"{move.Instructions} {SwitchAtChime}";
    }

    /// <summary>
    /// Swift's <c>strengthPosture(_:)</c>: "sitting", "standing" or "sitting then standing". S7
    /// keeps both moves in one posture, so the mixed phrase only appears if that rule is ever let go
    /// of; a move order the design never draws (standing, then sitting) reads by its first move.
    /// </summary>
    public static string StrengthPostureWords(IReadOnlyList<bool> seated)
    {
        if (seated.Count == 0)
        {
            return "standing";
        }
        if (seated.All(item => item))
        {
            return "sitting";
        }
        return seated[0] ? "sitting then standing" : "standing";
    }
}
