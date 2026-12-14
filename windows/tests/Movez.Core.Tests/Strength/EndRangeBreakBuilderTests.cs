using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Strength;
using Rule = Movez.Core.Strength.StrengthRelaxationRule;

namespace Movez.Core.Tests.Strength;

public sealed class EndRangeBreakBuilderTests
{
    private static StrengthLibrary Library => StrengthTestSupport.Library;

    private static EndRangeBreakBuilder Builder => new(Library);

    private static EndRangeBreak Build(ulong seed, IReadOnlySet<Region>? avoiding = null, Action<StrengthContext>? configure = null)
    {
        var context = StrengthTestSupport.EverythingContext(seed);
        configure?.Invoke(context);
        return Builder.Build(context, avoiding ?? new HashSet<Region>());
    }

    [Fact]
    public void testFourEndMovesOfAMinuteTotalling260Seconds()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var endRange = Build(unchecked((ulong)seed * 13 + 5));
            Assert.Equal(4, endRange.Blocks.Count);
            Assert.True(endRange.Blocks.All(block => block.Movement.Bucket == StrengthBucket.End), StrengthTestSupport.Show(endRange.MovementIds));
            Assert.True(endRange.Blocks.All(block => block.Seconds == 60));
            Assert.True(endRange.Blocks.All(block => block.SecondsPerSide == (block.PerSide ? 30 : 60)));
            Assert.True(endRange.MovementIds.Distinct().Count() == 4, "a move repeated inside the break");
            Assert.Equal(260, endRange.PlannedSeconds);
            Assert.Equal(260, new PlannedBreak.EndRange(endRange).PlannedSeconds);
            Assert.Equal(History.BreakKind.EndRange, new PlannedBreak.EndRange(endRange).Kind);
        }
    }

    [Fact]
    public void testNothingServedTodayIsDrawn()
    {
        var end = Library.MovementsIn(StrengthBucket.End).Select(movement => movement.Id).ToList();
        var served = new HashSet<string>(end.Take(end.Count - 8));
        for (var seed = 0; seed < 200; seed++)
        {
            var endRange = Build((ulong)seed, configure: context => context.UsedStrengthIdsToday = served);
            Assert.False(served.Overlaps(endRange.MovementIds), StrengthTestSupport.Show(endRange.MovementIds));
            Assert.Empty(endRange.Relaxed);
        }
    }

    /// <summary>The regions the day's strength breaks worked are left alone while another move will do.</summary>
    [Fact]
    public void testTheDaysWorkedRegionsAreAvoidedWherePossible()
    {
        var worked = new HashSet<Region> { Region.Hip, Region.Glute, Region.Quad };
        for (var seed = 0; seed < 200; seed++)
        {
            var endRange = Build((ulong)seed, worked);
            foreach (var block in endRange.Blocks)
            {
                Assert.False(worked.Overlaps(block.Movement.Regions), $"{block.Movement.Id} works {string.Join(", ", block.Movement.Regions)}");
            }
        }
        // Every END move but a handful touches the hips, so avoiding them all leaves too few: the
        // break still has four moves.
        var everything = new HashSet<Region>(RegionExtensions.AllCases);
        Assert.Equal(4, Build(1, everything).Blocks.Count);
    }

    [Fact]
    public void testTheWallAndTheDifficultyRulesHold()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var endRange = Build((ulong)seed, configure: context =>
            {
                context.SolidWallNearby = false;
                context.DifficultyCap = 2;
                context.UnlockedBuckets = new HashSet<StrengthBucket>();
            });
            foreach (var block in endRange.Blocks)
            {
                Assert.False(block.Movement.Settings.Contains(MovementSetting.Wall), block.Movement.Id);
                Assert.True(block.Movement.Difficulty <= 2, block.Movement.Id);
            }
        }
    }

    [Fact]
    public void testTheSameContextBuildsTheIdenticalBreak()
    {
        var shoulder = new HashSet<Region> { Region.Shoulder };
        for (var seed = 0; seed < 50; seed++)
        {
            Assert.Equal(Build((ulong)seed, shoulder), Build((ulong)seed, shoulder));
        }
        Assert.True(Enumerable.Range(0, 40).Select(seed => string.Join(",", Build((ulong)seed).MovementIds)).Distinct().Count() > 10);
    }

    [Fact]
    public void testAnExhaustedPoolStillBuildsFourMoves()
    {
        var everything = new HashSet<string>(Library.Movements.Select(movement => movement.Id));
        var endRange = Build(3, configure: context =>
        {
            context.UsedStrengthIdsToday = everything;
            context.Excluded = everything;
        });
        Assert.Equal(4, endRange.Blocks.Count);
        Assert.True(endRange.Blocks.All(block => block.Movement.Bucket == StrengthBucket.End));
        Assert.Contains(endRange.Relaxed, relaxation => relaxation.Rule == Rule.ServedToday);
        Assert.Contains(endRange.Relaxed, relaxation => relaxation.Rule == Rule.Excluded);
    }
}
