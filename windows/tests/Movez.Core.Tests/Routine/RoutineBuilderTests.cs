using Movez.Core.Library;
using Movez.Core.Routine;

namespace Movez.Core.Tests.Routine;

using Routine = Movez.Core.Routine.Routine;

public sealed class RoutineBuilderTests
{
    private static MovementLibrary Library => RoutineTestSupport.Library;

    private static readonly HashSet<Bucket> WorkingBucketSet = [Bucket.Bal, Bucket.Flx, Bucket.Str];

    // MARK: - Validity at scale

    [Fact]
    public void testOneThousandGeneratedRoutinesValidate()
    {
        var count = 0;
        var problems = new List<string>();
        for (var day = 0; day < 125; day++)
        {
            var options = new RoutineTestSupport.DayOptions
            {
                Breaks = 8,
                Focus = FocusExtensions.AllCases[day % FocusExtensions.AllCases.Count],
                Equipment = day % 3 == 0 ? new HashSet<Equipment> { Equipment.Band, Equipment.Ball } : new HashSet<Equipment>(),
            };
            foreach (var routine in RoutineTestSupport.SimulateDay((ulong)(day * 104_729 + 11), options))
            {
                count += 1;
                var found = RoutineValidator.Validate(routine, Library);
                if (found.Count > 0)
                {
                    problems.Add($"day {day} · [{string.Join(", ", routine.MovementIds)}]: {string.Join("; ", found)}");
                }
            }
        }
        Assert.Equal(1_000, count);
        Assert.True(problems.Count == 0, string.Join("\n", problems.Take(5)));
    }

    /// <summary>
    /// No movement is exempt: walk lap, distance gaze and diaphragmatic breathing used to recur
    /// freely, and were among the most-served movements because of it.
    /// </summary>
    [Fact]
    public void testNoMovementRepeatsWithinADay()
    {
        for (var day = 0; day < 40; day++)
        {
            var options = new RoutineTestSupport.DayOptions { Breaks = 8 };
            var routines = RoutineTestSupport.SimulateDay((ulong)(day * 7_919 + 3), options);
            var repeated = Repeated(routines.SelectMany(routine => routine.MovementIds));
            Assert.True(repeated.Count == 0, $"day {day} repeated [{string.Join(", ", repeated)}]");
        }
    }

    // MARK: - Families

    /// <summary>
    /// A single-leg calf raise hold followed by a single-leg calf raise is the same exercise twice,
    /// whatever buckets they are filed under.
    /// </summary>
    [Fact]
    public void testNoBreakHoldsTwoMovementsOfOneFamily()
    {
        for (var seed = 0; seed < 1_000; seed++)
        {
            var routine = RoutineTestSupport.Routine((ulong)(seed * 29 + 5), context => context.DifficultyCap = 3);
            var keys = routine.Blocks.Select(block => block.Movement.FamilyKey).ToList();
            Assert.True(keys.Distinct().Count() == keys.Count, $"seed {seed}: [{string.Join(", ", routine.MovementIds)}]");
        }
    }

    [Fact]
    public void testNoFamilyRepeatsWithinADay()
    {
        for (var day = 0; day < 40; day++)
        {
            var options = new RoutineTestSupport.DayOptions { Breaks = 8 };
            var routines = RoutineTestSupport.SimulateDay((ulong)(day * 7_919 + 3), options);
            var repeated = Repeated(routines.SelectMany(routine => routine.Blocks).Select(block => block.Movement.FamilyKey));
            Assert.True(repeated.Count == 0, $"day {day} repeated [{string.Join(", ", repeated)}]");
        }
    }

    /// <summary>Served yesterday, one hip-flexor stretch makes the others rarer today too.</summary>
    [Fact]
    public void testAFamilyMemberServedYesterdayMakesItsSiblingsRarer()
    {
        var hipFlexors = new HashSet<string> { "FLX-01", "FLX-02", "FLX-03", "BAL-18" };
        double Share(IReadOnlyDictionary<string, double> recency)
        {
            var hits = 0;
            const int draws = 2_000;
            for (var seed = 0; seed < draws; seed++)
            {
                var routine = RoutineTestSupport.Routine((ulong)(seed * 41 + 9), context => context.Recency = recency);
                if (routine.MovementIds.Any(hipFlexors.Contains))
                {
                    hits += 1;
                }
            }
            return (double)hits / draws;
        }
        var fresh = Share(new Dictionary<string, double>());
        var afterOne = Share(new Dictionary<string, double> { ["FLX-01"] = Recency.Weight(daysAgo: 1) });
        Assert.True(afterOne < fresh * 0.6, $"fresh {fresh}, after FLX-01 yesterday {afterOne}");
    }

