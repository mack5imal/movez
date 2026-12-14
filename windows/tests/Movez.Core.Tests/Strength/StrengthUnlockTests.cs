using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Strength;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Strength;

/// <summary>A strength bucket's difficulty-3 moves unlock after five difficulty-2 completions in it (S9).</summary>
public sealed class StrengthUnlockTests
{
    private static StrengthLibrary Library => StrengthTestSupport.Library;

    private static List<string> Ids(StrengthBucket bucket, int difficulty) =>
        Library.MovementsIn(bucket).Where(movement => movement.Difficulty == difficulty).Select(movement => movement.Id).ToList();

    /// <summary>Completions spread across the bucket's difficulty-2 moves, as a rotation would serve them.</summary>
    private static List<MovementCompletion> Completions(StrengthBucket bucket, int count)
    {
        var pool = Ids(bucket, 2);
        return Enumerable.Range(0, count).Select(index => new MovementCompletion(
            pool[index % pool.Count],
            SchedulerHarness.MondayMorning.AddSeconds(index * 86_400.0),
            45,
            Guid.NewGuid())).ToList();
    }

    [Fact]
    public void testFourHingeCompletionsLeaveItsHardestMovesLockedAndFiveUnlockThem()
    {
        var hingeThree = Ids(StrengthBucket.Hng, 3);
        var pushThree = Ids(StrengthBucket.Psh, 3);
        Assert.NotEmpty(hingeThree);
        Assert.NotEmpty(pushThree);

        var four = StrengthUnlock.UnlockedBuckets(Library, Completions(StrengthBucket.Hng, 4));
        Assert.False(four.Contains(StrengthBucket.Hng), "four is one short");

        var five = StrengthUnlock.UnlockedBuckets(Library, Completions(StrengthBucket.Hng, 5));
        // Five in total, across different moves, unlock the bucket, and push has earned nothing.
        Assert.True(five.SetEquals([StrengthBucket.Hng]));
    }

    [Fact]
    public void testOnlyDifficultyTwoCompletionsCount()
    {
        var easy = Ids(StrengthBucket.Hng, 1);
        var completions = Enumerable.Range(0, 10)
            .Select(index => new MovementCompletion(easy[index % easy.Count], SchedulerHarness.MondayMorning, 45, null));
        Assert.Empty(StrengthUnlock.UnlockedBuckets(Library, completions));
    }

    [Fact]
    public void testMovementModeCompletionsUnlockNothingInStrength()
    {
        var completions = Enumerable.Range(0, 10)
            .Select(_ => new MovementCompletion("STR-02", SchedulerHarness.MondayMorning, 60, null));
        Assert.Empty(StrengthUnlock.UnlockedBuckets(Library, completions));
    }
}
