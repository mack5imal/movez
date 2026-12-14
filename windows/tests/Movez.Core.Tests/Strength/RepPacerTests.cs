using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Strength;

using Direction = RepPacerState.DirectionKind;
using Phase = RepPacerState.PhaseKind;
using Stage = RepPacerState.StageKind;

/// <summary>The rep meter's model: rep index and phase as a function of a set's elapsed seconds.</summary>
public sealed class RepPacerTests
{
    private static RepPacer? Pacer(string dose, bool perSide = false)
    {
        var parsed = new StrengthDose(dose);
        return RepPacer.Make(
            parsed.Reps,
            perSide,
            parsed.HoldSeconds,
            StrengthTiming.RepPaceSeconds,
            StrengthTiming.SwitchSidesSeconds);
    }

    private static double? Fill(RepPacerState state) => state.Level.IsStepped ? null : state.Level.Fill;

    private static double Unwrap(double? value) => Assert.NotNull(value);

    // A twelve-rep set

    [Fact]
    public void testRepIndexAndPhaseThroughATwelveRepSet()
    {
        var meter = Assert.IsType<RepPacer>(Pacer("12 reps"));
        var clock = new ManualClock(SchedulerHarness.MondayMorning);
        var setStart = clock.Now;
        RepPacerState Now() => meter.State((clock.Now - setStart).TotalSeconds);

        var state = Now();
        Assert.True(state.Rep == 1, "rep 1 starts with the set");
        Assert.Equal(Phase.Rising, state.Phase);
        Assert.Equal(Direction.Up, state.Direction);
        Assert.Equal(0, Unwrap(Fill(state)), 1e-9);

        clock.Advance(0.75);
        Assert.Equal(0.5, Unwrap(Fill(Now())), 1e-9);

        clock.Advance(0.75);
        state = Now();
        Assert.Equal(1, state.Rep);
        Assert.True(state.Phase == Phase.Falling, "at 1.5 s the fill is full and turns down");
        Assert.Equal(Direction.Down, state.Direction);
        Assert.Equal(1, Unwrap(Fill(state)), 1e-9);

        clock.Advance(1.5);
        state = Now();
        Assert.True(state.Rep == 2, "the counter moves as a rep starts rising");
        Assert.Equal(Phase.Rising, state.Phase);
        Assert.Equal(0, Unwrap(Fill(state)), 1e-9);

        clock.Set(setStart.AddSeconds(34.5));
        state = Now();
        Assert.Equal(12, state.Rep);
        Assert.Equal(Phase.Falling, state.Phase);
        Assert.Equal(1, Unwrap(Fill(state)), 1e-9);
        Assert.Equal("Rep 12 of 12", state.Counter);

        clock.Set(setStart.AddSeconds(36));
        state = Now();
        Assert.Equal(Stage.Finished, state.Stage);
        Assert.True(state.Counter == "Rep 12 of 12", "the counter reads N of N at reps × 3 s");
        Assert.True(state.Phase == Phase.Still, "the meter has stopped");
        Assert.Equal(Direction.Stopped, state.Direction);
        Assert.Equal(0, Unwrap(Fill(state)), 1e-9);

        clock.Advance(4.9);
        Assert.True(Now() == state, "nothing moves through the 5 s grace");
        Assert.Equal(41, meter.MeterSeconds + StrengthTiming.SetGraceSeconds);
    }

    [Fact]
    public void testTheRiseIsAnEaseInOutSine()
    {
        var meter = Assert.IsType<RepPacer>(Pacer("12 reps"));
        var quarter = Unwrap(Fill(meter.State(0.375)));
        Assert.Equal((1 - Math.Cos(Math.PI / 4)) / 2, quarter, 1e-9);
        var fallingQuarter = Unwrap(Fill(meter.State(1.5 + 0.375)));
        Assert.Equal(1 - quarter, fallingQuarter, 1e-9);
    }

    // Per-side sets

