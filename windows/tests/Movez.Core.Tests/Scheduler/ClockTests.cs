using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

public class ClockTests
{
    [Fact]
    public void testManualClockAdvancesExactly()
    {
        var clock = new ManualClock();
        var start = clock.Now;
        clock.Advance(90);
        Assert.Equal(90, (clock.Now - start).TotalSeconds);
    }

    [Fact]
    public void testSystemClockRunsFastAtScale()
    {
        var clock = new SystemClock(timeScale: 60);
        var start = clock.Now;
        Thread.Sleep(500);
        var elapsed = (clock.Now - start).TotalSeconds;
        // 60x: half a second of real time is half a minute of scheduler time, so a 55-minute interval
        // elapses in 55 seconds at the desk.
        Assert.True(elapsed >= 28, "0.5 s at 60x should be at least 28 scaled seconds");
        Assert.True(elapsed < 120, "and nowhere near two scaled minutes");
    }

    /// <summary>
    /// Between two fast scales time is continuous. Back to 1× is the exception: that snaps to the
    /// wall (DebugTimeScaleTests, DECISIONS 85).
    /// </summary>
    [Fact]
    public void testChangingScaleDoesNotJumpTime()
    {
        var clock = new SystemClock(timeScale: 60);
        Thread.Sleep(100);
        var before = clock.Now;
        clock.TimeScale = 2;
        var after = clock.Now;
        Assert.True(after >= before);
        Assert.True((after - before).TotalSeconds < 1, "rebasing is continuous");
    }

    /// <summary>
    /// The scheduler is a function of the clock it is handed, so an hour simulated in 2 s ticks
    /// always replays the same way. Whether the real aggregator's poll spacing at 60× disturbs that
    /// is a separate question, tested beside the aggregator.
    /// </summary>
    [Fact]
    public void testAnHourOfTicksReplaysTheSameTransitions()
    {
        var harness = new SchedulerHarness();
        double elapsed = 0;
        while (elapsed < 60 * 60)
        {
            harness.Clock.Advance(2);
            elapsed += 2;
            harness.Send(new SchedulerEvent.Tick());
            if (harness.State.IsPendingFull())
            {
                harness.Send(new SchedulerEvent.Input(12));
            }
            if (harness.State.IsFullBreak())
            {
                harness.Send(new SchedulerEvent.BreakEnded(4, 4, 300));
            }
        }
        Assert.Equal<string>(
            ["micro_count_in", "micro_running", "sitting", "pending_full"],
            harness.Snapshot.Transitions.Transitions.Take(4).Select(transition => transition.To.Name));
    }
}
