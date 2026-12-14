namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// The port of <c>SchedulerHarness</c> in <c>Tests/movezTests/SchedulerTestSupport.swift</c>. So far
/// only its anchor, which the recency tests read; the manual clock and the tick loop arrive with the
/// scheduler.
/// </summary>
public sealed class SchedulerHarness
{
    public const double TickSeconds = 2;

    /// <summary>Monday 7 September 2026, 09:00 local — a weekday inside the default working hours.</summary>
    public static readonly DateTimeOffset MondayMorning = LocalTime(new DateTime(2026, 9, 7, 9, 0, 0, DateTimeKind.Unspecified));

    /// <summary>A wall-clock time in the machine's zone as an instant, as Swift's <c>Calendar.current.date(from:)</c>.</summary>
    private static DateTimeOffset LocalTime(DateTime wallClock) =>
        new(wallClock, TimeZoneInfo.Local.GetUtcOffset(wallClock));
}
