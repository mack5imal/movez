namespace Movez.Core.Signals;

/// <summary>
/// The port of <c>Sources/movez/Signals/SignalAggregator.swift</c>. So far only the threshold the
/// scheduler reads; the polling loop arrives with the signals.
/// </summary>
public sealed partial class SignalAggregator
{
    /// <summary>
    /// A gap between polls longer than this is the machine having slept or the process having been
    /// held back, not a poll that ran a little late.
    /// </summary>
    public const double TickGapThresholdSeconds = 10;
}
