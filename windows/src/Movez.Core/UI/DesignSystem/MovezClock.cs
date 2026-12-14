using System.Globalization;
using Movez.Core.Scheduler;

namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// "9:00", "14:02": the overlay, the tray menu and the toast all show the same 24-hour time, read
/// in the machine's current zone as Swift's <c>DateFormatter</c> reads it, and in the invariant
/// culture whatever the PC's.
/// </summary>
public static class MovezClock
{
    public static string Label(DateTimeOffset date)
    {
        var local = TimeZoneInfo.ConvertTime(date, SchedulerCalendar.AutoupdatingCurrent.TimeZone);
        return local.ToString("H:mm", CultureInfo.InvariantCulture);
    }
}
