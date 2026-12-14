namespace Movez.Core.Scheduler;

/// <summary>
/// Swift's <c>Date</c> arithmetic on a <see cref="DateTimeOffset"/>.
/// </summary>
/// <remarks>
/// A Swift <c>Date</c> is a double of seconds since 2001-01-01 UTC, and <c>timeIntervalSince</c>
/// subtracts two of those doubles. Around 2026 a double holds that count to about 0.12 µs, so a clock
/// advanced by 19.4 s reads 19.4000000357… s later in Swift, where the ticks of a
/// <see cref="DateTimeOffset"/> give exactly 19.4. The rep meter's fill and every fraction drawn
/// from a fractional elapsed time differ in the ninth digit unless the interval is taken the
/// Swift way, which is what <c>screen-states.json</c> compares. Ticks convert to that double
/// exactly as Swift rounded it, because both are the nearest double to the same decimal instant.
/// </remarks>
public static class SwiftDate
{
    /// <summary>Swift's reference date, 2001-01-01 00:00 UTC.</summary>
    public static readonly DateTimeOffset ReferenceDate = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Swift's <c>timeIntervalSinceReferenceDate</c>.</summary>
    public static double SecondsSinceReferenceDate(DateTimeOffset date) =>
        (double)(date.UtcTicks - ReferenceDate.UtcTicks) / TimeSpan.TicksPerSecond;

    /// <summary>Swift's <c>date.timeIntervalSince(other)</c>.</summary>
    public static double Interval(DateTimeOffset date, DateTimeOffset since) =>
        SecondsSinceReferenceDate(date) - SecondsSinceReferenceDate(since);

    /// <summary>
    /// Swift's <c>addingTimeInterval(_:)</c>, to the nearest tick: <c>AddSeconds</c> truncates, so a
    /// sum of fractional seconds could land a tick short of where Swift lands.
    /// </summary>
    public static DateTimeOffset Adding(DateTimeOffset date, double seconds) =>
        date.AddTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond));
}
