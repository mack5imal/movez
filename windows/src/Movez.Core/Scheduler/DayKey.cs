using System.Globalization;

namespace Movez.Core.Scheduler;

/// <summary>The day a date falls on, in the user's calendar. Used as the reset key for daily counters.</summary>
/// <remarks>
/// The key also seeds every break (<c>SplitMix64.Seed(day:index:)</c>), so it must be the same
/// string the Mac writes for the same instant: <c>yyyy-MM-dd</c> of the Gregorian date in local
/// time. It is computed with an explicit <see cref="GregorianCalendar"/> and formatted with the
/// invariant culture, never the PC's culture, whose calendar may be Thai Buddhist or Japanese and
/// whose digits or separators may differ.
/// </remarks>
public static class DayKey
{
    private static readonly GregorianCalendar Gregorian = new();

    /// <summary>The key for <paramref name="date"/> in the machine's local time zone.</summary>
    public static string Key(DateTimeOffset date) => Key(date, TimeZoneInfo.Local);

    /// <summary>The key for <paramref name="date"/> as a wall clock in <paramref name="timeZone"/> reads it.</summary>
    public static string Key(DateTimeOffset date, TimeZoneInfo timeZone)
    {
        var local = TimeZoneInfo.ConvertTime(date, timeZone).DateTime;
        var year = Gregorian.GetYear(local);
        var month = Gregorian.GetMonth(local);
        var day = Gregorian.GetDayOfMonth(local);
        return string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}-{day:D2}");
    }

    /// <summary>
    /// Whole calendar days from the day <paramref name="from"/> falls on to the day <paramref name="to"/>
    /// falls on in <paramref name="timeZone"/>: Swift's <c>dateComponents([.day], from: startOfDay(from),
    /// to: startOfDay(to))</c>, which counts days, not 24-hour spans, across a daylight-saving change.
    /// </summary>
    public static int DaysBetween(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo timeZone)
    {
        var start = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(from, timeZone).DateTime);
        var end = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(to, timeZone).DateTime);
        return end.DayNumber - start.DayNumber;
    }
}
