using Movez.Core.History;
using Movez.Core.Strength;

namespace Movez.Core.Modes;

using Routine = Movez.Core.Routine.Routine;

/// <summary>The full break the coordinator is about to serve, whichever mode built it.</summary>
/// <remarks>
/// It lives in <c>Modes/</c> because it is where the kinds of break meet: everything outside reads
/// a break through <see cref="PlannedSeconds"/>, <see cref="MovementIds"/> and <see cref="Kind"/>
/// rather than asking which one it holds.
/// </remarks>
public abstract record PlannedBreak
{
    private PlannedBreak()
    {
    }

    public sealed record Movement(Routine Routine) : PlannedBreak;

    public sealed record Strength(StrengthBreak StrengthBreak) : PlannedBreak;

    public sealed record EndRange(EndRangeBreak EndRangeBreak) : PlannedBreak;

    /// <summary>How long the break is planned to run, lead-ins included.</summary>
    public int PlannedSeconds => this switch
    {
        Movement movement => movement.Routine.TotalSeconds,
        Strength strength => strength.StrengthBreak.PlannedSeconds,
        EndRange endRange => endRange.EndRangeBreak.PlannedSeconds,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };

    /// <summary>The ids served, each in its own library's namespace.</summary>
    public IReadOnlyList<string> MovementIds => this switch
    {
        Movement movement => movement.Routine.MovementIds,
        Strength strength => strength.StrengthBreak.MovementIds,
        EndRange endRange => endRange.EndRangeBreak.MovementIds,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };

    /// <summary>What the break is recorded as in history, which <see cref="StrengthDayPlanner"/> replays.</summary>
    public BreakKind Kind => this switch
    {
        Movement => BreakKind.Movement,
        Strength strength => strength.StrengthBreak.Letter.BreakKind(),
        EndRange => BreakKind.EndRange,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };
}
