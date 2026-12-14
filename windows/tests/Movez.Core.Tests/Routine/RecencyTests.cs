using Movez.Core.History;
using Movez.Core.Routine;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Routine;

/// <summary>The three-day memory that stops the builders serving the same movements every day.</summary>
public class RecencyTests
{
    private static readonly TimeSpan day = TimeSpan.FromHours(24);

    [Fact]
    public void testYesterdayCountsMostAndTheFourthDayIsForgotten()
    {
        Assert.Equal(1, Recency.Weight(daysAgo: 1), tolerance: 0.001);
        Assert.Equal(2.0 / 3.0, Recency.Weight(daysAgo: 2), tolerance: 0.001);
        Assert.Equal(1.0 / 3.0, Recency.Weight(daysAgo: 3), tolerance: 0.001);
        Assert.Equal(0, Recency.Weight(daysAgo: 4));
        Assert.Equal(0, Recency.Weight(daysAgo: 0)); // today is handled by the no-repeats rule
        Assert.Equal(0, Recency.Weight(daysAgo: -1));
    }

    [Fact]
    public void testTheMultiplierFallsWithTheScoreAndNeverReachesZero()
    {
        foreach (var penalty in new[] { Recency.MovementPenalty, Recency.StrengthModePenalty })
        {
            Assert.Equal(1, Recency.Multiplier(score: 0, penalty: penalty), tolerance: 0.001);
            Assert.True(Recency.Multiplier(score: 3, penalty: penalty) < Recency.Multiplier(score: 1, penalty: penalty));
            Assert.True(Recency.Multiplier(score: 50, penalty: penalty) > 0, "a pool that has all been served still has to serve");
        }
        var movement = Recency.Multiplier(score: 1, penalty: Recency.MovementPenalty);
        var strength = Recency.Multiplier(score: 1, penalty: Recency.StrengthModePenalty);
        Assert.Equal(1.0 / 6.0, movement, tolerance: 0.001); // once yesterday, Movement mode
        Assert.Equal(1.0 / 3.0, strength, tolerance: 0.001); // once yesterday, Strength mode
    }

    [Fact]
    public void testScoresAreReadOutOfHistoryByCalendarDay()
    {
        var today = SchedulerHarness.MondayMorning;
        var history = new HistoryStore();
        foreach (var (id, daysAgo) in new[] { ("FLX-01", 1.0), ("FLX-02", 2.0), ("FLX-03", 3.0), ("FLX-04", 5.0) })
        {
            history.Record(new MovementCompletion(id, today - daysAgo * day, Seconds: 60, RoutineId: Guid.NewGuid()));
        }
        history.Record(new MovementCompletion("FLX-01", today, Seconds: 60, RoutineId: Guid.NewGuid()));

        var scores = history.RecencyScores(today);
        Assert.Equal(1, scores.GetValueOrDefault("FLX-01"), tolerance: 0.001); // today's serving is not counted
        Assert.Equal(2.0 / 3.0, scores.GetValueOrDefault("FLX-02"), tolerance: 0.001);
        Assert.Equal(1.0 / 3.0, scores.GetValueOrDefault("FLX-03"), tolerance: 0.001);
        Assert.False(scores.ContainsKey("FLX-04"), "five days ago is outside the horizon");
    }

    [Fact]
    public void testDoingTheSameMovementTwiceInTheHorizonWeighsItDownFurther()
    {
        var today = SchedulerHarness.MondayMorning;
        var history = new HistoryStore();
        foreach (var daysAgo in new[] { 1.0, 2.0 })
        {
            history.Record(new MovementCompletion("CIR-01", today - daysAgo * day, Seconds: 60, RoutineId: Guid.NewGuid()));
        }

        var score = history.RecencyScores(today).GetValueOrDefault("CIR-01");
        Assert.Equal(1 + 2.0 / 3.0, score, tolerance: 0.001);
        Assert.True(
            Recency.Multiplier(score: score, penalty: Recency.MovementPenalty)
            < Recency.Multiplier(score: 1, penalty: Recency.MovementPenalty));
    }
}
