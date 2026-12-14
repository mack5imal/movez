using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// Windows-only checks on <see cref="SchedulerCalendar"/> that have no Swift twin, because
/// Foundation needs no help to notice a time-zone change.
/// </summary>
public class SchedulerCalendarTests
{
    /// <summary>
    /// After the app reports a zone change, the machine's calendar reads the zone .NET now holds as
    /// local. The test never changes the machine's zone; it checks that the seam leaves the
    /// calendar on the freshly read local zone rather than a stale cached one.
    /// </summary>
    [Fact]
    public void testAZoneChangeIsReadAfterTheSeamIsCalled()
    {
        SchedulerCalendar.CurrentTimeZoneChanged();

        Assert.Equal(TimeZoneInfo.Local.Id, SchedulerCalendar.AutoupdatingCurrent.TimeZone.Id);
        Assert.Equal(TimeZoneInfo.Local, SchedulerCalendar.AutoupdatingCurrent.TimeZone);
    }
}
