namespace Movez.Core.Scheduler;

/// <summary>
/// The part of Swift's <c>Calendar</c> the scheduler uses: a Gregorian calendar in a time zone,
/// answering the handful of questions working hours and the day key ask of it.
/// </summary>
/// <remarks>
/// <see cref="AutoupdatingCurrent"/> is Swift's <c>Calendar.autoupdatingCurrent</c>: it reads the
/// machine's zone each time it is asked rather than when it was built, so a config made before the
/// PC moved time zones judges "9 to 6" in the new zone (DECISIONS 74). .NET caches
/// <see cref="TimeZoneInfo.Local"/> for the life of the process, so the new zone is read only once
/// <see cref="CurrentTimeZoneChanged"/> has been called; the Windows app must call it whenever
/// Windows reports a time or zone change (<c>WM_TIMECHANGE</c> or <c>SystemEvents.TimeChanged</c>),
/// which the coordinator and signals wire up, so the change applies at once rather than on the
/// next launch. .NET cannot change the
/// process's local zone, so <see cref="OverrideCurrentTimeZone"/> stands in for setting
/// <c>NSTimeZone.default</c> in tests; it is scoped to the calling flow, so tests running in
/// parallel never see each other's zone.
/// </remarks>
public sealed class SchedulerCalendar : IEquatable<SchedulerCalendar>
{
    private static readonly AsyncLocal<TimeZoneInfo?> CurrentZoneOverride = new();

    private readonly TimeZoneInfo? fixedZone;

    private SchedulerCalendar(TimeZoneInfo? fixedZone)
    {
        this.fixedZone = fixedZone;
    }

    /// <summary>The machine's calendar, following its time zone as it changes.</summary>
    public static SchedulerCalendar AutoupdatingCurrent { get; } = new(null);

    /// <summary>A calendar pinned to one zone, whatever the machine's zone does later.</summary>
    public static SchedulerCalendar Fixed(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return new SchedulerCalendar(zone);
    }

    /// <summary>The zone this calendar reads wall-clock times in, right now.</summary>
    public TimeZoneInfo TimeZone => fixedZone ?? CurrentZoneOverride.Value ?? TimeZoneInfo.Local;

    /// <summary>
    /// Tells every calendar that follows the machine, and everything else that reads
    /// <see cref="TimeZoneInfo.Local"/> (day keys, history and the strength day planner), that
    /// Windows changed the time zone. .NET would otherwise keep answering with the zone the process
    /// started in until it was relaunched, against DECISIONS 74's "at once".
    /// </summary>
    public static void CurrentTimeZoneChanged() => TimeZoneInfo.ClearCachedData();

    /// <summary>
    /// Makes <see cref="AutoupdatingCurrent"/> read <paramref name="zone"/> until the returned
    /// handle is disposed, as setting <c>NSTimeZone.default</c> does for <c>Calendar.current</c>.
    /// </summary>
    public static IDisposable OverrideCurrentTimeZone(TimeZoneInfo zone)
    {
        var previous = CurrentZoneOverride.Value;
        CurrentZoneOverride.Value = zone;
        return new Restore(previous);
    }

    /// <summary>The weekday as Swift numbers it: 1 is Sunday, 7 is Saturday.</summary>
    public int Weekday(DateTimeOffset date) => (int)Local(date).DayOfWeek + 1;

    /// <summary>The wall-clock hour and minute <paramref name="date"/> reads as in this calendar's zone.</summary>
    public (int Hour, int Minute) HourAndMinute(DateTimeOffset date)
    {
        var local = Local(date);
        return (local.Hour, local.Minute);
    }

    /// <summary>The first moment of the day <paramref name="date"/> falls on.</summary>
    public DateTimeOffset StartOfDay(DateTimeOffset date) => Instant(Local(date).Date);

    /// <summary>
    /// Swift's <c>date(byAdding: .day, value:, to:)</c>: the same wall-clock time
    /// <paramref name="days"/> calendar days on, which is not always 24-hour multiples away.
    /// </summary>
    public DateTimeOffset AddingDays(int days, DateTimeOffset date) => Instant(Local(date).AddDays(days));

    /// <summary>
    /// Swift's <c>date(bySettingHour:minute:second:of:)</c> on the day <paramref name="day"/> falls on.
    /// </summary>
    public DateTimeOffset SettingTime(int hour, int minute, DateTimeOffset day) =>
        Instant(Local(day).Date.AddHours(hour).AddMinutes(minute));

    /// <summary>Swift's <c>isDate(_:inSameDayAs:)</c>.</summary>
    public bool IsDateInSameDay(DateTimeOffset date, DateTimeOffset other) =>
        Local(date).Date == Local(other).Date;

    /// <summary>The <c>yyyy-MM-dd</c> key the day counters and the routine seed are keyed by.</summary>
    public string DayKey(DateTimeOffset date) => global::Movez.Core.Scheduler.DayKey.Key(date, TimeZone);

    public bool Equals(SchedulerCalendar? other) =>
        other is not null && (ReferenceEquals(this, other) || fixedZone?.Id == other.fixedZone?.Id);

    public override bool Equals(object? obj) => Equals(obj as SchedulerCalendar);

    public override int GetHashCode() => fixedZone?.Id.GetHashCode(StringComparison.Ordinal) ?? 0;

    /// <summary>The Gregorian wall clock in this calendar's zone; .NET's <see cref="DateTime"/> is always Gregorian.</summary>
    private DateTime Local(DateTimeOffset date) => TimeZoneInfo.ConvertTime(date, TimeZone).DateTime;

    /// <summary>
    /// The instant a wall-clock time names in this calendar's zone, resolved as Foundation resolves
    /// it: a time the clocks skipped is the first moment after the jump, and a time the clocks went
    /// through twice is its first occurrence.
    /// </summary>
    private DateTimeOffset Instant(DateTime wallClock)
    {
        var zone = TimeZone;
        var wall = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
        if (zone.IsAmbiguousTime(wall))
        {
            return new DateTimeOffset(wall, zone.GetAmbiguousTimeOffsets(wall).Max());
        }
        if (!zone.IsInvalidTime(wall))
        {
            return new DateTimeOffset(wall, zone.GetUtcOffset(wall));
        }
        // Walk back to the last wall-clock minute before the jump; the jump itself happens one
        // minute later, at that minute's offset.
        var before = wall;
        while (zone.IsInvalidTime(before))
        {
            before = before.AddMinutes(-1);
        }
        var offset = zone.GetUtcOffset(before);
        return new DateTimeOffset(before.AddMinutes(1), offset);
    }

    private sealed class Restore(TimeZoneInfo? previous) : IDisposable
    {
        public void Dispose() => CurrentZoneOverride.Value = previous;
    }
}
