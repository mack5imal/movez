using Movez.Core.Library;
using Movez.Core.Routine;
using static Movez.Core.Tests.Library.TestLibraries;

namespace Movez.Core.Tests.Routine;

public sealed class MicroBreakBuilderTests
{
    private static MovementLibrary Library => RoutineTestSupport.Library;

    private static MicroBreakBuilder Builder => RoutineTestSupport.MicroBuilder;

    private static MicroBreak Micro(ulong seed, Action<MicroContext>? configure = null)
    {
        var context = new MicroContext { Seed = seed };
        configure?.Invoke(context);
        return Builder.Build(context);
    }

    /// <summary>One per-side movement for the whole minute, or two one-sided movements of thirty seconds.</summary>
    [Fact]
    public void testAPerSideMovementRunsAloneAndTheRestComeInPairs()
    {
        var singles = 0;
        var pairs = 0;
        for (var seed = 0; seed < 300; seed++)
        {
            var micro = Micro((ulong)(seed * 13 + 1));
            switch (micro.Blocks.Count)
            {
                case 1:
                    singles += 1;
                    Assert.True(micro.Blocks[0].PerSide, $"{micro.Blocks[0].Movement.Id} ran alone but is one-sided");
                    Assert.Equal(60, micro.Blocks[0].Seconds);
                    Assert.Equal(30, micro.Blocks[0].SecondsPerSide);
                    Assert.True(micro.TotalSeconds == 65, "the minute and its lead-in");
                    break;
                case 2:
                    pairs += 1;
                    Assert.True(micro.Blocks.All(block => !block.PerSide), $"a pair held {string.Join(", ", micro.MovementIds)}");
                    Assert.True(micro.Blocks.All(block => block.Seconds == 30));
                    Assert.True(micro.TotalSeconds == 70, "two halves, each after its lead-in");
                    break;
                default:
                    Assert.Fail($"micro-break with {micro.Blocks.Count} blocks");
                    break;
            }
        }
        Assert.True(singles > 0);
        Assert.True(pairs > singles, "a third of the pool is per-side, so pairs should dominate");
    }

