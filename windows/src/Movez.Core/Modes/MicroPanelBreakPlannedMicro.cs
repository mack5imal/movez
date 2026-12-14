using Movez.Core.UI.Panels;

namespace Movez.Core.Modes;

/// <summary>The micro-break panel's content for whichever mode built the micro-break.</summary>
/// <remarks>
/// The port of <c>MicroPanelBreak+PlannedMicro.swift</c>. It lives in <c>Modes/</c> because
/// choosing between the modes' micro-breaks is a mode branch, and those live only here
/// (DECISIONS 54). The panel itself reads the shared <see cref="MicroPanelBreak"/> and never asks
/// which mode it is showing.
/// </remarks>
public static class MicroPanelBreakModes
{
    public static MicroPanelBreak From(PlannedMicro planned) => planned switch
    {
        PlannedMicro.Movement movement => new MicroPanelBreak(movement.Micro),
        PlannedMicro.Strength strength => new MicroPanelBreak(strength.Micro),
        _ => throw new InvalidOperationException("an unknown kind of micro-break"),
    };
}