    // MARK: - Shape

    [Fact]
    public void testEveryRoutineHasTheSameShape()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var routine = RoutineTestSupport.Routine((ulong)(seed * 13 + 1));
            var buckets = routine.Buckets;
            Assert.Equal(5, buckets.Count);
            Assert.True(buckets[0] == Bucket.Cir, "every routine opens on circulation");
            Assert.True(WorkingBucketSet.SetEquals(buckets.Skip(1).Take(3)), $"seed {seed}: [{string.Join(", ", buckets)}]");
            Assert.True(Routine.Closers.Contains(buckets[4]), $"seed {seed} closes on {buckets[4]}");
            Assert.True(routine.Blocks.All(block => block.Seconds == 60));
            Assert.True(routine.TotalSeconds == 325, "five minutes of movement and five lead-ins");
        }
    }

    [Fact]
    public void testTheWorkingBlocksComeInEveryOrder()
    {
        var orders = new HashSet<string>();
        for (var seed = 0; seed < 200; seed++)
        {
            orders.Add(string.Join(",", RoutineTestSupport.Routine((ulong)(seed * 19 + 3)).Buckets.Skip(1).Take(3)));
        }
        Assert.True(orders.Count == 6, $"only {orders.Count} of the six orders appeared");
    }

    /// <summary>
    /// The closer is one pool, so each closer movement is about as likely as any other, rather than
    /// each of the three buckets taking a third whatever its size.
    /// </summary>
    [Fact]
    public void testTheCloserIsDrawnFromOnePool()
    {
        var counts = new Dictionary<Bucket, int>();
        const int draws = 2_000;
        for (var seed = 0; seed < draws; seed++)
        {
            var closer = RoutineTestSupport.Routine((ulong)(seed * 7 + 11)).Buckets[4];
            counts[closer] = counts.GetValueOrDefault(closer) + 1;
        }
        var pool = RoutineTestSupport.Builder.Candidates(new RoutineContext()).Where(movement => Routine.Closers.Contains(movement.Bucket)).ToList();
        foreach (var bucket in Routine.Closers)
        {
            var expected = (double)pool.Count(movement => movement.Bucket == bucket) / pool.Count;
            var observed = (double)counts.GetValueOrDefault(bucket) / draws;
            Assert.True(Math.Abs(observed - expected) <= 0.05, $"{bucket.RawValue()} closes {(int)(observed * 100)}% of breaks");
        }
    }

    [Fact]
    public void testStrengthRegionsNeverRepeatInConsecutiveBreaks()
    {
        for (var day = 0; day < 25; day++)
        {
            var options = new RoutineTestSupport.DayOptions { Breaks = 8 };
            var routines = RoutineTestSupport.SimulateDay((ulong)(day * 31 + 5), options);
            foreach (var (previous, current) in routines.Zip(routines.Skip(1)))
            {
                var overlap = new HashSet<Region>(previous.StrengthRegions);
                overlap.IntersectWith(current.StrengthRegions);
                Assert.True(
                    overlap.Count == 0,
                    $"day {day}: [{string.Join(", ", previous.MovementIds)}] and [{string.Join(", ", current.MovementIds)}] share "
                        + string.Join(", ", overlap.Select(region => region.RawValue())));
            }
        }
    }

    // MARK: - Variety across days

    /// <summary>
    /// Thirty days of a few breaks a day, with the history threaded forward the way the coordinator
    /// threads it.
    /// </summary>
    /// <remarks>
    /// This is the shape of a real week for someone who takes one or two breaks a day, and it is where
    /// the old builder was at its worst: 39 of the 124 eligible movements ever appeared, and one
    /// circulation movement was in 38% of routines, because selection took whichever movement was
    /// closest to an ideal length and broke ties by id.
    /// </remarks>
    private static List<Routine> SimulateMonth(int breaksPerDay)
    {
        var served = new List<(string Id, int Day)>();
        var routines = new List<Routine>();

        for (var day = 0; day < 30; day++)
        {
            var scores = new Dictionary<string, double>();
            foreach (var entry in served)
            {
                scores[entry.Id] = scores.GetValueOrDefault(entry.Id) + Recency.Weight(daysAgo: day - entry.Day);
            }
            var options = new RoutineTestSupport.DayOptions
            {
                Breaks = breaksPerDay,
                DifficultyCap = 3,
                Recency = scores,
            };

            var today = RoutineTestSupport.SimulateDay((ulong)(day * 104_729 + 17), options);
            routines.AddRange(today);
            var currentDay = day;
            served.AddRange(today.SelectMany(routine => routine.MovementIds).Select(id => (id, currentDay)));
        }
        return routines;
    }

    [Fact]
    public void testAMonthOfBreaksReachesMostOfTheLibrary()
    {
        var routines = SimulateMonth(breaksPerDay: 2);
        var ids = routines.SelectMany(routine => routine.MovementIds).ToList();
        var counts = ids.GroupBy(id => id).ToDictionary(group => group.Key, group => group.Count());

        Assert.Equal(60, routines.Count);
        var distinct = ids.Distinct().Count();
        Assert.True(distinct >= 80, $"only {distinct} distinct movements in a month");

        var topShare = (double)(counts.Values.DefaultIfEmpty(0).Max()) / routines.Count;
        Assert.True(topShare <= 0.15, $"one movement is in {(int)(topShare * 100)}% of routines");
    }

    /// <summary>
    /// Circulation, balance, flexibility and strength each take exactly a fifth of the blocks. Under
    /// the old rules strength was 4% of them.
    /// </summary>
    [Fact]
    public void testEachWorkingBucketIsAFifthOfAMonth()
    {
        var buckets = SimulateMonth(breaksPerDay: 3).SelectMany(routine => routine.Buckets).ToList();
        foreach (var bucket in new[] { Bucket.Cir, Bucket.Bal, Bucket.Flx, Bucket.Str })
        {
            var share = (double)buckets.Count(found => found == bucket) / buckets.Count;
            Assert.True(Math.Abs(share - 0.2) <= 0.0001, $"{bucket.RawValue()} is {(int)(share * 100)}% of a month");
        }
    }

    [Fact]
    public void testNoRoutineIsServedTwiceInAMonth()
    {
        var routines = SimulateMonth(breaksPerDay: 3);
        var repeated = Repeated(routines.Select(routine => string.Join(",", routine.MovementIds)));
        Assert.True(repeated.Count == 0, $"repeated routines: [{string.Join("; ", repeated)}]");
    }

    /// <summary>Yesterday's movements are the ones a user notices coming round again.</summary>
    [Fact]
    public void testYesterdaysMovementsAreRarerThanTheRest()
    {
        var yesterdayCount = 0;
        var total = 0;

        for (var day = 0; day < 40; day++)
        {
            var options = new RoutineTestSupport.DayOptions { Breaks = 2, DifficultyCap = 3 };
            var yesterday = RoutineTestSupport.SimulateDay((ulong)(day * 7_919 + 5), options);
            var served = new HashSet<string>(yesterday.SelectMany(routine => routine.MovementIds));

            options.Recency = served.ToDictionary(id => id, _ => Recency.Weight(daysAgo: 1));
            var today = RoutineTestSupport.SimulateDay((ulong)(day * 7_919 + 6), options);

            foreach (var id in today.SelectMany(routine => routine.MovementIds))
            {
                total += 1;
                if (served.Contains(id))
                {
                    yesterdayCount += 1;
                }
            }
        }

        var share = (double)yesterdayCount / total;
        Assert.True(share < 0.1, $"{(int)(share * 100)}% of today came from yesterday");
    }

    // MARK: - Equipment, excludes, focus

    [Fact]
    public void testNoEquipmentMeansNoEquipmentMovements()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var routine = RoutineTestSupport.Routine((ulong)(seed * 3 + 1));
            foreach (var block in routine.Blocks)
            {
                Assert.False(block.Movement.NeedsEquipment, $"{block.Movement.Id} needs equipment");
            }
        }
    }

    [Fact]
    public void testOwnedEquipmentCanAppear()
    {
        var used = 0;
        for (var seed = 0; seed < 200; seed++)
        {
            var routine = RoutineTestSupport.Routine((ulong)(seed * 5 + 2), context =>
                context.Equipment = new HashSet<Equipment>(EquipmentExtensions.AllCases));
            used += routine.Blocks.Count(block => block.Movement.NeedsEquipment);
        }
        Assert.True(used >= 1, "equipment movements never appeared across 200 routines");
    }

    /// <summary>
    /// With no wall, no floor and no stairs, a month of breaks never serves a movement that needs
    /// one, and every break still has its five movements.
    /// </summary>
    [Fact]
    public void testNothingIsServedThatNeedsWhatTheUserLacks()
    {
        var none = new HashSet<Requirement> { Requirement.Wall, Requirement.Floor, Requirement.Stairs };
        for (var day = 0; day < 22; day++)
        {
            var options = new RoutineTestSupport.DayOptions { Unavailable = none, DifficultyCap = 3 };
            foreach (var routine in RoutineTestSupport.SimulateDay((ulong)(day * 31 + 5), options))
            {
                Assert.True(routine.Blocks.Count == 5, "the pools stay deep enough to fill every slot");
                foreach (var block in routine.Blocks)
                {
                    Assert.True(block.Movement.Requires.Count == 0,
                        $"{block.Movement.Id} needs [{string.Join(", ", block.Movement.Requires.Select(requirement => requirement.RawValue()))}]");
                }
            }
        }
    }

    [Fact]
    public void testOnlyTheMissingThingIsFilteredOut()
    {
        var served = new HashSet<string>();
        for (var day = 0; day < 22; day++)
        {
            var options = new RoutineTestSupport.DayOptions { Unavailable = new HashSet<Requirement> { Requirement.Stairs } };
            foreach (var routine in RoutineTestSupport.SimulateDay((ulong)(day * 17 + 3), options))
            {
                served.UnionWith(routine.MovementIds);
            }
        }
        var byId = Library.Movements.ToDictionary(movement => movement.Id);
        Assert.DoesNotContain(served, id => byId.TryGetValue(id, out var movement) && movement.Requires.Contains(Requirement.Stairs));
        Assert.True(served.Any(id => byId.TryGetValue(id, out var movement) && movement.Requires.Contains(Requirement.Floor)), "the floor is still on offer");
    }

    [Fact]
    public void testExcludedMovementsNeverAppear()
    {
        var excluded = new HashSet<string> { "CIR-01", "FLX-01", "STR-01", "BAL-01", "EYE-01", "BRE-01", "HWF-01" };
        for (var seed = 0; seed < 200; seed++)
        {
            var routine = RoutineTestSupport.Routine((ulong)(seed * 7 + 4), context => context.Excluded = excluded);
            Assert.DoesNotContain(routine.MovementIds, excluded.Contains);
            Assert.Empty(RoutineValidator.Validate(routine, Library, excluded));
        }
    }

    [Fact]
    public void testFocusRaisesTheShareItAsksFor()
    {
        static List<RoutineBlock> Blocks(Focus focus) =>
            Enumerable.Range(0, 200)
                .SelectMany(seed => RoutineTestSupport.Routine((ulong)(seed * 11 + 6), context => context.Focus = focus).Blocks)
                .ToList();

        var baseline = Blocks(Focus.None);
        var handsEyes = Blocks(Focus.MoreHandsEyes);
        var upperBack = Blocks(Focus.MoreUpperBack);

        var handsEyesRegions = new HashSet<Region> { Region.WristForearm, Region.Eyes };
        var baselineHandsEyes = baseline.Count(block => block.Movement.Regions.Any(handsEyesRegions.Contains));
        var focusedHandsEyes = handsEyes.Count(block => block.Movement.Regions.Any(handsEyesRegions.Contains));
        Assert.True(focusedHandsEyes > baselineHandsEyes, "more hands and eyes did not raise their share");

        var upperRegions = new HashSet<Region> { Region.Thoracic, Region.Chest, Region.Shoulder };
        var baselineUpper = baseline.Count(block => block.Movement.Regions.Any(upperRegions.Contains));
        var focusedUpper = upperBack.Count(block => block.Movement.Regions.Any(upperRegions.Contains));
        Assert.True(focusedUpper > baselineUpper, "more upper back did not raise the T-spine share");

        var core = Blocks(Focus.MoreCore);
        var baselineCore = baseline.Count(block => block.Movement.Regions.Contains(Region.LumbarCore));
        var focusedCore = core.Count(block => block.Movement.Regions.Contains(Region.LumbarCore));
        Assert.True(focusedCore > baselineCore, "more core did not raise the core share");

        RoutineTestSupport.Write(
            $"""
            Bucket distribution over 200 generated routines per condition

            focus        blocks   CIR   FLX   STR   BAL   HWF   EYE   BRE
            {Row("none", baseline)}
            {Row("moreHandsEyes", handsEyes)}
            {Row("moreUpperBack", upperBack)}
            {Row("moreCore", core)}

            Wrist/eye blocks   none {baselineHandsEyes}   moreHandsEyes {focusedHandsEyes}
            T-spine/Chest/Shoulder blocks   none {baselineUpper}   moreUpperBack {focusedUpper}
            L-spine/Core blocks   none {baselineCore}   moreCore {focusedCore}
            """,
            "routine-distribution.txt");
    }

    private static string Row(string label, List<RoutineBlock> blocks)
    {
        var counts = BucketExtensions.AllCases.Select(bucket =>
            blocks.Count(block => block.Movement.Bucket == bucket).ToString(System.Globalization.CultureInfo.InvariantCulture).Padded(6));
        return label.Padded(13) + blocks.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Padded(9) + string.Concat(counts);
    }

    // MARK: - Difficulty

    [Fact]
    public void testDifficultyCaps()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var beginner = RoutineTestSupport.Routine((ulong)(seed * 23 + 8), context => context.DifficultyCap = 1);
            Assert.True(beginner.Blocks.All(block => block.Movement.Difficulty == 1));

            var moderate = RoutineTestSupport.Routine((ulong)(seed * 29 + 9), context => context.DifficultyCap = 2);
            Assert.True(moderate.Blocks.All(block => block.Movement.Difficulty <= 2));

            var advanced = RoutineTestSupport.Routine((ulong)(seed * 31 + 10), context => context.DifficultyCap = 3);
            Assert.True(advanced.Blocks.All(block => block.Movement.Difficulty <= 2), "Diff 3 appeared without an unlock");
        }
    }

    [Fact]
    public void testUnlockedDifficultyThreeCanAppear()
    {
        // Narrow the strength block to STR-29 so the unlock is the only variable under test.
        var otherStrength = new HashSet<string>(Library.Movements
            .Where(movement => movement.Bucket == Bucket.Str && movement.Id != "STR-29")
            .Select(movement => movement.Id));

        var locked = RoutineTestSupport.Routine(99, context =>
        {
            context.DifficultyCap = 3;
            context.Excluded = otherStrength;
        });
        Assert.DoesNotContain("STR-29", locked.MovementIds);

        var unlocked = RoutineTestSupport.Routine(99, context =>
        {
            context.DifficultyCap = 3;
            context.Excluded = otherStrength;
            context.UnlockedDiff3 = new HashSet<string> { "STR-29" };
        });
        Assert.Contains("STR-29", unlocked.MovementIds);
    }

    // MARK: - Determinism

    [Fact]
    public void testSameSeedProducesTheSameRoutine()
    {
        var first = RoutineTestSupport.Routine(4_242);
        var second = RoutineTestSupport.Routine(4_242);
        Assert.Equal(first.MovementIds, second.MovementIds);
        Assert.Equal(first.Blocks.Select(block => block.Seconds), second.Blocks.Select(block => block.Seconds));

        var different = RoutineTestSupport.Routine(4_243);
        Assert.NotEqual(first.MovementIds, different.MovementIds);
    }

    [Fact]
    public void testWritesSampleRoutinesForEvidence()
    {
        var options = new RoutineTestSupport.DayOptions { Breaks = 6 };
        var routines = RoutineTestSupport.SimulateDay(2_026, options);
        var samples = new[] { routines[0], routines[1], routines[3] };
        RoutineTestSupport.Write(
            "Three routines from one simulated day (seed 2026)\n\n"
                + string.Join("\n\n", samples.Select(RoutineTestSupport.Describe)) + "\n",
            "sample-routines.txt");
        Assert.Equal(3, samples.Length);
        Assert.True(File.Exists(RoutineTestSupport.EvidencePath("sample-routines.txt")));
    }

    /// <summary>The values that occur more than once, sorted, as the Swift tests' <c>seen.filter { $0.value > 1 }.keys.sorted()</c>.</summary>
    private static List<string> Repeated(IEnumerable<string> values) =>
        values.GroupBy(value => value, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
}