    [Fact]
    public void testOnlyServesMicroEligibleMovements()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var micro = Micro((ulong)(seed * 17 + 2));
            foreach (var block in micro.Blocks)
            {
                Assert.True(block.Movement.MicroEligible, $"{block.Movement.Id} is not micro-eligible");
                Assert.False(block.Movement.NeedsEquipment);
                Assert.False(block.Movement.RequiresFloor);
            }
        }
    }

    /// <summary>
    /// The movement is drawn from the whole pool, so a bucket comes up in proportion to how many
    /// movements it has. Drawing the bucket first gave the eight eye and breathing movements the odds
    /// of the sixteen stretches.
    /// </summary>
    [Fact]
    public void testBucketsComeUpInProportionToTheirSize()
    {
        var pool = Builder.Candidates(new MicroContext());
        var served = new Dictionary<Bucket, int>();
        var total = 0;
        for (var seed = 0; seed < 3_000; seed++)
        {
            foreach (var block in Micro((ulong)(seed * 31 + 6)).Blocks)
            {
                served[block.Movement.Bucket] = served.GetValueOrDefault(block.Movement.Bucket) + 1;
                total += 1;
            }
        }
        var eyeBreath = (double)(served.GetValueOrDefault(Bucket.Eye) + served.GetValueOrDefault(Bucket.Bre)) / total;
        var eyeBreathPool = (double)pool.Count(movement => movement.Bucket == Bucket.Eye || movement.Bucket == Bucket.Bre) / pool.Count;
        // Pairs are one-sided, and every eye and breathing movement is one-sided, so they run a
        // little above their share of the pool. They used to run at more than twice it.
        Assert.True(Math.Abs(eyeBreath - eyeBreathPool) <= 0.05, $"eye and breathing are {(int)(eyeBreath * 100)}% of micro movements");
        AssertSetEqual(BucketExtensions.AllCases, served.Keys, "missing buckets:");
    }

    [Fact]
    public void testNeverRepeatsTheLastMicroTheNextFullBreakOrAnythingFromToday()
    {
        var forbidden = new HashSet<string> { "CIR-04", "CIR-02", "EYE-01", "EYE-02" };
        var upcoming = new HashSet<string> { "CIR-01", "FLX-01", "HWF-06" };
        var today = new HashSet<string> { "BRE-01", "BAL-01", "STR-11", "CIR-12" };
        for (var seed = 0; seed < 200; seed++)
        {
            var micro = Micro((ulong)(seed * 31 + 6), context =>
            {
                context.LastMicroMovementIds = forbidden;
                context.NextFullRoutineIds = upcoming;
                context.UsedMovementIdsToday = today;
            });
            Assert.DoesNotContain(micro.MovementIds, forbidden.Contains);
            Assert.DoesNotContain(micro.MovementIds, upcoming.Contains);
            Assert.DoesNotContain(micro.MovementIds, today.Contains);
        }
    }

    /// <summary>
    /// The same rules, judged by family: a hip-flexor stretch in the last micro, the next full break
    /// or earlier today rules out every hip-flexor stretch.
    /// </summary>
    [Fact]
    public void testFamiliesCountAsTheMovementForEveryRule()
    {
        AssertNeverServed(["FLX-01", "FLX-03", "BAL-18"], context => context.LastMicroMovementIds = new HashSet<string> { "FLX-02" });
        AssertNeverServed(["CIR-04", "BAL-13"], context => context.NextFullRoutineIds = new HashSet<string> { "STR-26" });
        AssertNeverServed(["HWF-01", "HWF-03"], context => context.UsedMovementIdsToday = new HashSet<string> { "HWF-02" });
    }

    private static void AssertNeverServed(HashSet<string> ids, Action<MicroContext> configure)
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var served = new HashSet<string>(Micro((ulong)(seed * 53 + 1), configure).MovementIds);
            Assert.False(served.Overlaps(ids), string.Join(", ", served));
        }
    }

    [Fact]
    public void testAPairIsNeverTwoOfOneFamily()
    {
        for (var seed = 0; seed < 2_000; seed++)
        {
            var micro = Micro((ulong)(seed * 59 + 4));
            var keys = micro.Blocks.Select(block => block.Movement.FamilyKey).ToList();
            Assert.True(keys.Distinct().Count() == keys.Count, string.Join(", ", micro.MovementIds));
        }
    }

    /// <summary>A day long enough to use up the pool still gets a micro-break, rather than an empty panel.</summary>
    [Fact]
    public void testAnExhaustedDayStillServesSomething()
    {
        var everything = new HashSet<string>(Library.MicroEligible.Select(movement => movement.Id));
        var micro = Micro(3, context => context.UsedMovementIdsToday = everything);
        Assert.NotEmpty(micro.Blocks);
    }

    /// <summary>
    /// A user who has excluded all but two micro movements, both of them in the last micro-break,
    /// still gets a micro-break rather than an empty panel that plays two chimes (LIB-7).
    /// </summary>
    [Fact]
    public void testAPoolTheExclusionsAndTheLastMicroUseUpStillServesSomething()
    {
        var micro = Library.MicroEligible.Select(movement => movement.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
        var kept = new HashSet<string>(micro.Skip(micro.Count - 2));
        var excluded = new HashSet<string>(micro);
        excluded.ExceptWith(kept);
        for (var seed = 0; seed < 50; seed++)
        {
            var served = Micro((ulong)(seed * 29 + 3), context =>
            {
                context.Excluded = excluded;
                context.LastMicroMovementIds = kept;
            });
            Assert.True(served.Blocks.Count > 0, $"seed {seed} served an empty micro-break");
        }
    }

    /// <summary>
    /// Before the exclusions are let go, the last micro-break and the next full break are: a movement
    /// the user kept beats one they turned off.
    /// </summary>
    [Fact]
    public void testTheLastMicroIsLetGoBeforeTheExclusions()
    {
        var micro = Library.MicroEligible.Where(movement => movement.PerSide).Select(movement => movement.Id)
            .OrderBy(id => id, StringComparer.Ordinal).ToList();
        var kept = new HashSet<string>(micro.Take(1));
        var excluded = new HashSet<string>(Library.MicroEligible.Select(movement => movement.Id));
        excluded.ExceptWith(kept);
        for (var seed = 0; seed < 50; seed++)
        {
            var served = Micro((ulong)(seed * 31 + 5), context =>
            {
                context.Excluded = excluded;
                context.LastMicroMovementIds = kept;
            });
            AssertSetEqual(kept, served.MovementIds, $"seed {seed}");
        }
    }

    /// <summary>
    /// The difficulty cap holds in micro-breaks as it does in full breaks: a Beginner is never served
    /// one of the harder balance poses (LIB-1).
    /// </summary>
    [Fact]
    public void testMicroBreaksKeepToTheDifficultyCap()
    {
        for (var seed = 0; seed < 500; seed++)
        {
            var served = Micro((ulong)(seed * 41 + 8), context => context.DifficultyCap = 1);
            Assert.NotEmpty(served.Blocks);
            foreach (var block in served.Blocks)
            {
                Assert.True(block.Movement.Difficulty <= 1, $"{block.Movement.Id} is above the Beginner cap");
            }
        }
        var capped = new MicroContext { DifficultyCap = 1 };
        Assert.True(Builder.Candidates(capped).All(movement => movement.Difficulty <= 1));
        Assert.True(Builder.Candidates(new MicroContext()).Any(movement => movement.Difficulty == 2), "the default cap keeps the moderate moves");
    }

    [Fact]
    public void testConsecutiveMicrosDoNotRepeat()
    {
        IReadOnlySet<string> previous = new HashSet<string>();
        for (var index = 0; index < 24; index++)
        {
            var last = previous;
            var micro = Micro((ulong)(index * 37 + 7), context => context.LastMicroMovementIds = last);
            Assert.False(micro.MovementIds.Any(previous.Contains), $"micro {index} repeated a movement");
            previous = new HashSet<string>(micro.MovementIds);
        }
    }

    [Fact]
    public void testNothingIsServedThatNeedsWhatTheUserLacks()
    {
        var lacking = new HashSet<Requirement> { Requirement.Wall, Requirement.Stairs };
        for (var seed = 0; seed < 300; seed++)
        {
            var micro = Micro((ulong)(seed * 7 + 2), context => context.Unavailable = lacking);
            Assert.NotEmpty(micro.Blocks);
            foreach (var block in micro.Blocks)
            {
                Assert.False(block.Movement.NeedsAny(lacking), block.Movement.Id);
            }
        }
    }

    [Fact]
    public void testExcludedMovementsNeverAppear()
    {
        var excluded = new HashSet<string>(Library.MicroEligible.Where(movement => movement.Bucket == Bucket.Cir).Select(movement => movement.Id));
        for (var seed = 0; seed < 100; seed++)
        {
            var micro = Micro((ulong)(seed * 43 + 9), context => context.Excluded = excluded);
            Assert.DoesNotContain(micro.MovementIds, excluded.Contains);
        }
    }

    [Fact]
    public void testDeterministicForTheSameSeed()
    {
        var first = Micro(5_150);
        var second = Micro(5_150);
        Assert.Equal(first.MovementIds, second.MovementIds);
    }
}
