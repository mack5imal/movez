using Movez.Core.Scheduler;

namespace Movez.Core.UI.Overlay;

/// <summary>
/// Swift's <c>Date</c> arithmetic for the view models, through <see cref="SwiftDate"/>, so every
/// countdown and fraction they draw is the Mac's to the last digit.
/// </summary>
internal static class TimeArithmetic
{
    /// <summary>Swift's <c>addingTimeInterval(_:)</c>.</summary>
    public static DateTimeOffset Adding(this DateTimeOffset date, double seconds) => SwiftDate.Adding(date, seconds);

    /// <summary>Swift's <c>timeIntervalSince(_:)</c>.</summary>
    public static double Since(this DateTimeOffset date, DateTimeOffset other) => SwiftDate.Interval(date, other);
}
