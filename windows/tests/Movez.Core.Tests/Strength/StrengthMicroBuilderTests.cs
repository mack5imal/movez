using Movez.Core.Library;
using Movez.Core.Strength;
using Rule = Movez.Core.Strength.StrengthRelaxationRule;

namespace Movez.Core.Tests.Strength;

public sealed class StrengthMicroBuilderTests
{
    private static StrengthLibrary Library => StrengthTestSupport.Library;

    private static StrengthMicroBuilder Builder => new(Library);

    private static StrengthMicroBreak Micro(ulong seed, Action<StrengthMicroContext>? configure = null)
    {
        var context = new StrengthMicroContext
        {
            DifficultyCap = 3,
            UnlockedBuckets = new HashSet<StrengthBucket>(StrengthBucketExtensions.AllCases),
            Seed = seed,
        };
        configure?.Invoke(context);
        return Builder.Build(context);
    }

    private static HashSet<Region> Regions(StrengthMicroBreak micro) =>
        new(micro.Blocks.SelectMany(block => block.Movement.Regions));

    [Fact]
    public void testOnlyEndMovesAndNeverTheFloor()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            foreach (var block in Micro(unchecked((ulong)seed * 17 + 2)).Blocks)
            {
                Assert.Equal(StrengthBucket.End, block.Movement.Bucket);
                Assert.False(block.Movement.OnFloor, $"{block.Movement.Id} is on the floor");
            }
        }
    }

    /// <summary>One per-side move for the minute, or two two-sided moves of thirty seconds.</summary>
    [Fact]
    public void testOnePerSideMoveAloneOrTwoTwoSidedMoves()
    {
        var singles = 0;
        var pairs = 0;
        for (var seed = 0; seed < 300; seed++)
        {
            var micro = Micro(unchecked((ulong)seed * 13 + 1));
            switch (micro.Blocks.Count)
            {
                case 1:
                    singles += 1;
                    Assert.True(micro.Blocks[0].PerSide, $"{micro.Blocks[0].Movement.Id} ran alone but is two-sided");
                    Assert.Equal(60, micro.Blocks[0].Seconds);
                    Assert.Equal(30, micro.Blocks[0].SecondsPerSide);
                    Assert.Equal(65, micro.TotalSeconds);
                    break;
                case 2:
                    pairs += 1;
                    Assert.True(micro.Blocks.All(block => !block.PerSide), $"a pair held {StrengthTestSupport.Show(micro.MovementIds)}");
                    Assert.True(micro.Blocks.All(block => block.Seconds == 30));
                    Assert.Equal(70, micro.TotalSeconds);
                    break;
                default:
                    Assert.Fail($"micro-break with {micro.Blocks.Count} blocks");
                    break;
            }
            Assert.Empty(micro.Relaxed);
        }
        Assert.True(singles > 0);
        Assert.True(pairs > 0);
    }

    [Fact]
    public void testTheSecondMoveKeepsTheFirstOnesPosture()
    {
        var sawSeated = false;
        for (var seed = 0; seed < 400; seed++)
        {
            var micro = Micro(unchecked((ulong)seed * 29 + 4));
            if (micro.Blocks.Count != 2)
            {
                continue;
            }
            var postures = micro.Blocks.Select(block => StrengthPostures.Of(block.Movement)).ToList();
            Assert.True(postures[0] == postures[1], StrengthTestSupport.Show(micro.MovementIds));
            if (postures[0] == StrengthPosture.Seated)
            {
                sawSeated = true;
            }
        }
        Assert.True(sawSeated, "seated pairs should come up");
    }

    [Fact]
    public void testNoRegionIsSharedWithThePreviousMicroBreak()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var previous = Micro((ulong)seed);
            var next = Micro(unchecked((ulong)seed + 1_000), context => context.LastMicroMovementIds = new HashSet<string>(previous.MovementIds));
            Assert.False(Regions(previous).Overlaps(Regions(next)),
                $"{StrengthTestSupport.Show(previous.MovementIds)} then {StrengthTestSupport.Show(next.MovementIds)}");
        }
    }

    /// <summary>The next full break's regions are avoided while another move will do.</summary>
    [Fact]
    public void testTheNextFullBreaksRegionsAreAvoidedWhenPossible()
    {
        var nextFull = new HashSet<string> { "END-24", "END-30" };
        var nextRegions = new HashSet<Region>(nextFull.Select(id => Library.Movement(id)).OfType<StrengthMovement>().SelectMany(movement => movement.Regions));
        for (var seed = 0; seed < 300; seed++)
        {
            var micro = Micro((ulong)seed, context => context.NextFullBreakIds = nextFull);
            Assert.False(nextRegions.Overlaps(Regions(micro)), StrengthTestSupport.Show(micro.MovementIds));
        }
    }

    [Fact]
    public void testNoMoveIsRepeatedInADayWhileThePoolAllows()
    {
        var servedToday = new HashSet<string>();
        IReadOnlySet<string> last = new HashSet<string>();
        for (var index = 0; index < 6; index++)
        {
            var micro = Micro((ulong)index, context =>
            {
                context.UsedStrengthIdsToday = new HashSet<string>(servedToday);
                context.LastMicroMovementIds = last;
            });
            Assert.DoesNotContain(micro.Relaxed, relaxation => relaxation.Rule == Rule.ServedToday);
            Assert.False(servedToday.Overlaps(micro.MovementIds),
                $"{StrengthTestSupport.Show(micro.MovementIds)} repeats {StrengthTestSupport.Show(servedToday)}");
            servedToday.UnionWith(micro.MovementIds);
            last = new HashSet<string>(micro.MovementIds);
        }
    }

    [Fact]
    public void testTheSameContextBuildsTheIdenticalMicroBreak()
    {
        static void Configure(StrengthMicroContext context) => context.LastMicroMovementIds = new HashSet<string> { "END-07" };
        for (var seed = 0; seed < 50; seed++)
        {
            Assert.Equal(Micro((ulong)seed, Configure), Micro((ulong)seed, Configure));
        }
        Assert.True(Enumerable.Range(0, 40).Select(seed => string.Join(",", Micro((ulong)seed).MovementIds)).Distinct().Count() > 10);
    }

    [Fact]
    public void testAnExhaustedPoolStillFillsThePanel()
    {
        var everything = new HashSet<string>(Library.Movements.Select(movement => movement.Id));
        var micro = Micro(5, context =>
        {
            context.UsedStrengthIdsToday = everything;
            context.Excluded = everything;
            context.LastMicroMovementIds = new HashSet<string>(Library.MovementsIn(StrengthBucket.End).Select(movement => movement.Id));
        });
        Assert.NotEmpty(micro.Blocks);
        Assert.True(micro.Blocks.All(block => block.Movement.Bucket == StrengthBucket.End && !block.Movement.OnFloor));
        Assert.Contains(micro.Relaxed, relaxation => relaxation.Rule == Rule.ServedToday);
        Assert.Contains(micro.Relaxed, relaxation => relaxation.Rule == Rule.PreviousMicroRegion);
    }
}
