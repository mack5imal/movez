using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

public class WorkingHoursTests
{
    private static readonly SchedulerCalendar Calendar = SchedulerCalendar.AutoupdatingCurrent;

    private static DateTimeOffset Date(int year, int month, int day, int hour, int minute = 0) =>
        SchedulerHarness.LocalTime(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified));

    [Fact]
    public void testDefaultSummary()
    {
        Assert.Equal("Mon–Fri · 9:00–18:00", WorkingHours.Standard.Summary());
    }

    [Fact]
    public void testMixedSummaryKeepsTheOddDayOut()
    {
        var hours = WorkingHours.Standard;
        foreach (var weekday in new[] { 2, 3, 4, 5 })
        {
            hours.SetDay(weekday - 1, new DayHours(true, 9 * 60, 17 * 60 + 30));
        }
        hours.SetDay(5, new DayHours(true, 9 * 60, 13 * 60));
        Assert.Equal("Mon–Thu · 9:00–17:30, Fri · 9:00–13:00", hours.Summary());
    }

    [Fact]
    public void testSingleDayAndAllOffSummaries()
    {
        var hours = new WorkingHours(Enumerable.Repeat(DayHours.Off, 7));
        Assert.Equal("Off", hours.Summary());

        hours.SetDay(3, new DayHours(true, 10 * 60, 16 * 60));
        Assert.Equal("Wed · 10:00–16:00", hours.Summary());

        Assert.Equal("Mon–Sun · 0:00–24:00", WorkingHours.AlwaysOn.Summary());
    }

    [Fact]
    public void testValidationRejectsAnEndBeforeItsStart()
    {
        Assert.Empty(WorkingHours.Standard.Validate());

        var hours = WorkingHours.Standard;
        hours.SetDay(2, new DayHours(true, 18 * 60, 9 * 60));
        Assert.Equal(new WorkingHoursError[] { new WorkingHoursError.EndNotAfterStart("Tue") }, hours.Validate());
        Assert.Equal(
            "Tue ends before it starts. Working hours cannot cross midnight.",
            hours.Validate()[0].ErrorDescription);

        hours.SetDay(2, new DayHours(false, 18 * 60, 9 * 60));
        Assert.Empty(hours.Validate()); // a day that is off cannot be invalid
    }

    [Fact]
    public void testIsWithinCoversTheEdges()
    {
        var hours = WorkingHours.Standard;
        Assert.False(hours.IsWithin(Date(2026, 9, 7, 8, 59), Calendar));
        Assert.True(hours.IsWithin(Date(2026, 9, 7, 9, 0), Calendar));
        Assert.True(hours.IsWithin(Date(2026, 9, 7, 17, 59), Calendar));
        Assert.False(hours.IsWithin(Date(2026, 9, 7, 18, 0), Calendar), "the window is half open");
        Assert.False(hours.IsWithin(Date(2026, 9, 12, 10, 0), Calendar), "Saturday is off");
    }

    [Fact]
    public void testNextStartAndEndCrossTheWeekend()
    {
        var hours = WorkingHours.Standard;
        var saturday = Date(2026, 9, 12, 10, 41);
        var nextStart = hours.NextStart(saturday, Calendar);
        Assert.Equal(Date(2026, 9, 14, 9, 0), nextStart); // Monday morning

        var mondayAfternoon = Date(2026, 9, 7, 14, 0);
        Assert.Equal(Date(2026, 9, 7, 18, 0), hours.NextEnd(mondayAfternoon, Calendar));
        Assert.Equal(Date(2026, 9, 8, 9, 0), hours.NextStart(mondayAfternoon, Calendar));

        var fridayEvening = Date(2026, 9, 11, 19, 0);
        Assert.Equal(Date(2026, 9, 14, 18, 0), hours.NextEnd(fridayEvening, Calendar));
    }

    [Fact]
    public void testEndOfTodayIsNilOnADayOff()
    {
        var hours = WorkingHours.Standard;
        Assert.Equal(Date(2026, 9, 7, 18, 0), hours.EndOfToday(Date(2026, 9, 7, 11, 0), Calendar));
        Assert.Null(hours.EndOfToday(Date(2026, 9, 12, 11, 0), Calendar));
    }

    [Fact]
    public void testMinuteLabels()
    {
        Assert.Equal("9:00", DayHours.LabelFor(9 * 60));
        Assert.Equal("17:30", DayHours.LabelFor(17 * 60 + 30));
        Assert.Equal("0:00", DayHours.LabelFor(0));
        Assert.Equal("9:00–18:00", DayHours.NineToSix.Label);
    }

    [Fact]
    public void testNoWorkingDaysMeansNoNextStart()
    {
        var hours = new WorkingHours(Enumerable.Repeat(DayHours.Off, 7));
        Assert.Null(hours.NextStart(Date(2026, 9, 7, 9, 0), Calendar));
    }

    /// <summary>
    /// Working hours are local time wherever the PC is (DECISIONS 74). A config built before the time
    /// zone changed judges "9 to 6" in the new zone, not the one it was built in.
    /// </summary>
    [Fact]
    public void testWorkingHoursFollowTheMacsCurrentTimeZone()
    {
        SchedulerConfig config;
        using (SchedulerCalendar.OverrideCurrentTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London")))
        {
            config = new SchedulerConfig { WorkingHours = WorkingHours.Standard };
        }

        using (SchedulerCalendar.OverrideCurrentTimeZone(TimeZoneInfo.FindSystemTimeZoneById("America/New_York")))
        {
            // 14:00 UTC on a Monday is 10:00 in New York and 15:00 in London; 20:00 UTC is 16:00 and 21:00.
            var tenInNewYork = DateTimeOffset.FromUnixTimeSeconds(1_788_789_600);   // 2026-09-07 14:00 UTC
            var fourInNewYork = tenInNewYork.AddSeconds(6 * 3600);
            Assert.Equal("America/New_York", config.Calendar.TimeZone.Id);
            Assert.True(config.WorkingHours.IsWithin(tenInNewYork, config.Calendar));
            Assert.True(config.WorkingHours.IsWithin(fourInNewYork, config.Calendar),
                "16:00 in New York is still the working day, though it is 21:00 in London");
        }
    }
}
