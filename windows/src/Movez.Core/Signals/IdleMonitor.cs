namespace Movez.Core.Signals;

/// <summary>
/// Idle time from the last input the session saw. The port of
/// <c>Sources/movez/Signals/IdleMonitor.swift</c>.
/// </summary>
/// <remarks>
/// <c>GetLastInputInfo</c> needs no special rights, as <c>CGEventSource</c> needs no Accessibility
/// permission on the Mac: Movez should not ask to read keystrokes just to notice the user went to
/// make coffee (DECISIONS 108). It reports the tick of the last input as a 32-bit
/// <c>GetTickCount</c> value, which wraps every 49.7 days, while <c>GetTickCount64</c> never does.
/// The two are compared in 32-bit modular arithmetic, so a PC that has been up for seven weeks does
/// not suddenly read as idle for weeks, or as negative idle, when the counter wraps. The difference
/// is read as signed, because the last input's tick can lead the <c>GetTickCount64</c> read made
/// after it by a few milliseconds; unsigned, that would wrap to 49.7 days of idle and turn an active
/// user into a long absence. A tick ahead of now reads as no idle, as the Mac clamps with
/// <c>max(0, …)</c>.
/// </remarks>
public sealed class IdleMonitor : IIdleSource
{
    private readonly Func<uint?> lastInputTick;
    private readonly Func<ulong> tickCount64;

    /// <param name="lastInputTick">The last input's 32-bit tick, or null when it could not be read.</param>
    /// <param name="tickCount64">Milliseconds since boot.</param>
    public IdleMonitor(Func<uint?> lastInputTick, Func<ulong> tickCount64)
    {
        ArgumentNullException.ThrowIfNull(lastInputTick);
        ArgumentNullException.ThrowIfNull(tickCount64);
        this.lastInputTick = lastInputTick;
        this.tickCount64 = tickCount64;
    }

    /// <summary>A failed read is no idle at all, as the Mac's is: being wrong that way only keeps the countdown running.</summary>
    public double IdleSeconds() => lastInputTick() is { } last ? IdleSeconds(last, tickCount64()) : 0;

    /// <summary>The seconds from the last input's tick to now, across a wrap of the 32-bit counter.</summary>
    public static double IdleSeconds(uint lastInputTick, ulong now)
    {
        var elapsed = unchecked((int)((uint)now - lastInputTick));
        return Math.Max(0, elapsed) / 1000.0;
    }
}