    [Fact]
    public void testAPerSideSetCuesTheSwitchForThreeSecondsThenCountsAgain()
    {
        var meter = Assert.IsType<RepPacer>(Pacer("10/side", perSide: true));
        Assert.Equal("Rep 10 of 10", meter.State(27).Counter);
        Assert.Equal(0, meter.State(27).SideIndex);

        foreach (var second in new[] { 30.0, 31.5, 32.99 })
        {
            var cue = meter.State(second);
            Assert.True(cue.Stage == Stage.SwitchSides, $"at {second} s");
            Assert.Equal("Switch sides", cue.Counter);
            Assert.Equal(1, cue.SideIndex);
            Assert.True(Fill(cue) == 0, "the meter empties for the cue");
        }

        var again = meter.State(33);
        Assert.Equal(Stage.Rep, again.Stage);
        Assert.Equal("Rep 1 of 10", again.Counter);
        Assert.Equal(1, again.SideIndex);
        Assert.Equal(Phase.Rising, again.Phase);

        Assert.Equal("Rep 10 of 10", meter.State(62.9).Counter);
        Assert.Equal(Stage.Finished, meter.State(63).Stage);
        Assert.True(
            (int)meter.MeterSeconds + StrengthTiming.SetGraceSeconds
                == new StrengthSet(StrengthTestSupport.Movement("SQT-06"), 2).PlannedSeconds,
            "the meter and the set clock agree");
    }

    // Holds

    [Fact]
    public void testADoseWithAHoldRisesHoldsThenFalls()
    {
        var meter = Assert.IsType<RepPacer>(Pacer("12 reps, alternating, 2 s hold"));
        Assert.Equal(5, meter.RepSeconds);

        var top = meter.State(1.5);
        Assert.Equal(Phase.Holding, top.Phase);
        Assert.Equal(Direction.Hold, top.Direction);
        Assert.Equal((double?)1, Fill(top));
        Assert.Equal(Phase.Holding, meter.State(3.4).Phase);

        var down = meter.State(3.5);
        Assert.Equal(Phase.Falling, down.Phase);
        Assert.Equal(1, Unwrap(Fill(down)), 1e-9);
        Assert.Equal(2, meter.State(5).Rep);
        Assert.True(meter.State(60).Stage == Stage.Finished, "alternating reps all count toward the 12");
    }

    // Pause

    [Fact]
    public void testPausedStateFreezesRepAndFill()
    {
        var meter = Assert.IsType<RepPacer>(Pacer("12 reps"));
        var running = meter.State(7.1);
        var paused = meter.State(7.1, paused: true);
        Assert.Equal(Direction.Paused, paused.Direction);
        Assert.Equal(running.Rep, paused.Rep);
        Assert.Equal(running.Phase, paused.Phase);
        Assert.Equal(running.Level, paused.Level);
    }

    // Reduce Motion

    [Fact]
    public void testReduceMotionStepsWholeSegments()
    {
        var meter = Assert.IsType<RepPacer>(Pacer("12 reps"));
        for (var tenth = 0; tenth < 360; tenth++)
        {
            var second = tenth / 10.0;
            var state = meter.State(second, stepped: true);
            Assert.True(state.Level.IsStepped, $"a smooth level at {second} s with Reduce Motion on");
            Assert.True(state.Level.Filled == (int)(second / 3), $"one segment fills per rep, at {second} s");
            Assert.Equal((int)(second / 3) + 1, state.Rep);
        }
        Assert.Equal(RepPacerLevel.Stepped(12), meter.State(36, stepped: true).Level);
        Assert.True(meter.State(31, stepped: true).Counter == meter.State(31).Counter, "the counter is the same either way");
    }

    // No meter

    [Fact]
    public void testHoldsSecondsDosesAndSlowMovesHaveNoMeter()
    {
        Assert.Null(Pacer("30 s hold"));
        Assert.Null(Pacer("6 × 5 s"));
        Assert.Null(Pacer("45–60 s"));
        var slow = new StrengthSet(StrengthTestSupport.Movement("COR-16"), 3);
        Assert.Null(RepPacer.Make(
            slow.Reps, slow.PerSide, slow.HoldSeconds,
            StrengthTiming.RepPaceSeconds, StrengthTiming.SwitchSidesSeconds));
        Assert.Equal(StrengthTestSupport.Movement("COR-16").BlockSeconds, slow.PlannedSeconds);
    }
}
