using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// A pause, a Focus one above all, can outlast the working day. Its end must land in the day it ends
/// in: off hours if the day is closed, and a fresh session if a working day opened during it, never
/// yesterday's countdown with yesterday's bout.
/// </summary>
public class PauseAcrossWorkingHoursTests
{
    private const double Minute = 60;

    private static DateTimeOffset Date(int day, int hour, int minute = 0) => SchedulerHarness.Date(day, hour, minute);

    [Fact]
    public void testAFocusOnOvernightEndsInAFreshWorkingDay()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: Date(day: 7, hour: 22));
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);
        harness.Send(new SchedulerEvent.FocusFilter(Paused: true));
        Assert.Equal("paused", harness.State.Name);

        harness.Clock.Set(Date(day: 8, hour: 9, minute: 30));
        harness.Send(new SchedulerEvent.Tick());
        harness.Send(new SchedulerEvent.FocusFilter(Paused: false));

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        DateAssert.Equal(harness.Now, harness.Snapshot.BoutStartedAt, message: "the bout is today's");
        DateAssert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt,
            message: "a full interval, not yesterday's leftover");
        harness.Run(10);
        Assert.True(harness.State.IsSitting(), $"no heads-up the moment the Focus ends, got {harness.State}");
    }

    [Fact]
    public void testAPauseThatEndsAfterTheWorkingDayClosesGoesToOffHours()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: Date(day: 7, hour: 17, minute: 30));
        harness.Send(new SchedulerEvent.Tick());
        harness.Send(new SchedulerEvent.FocusFilter(Paused: true));

        harness.Clock.Set(Date(day: 7, hour: 20));
        harness.Send(new SchedulerEvent.FocusFilter(Paused: false));

        Assert.Equal("off_hours", harness.State.Name);
        Assert.False(harness.Scheduler.PollingRequired);
    }

    [Fact]
    public void testAPauseThroughTheNightEndsInAFreshWorkingDay()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: Date(day: 7, hour: 17, minute: 30));
        harness.Send(new SchedulerEvent.Tick());
        harness.Scheduler.Snapshot.SkipsToday = 2;
        harness.Send(new SchedulerEvent.FocusFilter(Paused: true));

        harness.Clock.Set(Date(day: 8, hour: 9, minute: 30));
        harness.Send(new SchedulerEvent.FocusFilter(Paused: false));

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.Equal(0, harness.Snapshot.SkipsToday); // Tuesday starts with clean counters
        DateAssert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt);
    }

    [Fact]
    public void testAPauseWithinTheDayHandsBackItsCountdownAndMovesTheBout()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard);
        harness.Send(new SchedulerEvent.Tick());
        harness.Run(10 * Minute);
        var bout = harness.Snapshot.BoutStartedAt;
        harness.Send(new SchedulerEvent.UserPause(3600));
        harness.Clock.Advance(3600);
        harness.Send(new SchedulerEvent.Tick());

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        DateAssert.Equal(harness.Now.AddSeconds(45 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 4);
        DateAssert.Equal(bout.AddSeconds(3600), harness.Snapshot.BoutStartedAt, accuracy: 4,
            "the hour paused is not counted as an hour sat");
    }
}
