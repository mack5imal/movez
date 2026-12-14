using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Rule = Movez.Core.Strength.StrengthRelaxationRule;
using Slot = Movez.Core.Strength.StrengthRelaxationSlot;

namespace Movez.Core.Tests.Strength;

public sealed class StrengthBreakBuilderTests
{
    private static StrengthLibrary Library => StrengthTestSupport.Library;

    private static StrengthBreakBuilder Builder => new(Library);

    private static StrengthBreak Build(
        ulong seed,
        StrengthDayLetter letter = StrengthDayLetter.DayA,
        IReadOnlyList<StrengthSetSlot>? order = null,
        Action<StrengthContext>? configure = null)
    {
        var context = StrengthTestSupport.EverythingContext(seed);
        configure?.Invoke(context);
        var setOrder = order ?? StrengthDayPlanner.Replay(letter, 1, null).Orders[0];
        return Builder.Build(letter, setOrder, context);
    }

    /// <summary>Every plan the planner can produce, built across a spread of seeds.</summary>
    private static List<StrengthBreak> EveryPlan(int seeds = 60, Action<StrengthContext>? configure = null) =>
        StrengthTestSupport.Plans.SelectMany(plan => Enumerable.Range(0, seeds).Select(seed =>
            Build(unchecked((ulong)seed * 7_919 + 3), plan.Letter, plan.Order, configure))).ToList();

    private static bool IsArmBreak(StrengthBreak strengthBreak) =>
        strengthBreak.Sets.All(set => set.Movement.Bucket == strengthBreak.Letter.ArmBucket());

    private static List<StrengthMovement> WorkingMoves(StrengthBreak strengthBreak)
    {
        var seen = new HashSet<string>();
        return strengthBreak.Sets.Select(set => set.Movement).Where(movement => seen.Add(movement.Id)).ToList();
    }

    private static HashSet<StrengthEquipment> Kit(params StrengthEquipment[] items) => [.. items];

    private static string Ids(StrengthBreak strengthBreak) => StrengthTestSupport.Show(strengthBreak.MovementIds);

    // Patterns and order

    [Fact]
    public void testTheADayFirstBreakIsSquatPushCore()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var strengthBreak = Build((ulong)seed, StrengthDayLetter.DayA);
            Assert.Equal([StrengthBucket.Sqt, StrengthBucket.Psh, StrengthBucket.Cor], strengthBreak.Sets.Select(set => set.Movement.Bucket));
            Assert.Equal([1, 2, 3], strengthBreak.Sets.Select(set => set.SetNumber));
            Assert.Equal(StrengthDayLetter.DayA, strengthBreak.Letter);
        }
    }

    [Fact]
    public void testTheBDayFirstBreakIsHingePullCore()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            Assert.Equal(
                [StrengthBucket.Hng, StrengthBucket.Pul, StrengthBucket.Cor],
                Build((ulong)seed, StrengthDayLetter.DayB).Sets.Select(set => set.Movement.Bucket));
        }
    }

    /// <summary>Later breaks follow the planner's order, and the pattern done twice is one move done twice.</summary>
    [Fact]
    public void testLaterBreaksFollowThePlannersOrderAndRepeatTheLeadMove()
    {
        foreach (var letter in StrengthDayLetterExtensions.AllCases)
        {
            var orders = StrengthDayPlanner.Replay(letter, 4, null).Orders;
            foreach (var order in orders.Skip(1))
            {
                for (var seed = 0; seed < 80; seed++)
                {
                    var strengthBreak = Build(unchecked((ulong)seed * 31 + 1), letter, order);
                    Assert.Equal(order.Select(StrengthBreakBuilder.BucketFor), strengthBreak.Sets.Select(set => set.Movement.Bucket));
                    Assert.Equal(strengthBreak.Sets[0].Movement.Id, strengthBreak.Sets[2].Movement.Id);
                    Assert.NotEqual(strengthBreak.Sets[0].Movement.Id, strengthBreak.Sets[1].Movement.Id);
                }
            }
        }
    }

    // Arm break

    /// <summary>Two sets of one arm move and a third of a different one, all from the day's arm bucket.</summary>
    [Fact]
    public void testTheArmBreakIsOneArmMoveTwiceThenADifferentOne()
    {
        foreach (var letter in StrengthDayLetterExtensions.AllCases)
        {
            var order = StrengthTestSupport.ArmOrder(letter);
            Assert.Equal(
                [StrengthSetSlot.Arm(letter.ArmBucket()), StrengthSetSlot.Arm(letter.ArmBucket()), StrengthSetSlot.ArmAlternate(letter.ArmBucket())],
                order);
            foreach (var kit in new[] { Kit(), Kit(StrengthEquipment.Dumbbells), Kit(StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell) })
            {
                for (var seed = 0; seed < 80; seed++)
                {
                    var strengthBreak = Build(unchecked((ulong)seed * 13 + 5), letter, order, context => context.Equipment = kit);
                    var sets = strengthBreak.Sets.Select(set => set.Movement).ToList();
                    Assert.Equal(Enumerable.Repeat(letter.ArmBucket(), 3), sets.Select(movement => movement.Bucket));
                    Assert.Equal(sets[0].Id, sets[1].Id);
                    Assert.True(sets[0].Id != sets[2].Id, $"{letter} {string.Join("+", kit)}: {StrengthTestSupport.Show(sets.Select(movement => movement.Id))}");
                    Assert.False(strengthBreak.Relaxed.Any(relaxation => relaxation.Rule == Rule.Vigorous), StrengthTestSupport.Show(sets.Select(movement => movement.Id)));
                }
            }
        }
        Assert.Equal(StrengthBucket.Tri, StrengthDayLetter.DayA.ArmBucket());
        Assert.Equal(StrengthBucket.Bic, StrengthDayLetter.DayB.ArmBucket());
    }

    /// <summary>A bodyweight-only user still has two different biceps moves for a pull day's arm break.</summary>
    [Fact]
    public void testABodyweightOnlyArmBreakHasTwoDifferentBicepsMoves()
    {
        var seen = new HashSet<string>();
        for (var seed = 0; seed < 80; seed++)
        {
            var strengthBreak = Build((ulong)seed, StrengthDayLetter.DayB, StrengthTestSupport.ArmOrder(StrengthDayLetter.DayB),
                context => context.Equipment = Kit());
            var ids = strengthBreak.Sets.Select(set => set.Movement.Id).ToList();
            Assert.True(ids.Distinct().Count() == 2, StrengthTestSupport.Show(ids));
            Assert.True(strengthBreak.Sets.All(set => set.Movement.IsBodyweight), StrengthTestSupport.Show(ids));
            Assert.Empty(strengthBreak.Relaxed);
            seen.UnionWith(ids);
        }
        Assert.Equal(new HashSet<string> { "BIC-03", "BIC-06" }, seen);
    }

    [Fact]
    public void testTheArmBreaksWarmUpIsFromThePushOrPullPatternAndItsCoolDownFromTheArmRegions()
    {
        foreach (var letter in StrengthDayLetterExtensions.AllCases)
        {
            for (var seed = 0; seed < 80; seed++)
            {
                var strengthBreak = Build((ulong)seed, letter, StrengthTestSupport.ArmOrder(letter));
                Assert.Equal(letter == StrengthDayLetter.DayA ? StrengthBucket.Psh : StrengthBucket.Pul, strengthBreak.WarmUp.Movement.Bucket);
                Assert.True(StrengthBreakBuilder.IsWarmUpShaped(strengthBreak.WarmUp.Movement), strengthBreak.WarmUp.Movement.Id);
                Assert.True(
                    StrengthBreakBuilder.ArmCoolDownRegions.Overlaps(strengthBreak.CoolDown.Movement.Regions),
                    $"{strengthBreak.CoolDown.Movement.Id} stretches none of the arm break's regions");
                Assert.DoesNotContain(strengthBreak.Relaxed, relaxation => relaxation.Slot == Slot.CoolDown || relaxation.Slot == Slot.WarmUp);
            }
        }
        Assert.True(StrengthBreakBuilder.ArmCoolDownRegions.SetEquals([Region.Shoulder, Region.Chest, Region.Arm, Region.WristForearm]));
    }

    // Vigorous sets

    /// <summary>With any kit, no working set is a light bodyweight move; the warm-ups still are.</summary>
    [Fact]
    public void testWithKitEveryWorkingSetIsVigorous()
    {
        var lightWarmUps = 0;
        foreach (var kit in new[] { Kit(StrengthEquipment.Dumbbells), Kit(StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell), Kit(StrengthEquipment.Kettlebell) })
        {
            foreach (var strengthBreak in EveryPlan(configure: context => context.Equipment = kit))
            {
                // A kettlebell-only user never gets an arm break, whose buckets have no kettlebell
                // move; the planner keeps them on pattern breaks.
                if (kit.SetEquals([StrengthEquipment.Kettlebell]) && IsArmBreak(strengthBreak))
                {
                    continue;
                }
                Assert.False(strengthBreak.Relaxed.Any(relaxation => relaxation.Rule == Rule.Vigorous), $"{string.Join("+", kit)}: {Ids(strengthBreak)}");
                foreach (var set in strengthBreak.Sets)
                {
                    Assert.True(set.Movement.Vigorous, $"{string.Join("+", kit)}: {set.Movement.Id} is a light working set");
                }
                if (!strengthBreak.WarmUp.Movement.Vigorous)
                {
                    lightWarmUps += 1;
                }
            }
        }
        Assert.True(lightWarmUps > 0, "light bodyweight moves are still warm-ups");
    }

    [Fact]
    public void testBodyweightOnlyUsersStillDrawLightMovesForWorkingSets()
    {
        var breaks = EveryPlan(configure: context => context.Equipment = Kit());
        Assert.Contains(breaks, strengthBreak => strengthBreak.Sets.Any(set => !set.Movement.Vigorous));
        Assert.DoesNotContain(breaks, strengthBreak => strengthBreak.Relaxed.Any(relaxation => relaxation.Rule == Rule.Vigorous));
    }

    /// <summary>With only light moves left in a pattern, the rule is let go of and the break says so.</summary>
    [Fact]
    public void testTheVigorousRuleIsLetGoOfWhenNothingVigorousIsLeft()
    {
        var vigorousTriceps = new HashSet<string>(Library.MovementsIn(StrengthBucket.Tri).Where(movement => movement.Vigorous).Select(movement => movement.Id));
        var strengthBreak = Build(3, StrengthDayLetter.DayA, StrengthTestSupport.ArmOrder(StrengthDayLetter.DayA), context =>
        {
            context.Equipment = Kit(StrengthEquipment.Dumbbells);
            context.Excluded = vigorousTriceps;
            context.UsedStrengthIdsToday = vigorousTriceps;
        });
        Assert.Contains(strengthBreak.Relaxed, relaxation => relaxation.Rule == Rule.Vigorous && relaxation.Slot == Slot.Set(1));
        Assert.False(strengthBreak.Relaxed.Any(relaxation => relaxation.Rule == Rule.Excluded), "light moves come before excluded ones");
        Assert.True(strengthBreak.Sets.All(set => !set.Movement.Vigorous));
    }

    // Warm-up and cool-down

    [Fact]
    public void testTheWarmUpIsABodyweightStandingEasyTwoSidedMoveFromTheFirstPattern()
    {
        foreach (var strengthBreak in EveryPlan())
        {
            var warmUp = strengthBreak.WarmUp;
            var expected = IsArmBreak(strengthBreak) ? strengthBreak.Letter.ArmWarmUpPattern() : strengthBreak.Sets[0].Movement.Bucket;
            Assert.Equal(expected, warmUp.Movement.Bucket);
            Assert.True(warmUp.Movement.IsBodyweight, $"{warmUp.Movement.Id} needs kit");
            Assert.False(warmUp.Movement.OnFloor, $"{warmUp.Movement.Id} is on the floor");
            Assert.Equal(1, warmUp.Movement.Difficulty);
            Assert.False(warmUp.Movement.PerSide, $"{warmUp.Movement.Id} is per-side");
            Assert.Equal(30, warmUp.Seconds);
            Assert.DoesNotContain(warmUp.Movement.Id, strengthBreak.Sets.Select(set => set.Movement.Id));
        }
    }

    [Fact]
    public void testTheCoolDownIsAnEndMoveStretchingARegionTheSetsWorked()
    {
        foreach (var strengthBreak in EveryPlan())
        {
            var coolDown = strengthBreak.CoolDown;
            Assert.Equal(StrengthBucket.End, coolDown.Movement.Bucket);
            var worked = IsArmBreak(strengthBreak) ? StrengthBreakBuilder.ArmCoolDownRegions : strengthBreak.WorkedRegions;
            Assert.True(worked.Overlaps(coolDown.Movement.Regions), $"{coolDown.Movement.Id} stretches nothing the sets worked");
            Assert.Equal(30, coolDown.Seconds);
            Assert.Equal(coolDown.PerSide ? 15 : 30, coolDown.SecondsPerSide);
        }
    }

    // Per-break limits and kit

    [Fact]
    public void testAtMostOnePerSideOneFloorAndOneGripWorkingMove()
    {
        foreach (var strengthBreak in EveryPlan())
        {
            var moves = WorkingMoves(strengthBreak);
            var ids = StrengthTestSupport.Show(strengthBreak.Sets.Select(set => set.Movement.Id));
            Assert.True(moves.Count(movement => movement.PerSide) <= 1, $"per-side: {ids}");
            Assert.True(moves.Count(movement => movement.OnFloor) <= 1, $"floor: {ids}");
            Assert.True(moves.Count(movement => movement.GripDemand) <= 1, $"grip: {ids}");
        }
    }

    [Fact]
    public void testNoWallMoveWithTheWallOff()
    {
        var sawWall = EveryPlan().Any(strengthBreak => strengthBreak.MovementIds.Any(IsWall));
        Assert.True(sawWall, "with the wall on, a wall move should come up somewhere");

        foreach (var strengthBreak in EveryPlan(configure: context => context.SolidWallNearby = false))
        {
            Assert.False(strengthBreak.MovementIds.Any(IsWall), Ids(strengthBreak));
        }
    }

    private static bool IsWall(string id) => StrengthTestSupport.Movement(id).Settings.Contains(MovementSetting.Wall);

    [Fact]
    public void testKettlebellOnlyWhenOwnedAndListed()
    {
        foreach (var strengthBreak in EveryPlan(configure: context => context.Equipment = Kit(StrengthEquipment.Kettlebell)))
        {
            foreach (var id in strengthBreak.MovementIds)
            {
                var movement = StrengthTestSupport.Movement(id);
                Assert.True(movement.IsBodyweight || movement.Equipment.Contains(StrengthEquipment.Kettlebell), $"{id} does not list the kettlebell");
            }
        }
        foreach (var strengthBreak in EveryPlan(configure: context => context.Equipment = Kit(StrengthEquipment.Dumbbells)))
        {
            foreach (var id in strengthBreak.MovementIds)
            {
                var movement = StrengthTestSupport.Movement(id);
                Assert.True(movement.IsBodyweight || movement.Equipment.Contains(StrengthEquipment.Dumbbells), $"{id} needs a kettlebell");
            }
        }
    }

    [Fact]
    public void testNoEquipmentMeansBodyweightOnly()
    {
        foreach (var strengthBreak in EveryPlan(configure: context => context.Equipment = Kit()))
        {
            foreach (var id in strengthBreak.MovementIds)
            {
                Assert.True(StrengthTestSupport.Movement(id).IsBodyweight, $"{id} needs kit");
            }
        }
    }

    // Today, difficulty

    /// <summary>
    /// A Movement break that served the movement-library twin of a strength move rules that move out
    /// of the day's strength breaks, through <see cref="CrossModeUsage"/>.
    /// </summary>
    [Fact]
    public void testAMoveServedInAMovementBreakIsNotDrawn()
    {
        var usage = new CrossModeUsage(StrengthTestSupport.MovementLibrary, Library);
        var twins = Library.Movements.Where(movement => movement.V4Overlap?.Kind == StrengthOverlapKind.Same).ToList();
        Assert.NotEmpty(twins);
        var used = usage.UsedToday(twins.Select(movement => movement.V4Overlap!.Id), []);
        Assert.True(used.StrengthIds.IsSupersetOf(twins.Select(movement => movement.Id)));

        foreach (var strengthBreak in EveryPlan(configure: context => context.UsedStrengthIdsToday = used.StrengthIds))
        {
            Assert.False(strengthBreak.Relaxed.Any(relaxation => relaxation.Rule == Rule.ServedToday), Ids(strengthBreak));
            Assert.False(used.StrengthIds.Overlaps(strengthBreak.MovementIds), Ids(strengthBreak));
        }
    }

    /// <summary>
    /// With half of every pattern served today, nothing served comes back unless the break says it
    /// had to let that rule go.
    /// </summary>
    [Fact]
    public void testNothingServedTodayIsDrawn()
    {
        var served = new HashSet<string>(Library.Movements.Where((_, offset) => offset % 2 == 0).Select(movement => movement.Id));
        var strict = 0;
        foreach (var strengthBreak in EveryPlan(configure: context => context.UsedStrengthIdsToday = served))
        {
            var relaxedSlots = new HashSet<Slot>(strengthBreak.Relaxed.Where(relaxation => relaxation.Rule == Rule.ServedToday).Select(relaxation => relaxation.Slot));
            if (relaxedSlots.Count == 0)
            {
                strict += 1;
            }
            var slots = new[] { (Slot.WarmUp, strengthBreak.WarmUp.Movement.Id) }
                .Concat(strengthBreak.Sets.Select(set => (Slot.Set(set.SetNumber), set.Movement.Id)))
                .Append((Slot.CoolDown, strengthBreak.CoolDown.Movement.Id));
            foreach (var (slot, id) in slots)
            {
                if (relaxedSlots.Contains(slot))
                {
                    continue;
                }
                // A repeated set reuses an earlier set's move, so it is judged by that set's slot.
                var drawnAt = strengthBreak.Sets.FirstOrDefault(set => set.Movement.Id == id) is { } set ? Slot.Set(set.SetNumber) : (Slot?)null;
                if (drawnAt is { } at && at != slot && relaxedSlots.Contains(at))
                {
                    continue;
                }
                Assert.False(served.Contains(id), $"{id} in {slot} was already served today");
            }
        }
        Assert.True(strict > 0);
    }

    [Fact]
    public void testDifficultyStaysWithinTheCap()
    {
        for (var cap = 1; cap <= 2; cap++)
        {
            var each = cap;
            foreach (var strengthBreak in EveryPlan(configure: context => context.DifficultyCap = each))
            {
                foreach (var id in strengthBreak.MovementIds)
                {
                    Assert.True(StrengthTestSupport.Movement(id).Difficulty <= cap, $"{id} at cap {cap}");
                }
            }
        }
    }

    [Fact]
    public void testDifficultyThreeOnlyInUnlockedPatterns()
    {
        var sawSquatThree = false;
        foreach (var strengthBreak in EveryPlan(configure: context => context.UnlockedBuckets = new HashSet<StrengthBucket> { StrengthBucket.Sqt }))
        {
            foreach (var id in strengthBreak.MovementIds.Where(id => StrengthTestSupport.Movement(id).Difficulty == 3))
            {
                Assert.Equal(StrengthBucket.Sqt, StrengthTestSupport.Movement(id).Bucket);
                sawSquatThree = true;
            }
        }
        Assert.True(sawSquatThree, "an unlocked pattern's difficulty-3 moves should come up");

        foreach (var strengthBreak in EveryPlan(configure: context => context.UnlockedBuckets = new HashSet<StrengthBucket>()))
        {
            foreach (var id in strengthBreak.MovementIds)
            {
                Assert.True(StrengthTestSupport.Movement(id).Difficulty < 3, $"{id} is locked");
            }
        }
    }

    // Weighting

    /// <summary>
    /// Measured on the pattern breaks: the arm break's sets are arm moves under any focus, and where
    /// it falls is the planner's part of "More arms".
    /// </summary>
    [Fact]
    public void testAFocusRegionIsWeightedUp()
    {
        static double ArmShare(StrengthFocus focus)
        {
            var breaks = EveryPlan(seeds: 150, configure: context => context.Focus = focus).Where(strengthBreak => !IsArmBreak(strengthBreak));
            var moves = breaks.SelectMany(WorkingMoves).ToList();
            return (double)moves.Count(movement => movement.Regions.Contains(Region.Arm)) / moves.Count;
        }
        Assert.True(ArmShare(StrengthFocus.MoreArms) > ArmShare(StrengthFocus.None) * 1.3);
    }

    [Fact]
    public void testRecentlyServedMovesAreWeightedDown()
    {
        static double SquatShare(string id, IReadOnlyDictionary<string, double> recency)
        {
            var breaks = Enumerable.Range(0, 600).Select(seed => Build((ulong)seed, StrengthDayLetter.DayA, configure: context => context.Recency = recency)).ToList();
            return (double)breaks.Count(strengthBreak => strengthBreak.Sets[0].Movement.Id == id) / breaks.Count;
        }
        var fresh = Build(1, StrengthDayLetter.DayA).Sets[0].Movement.Id;
        Assert.True(SquatShare(fresh, new Dictionary<string, double> { [fresh] = 3 }) < SquatShare(fresh, new Dictionary<string, double>()) * 0.5);
    }

    // Planned seconds

    [Fact]
    public void testATwoSidedRepSetIsRepsTimesThreePlusTheGrace()
    {
        var set = new StrengthSet(StrengthTestSupport.Movement("PSH-04"), 1);
        Assert.Equal("12 reps", set.Dose);
        Assert.Equal(12, set.Reps);
        Assert.Equal(41, set.PlannedSeconds);
    }

    [Fact]
    public void testAPerSideRepSetCountsBothSidesAndTheSwitchCue()
    {
        var set = new StrengthSet(StrengthTestSupport.Movement("SQT-07"), 2);
        Assert.Equal("10/side", set.Dose);
        Assert.Equal(10, set.Reps);
        Assert.True(set.PerSide);
        Assert.Equal(68, set.PlannedSeconds);
    }

    [Fact]
    public void testAHoldDoseAddsTheHoldToEveryRep()
    {
        var set = new StrengthSet(StrengthTestSupport.Movement("COR-05"), 3);
        Assert.Equal("12 reps, alternating, 2 s hold", set.Dose);
        Assert.Equal(12, set.Reps);
        Assert.Equal(2, set.HoldSeconds);
        Assert.Equal((3 + 2) * 12 + 5, set.PlannedSeconds);
    }

    /// <summary>
    /// The slow multi-part moves, timed holds and seconds doses have no meter and run on the
    /// library's own length.
    /// </summary>
    [Fact]
    public void testNoMeterSetsRunOnTheirBlockSeconds()
    {
        var halfGetUp = StrengthTestSupport.Movement("COR-16");
        var set = new StrengthSet(halfGetUp, 1);
        Assert.Null(set.Reps);
        Assert.Equal(halfGetUp.BlockSeconds, set.PlannedSeconds);

        foreach (var id in new[] { "PUL-01", "HNG-17", "COR-11", "COR-14", "COR-15", "COR-16", "SQT-16", "COR-04", "PUL-04" })
        {
            var movement = StrengthTestSupport.Movement(id);
            var each = new StrengthSet(movement, 1);
            Assert.False(each.HasMeter, $"{id} ({movement.Dose}) should have no meter");
            Assert.Equal(movement.BlockSeconds, each.PlannedSeconds);
        }
    }

    /// <summary>
    /// Every other working dose is counted by the meter: the six slow moves are the only rep doses
    /// below the library's working range.
    /// </summary>
    [Fact]
    public void testEveryOtherRepDoseHasAMeter()
    {
        var slow = new HashSet<string> { "PUL-01", "HNG-17", "COR-11", "COR-14", "COR-15", "COR-16" };
        // The arm buckets' doses too, which the arm break (DECISIONS 70) serves as working sets.
        var working = new HashSet<StrengthBucket>
        {
            StrengthBucket.Sqt, StrengthBucket.Hng, StrengthBucket.Psh, StrengthBucket.Pul, StrengthBucket.Bic, StrengthBucket.Tri, StrengthBucket.Cor,
        };
        foreach (var movement in Library.Movements.Where(movement => working.Contains(movement.Bucket) && !slow.Contains(movement.Id)))
        {
            var isTimed = movement.Dose.Replace(" s hold", "", StringComparison.Ordinal).Contains(" s", StringComparison.Ordinal);
            Assert.True(new StrengthSet(movement, 1).HasMeter == !isTimed, $"{movement.Id} {movement.Dose}");
        }
    }

    [Fact]
    public void testTheWholeBreakIsTheSumOfItsPartsFromTheConstants()
    {
        foreach (var strengthBreak in EveryPlan(seeds: 10))
        {
            var sets = strengthBreak.Sets.Aggregate(0, (total, set) => total + set.PlannedSeconds);
            var expected = StrengthTiming.LeadInSeconds + StrengthTiming.WarmUpSeconds
                + StrengthTiming.LeadInSeconds + sets + 2 * StrengthTiming.RestSeconds + StrengthTiming.CoolDownSeconds;
            Assert.Equal(expected, strengthBreak.PlannedSeconds);
            Assert.Equal(expected, new PlannedBreak.Strength(strengthBreak).PlannedSeconds);
        }
        int[] constants =
        [
            StrengthTiming.RepPaceSeconds, StrengthTiming.RestSeconds, StrengthTiming.WarmUpSeconds,
            StrengthTiming.CoolDownSeconds, StrengthTiming.LeadInSeconds,
        ];
        Assert.Equal([3, 45, 30, 30, 5], constants);

        // Two 12-rep sets around a 10-a-side set: 5 + 30 + 5 + (41 + 68 + 41) + 2 × 45 + 30.
        var push = StrengthTestSupport.Movement("PSH-04");
        var fixture = new StrengthBreak(
            Guid.NewGuid(),
            StrengthDayLetter.DayA,
            new StrengthBlock(StrengthTestSupport.Movement("SQT-01"), StrengthTiming.WarmUpSeconds),
            new[]
            {
                new StrengthSet(push, 1),
                new StrengthSet(StrengthTestSupport.Movement("SQT-07"), 2),
                new StrengthSet(push, 3),
            },
            new StrengthBlock(StrengthTestSupport.Movement("END-26"), StrengthTiming.CoolDownSeconds),
            new ValueList<StrengthRelaxation>([]));
        Assert.Equal(310, fixture.PlannedSeconds);
        Assert.Equal(["SQT-01", "PSH-04", "SQT-07", "END-26"], fixture.MovementIds);
    }

    [Fact]
    public void testAPlannedBreakReportsItsKindAndIds()
    {
        var strengthBreak = Build(4, StrengthDayLetter.DayB);
        var planned = new PlannedBreak.Strength(strengthBreak);
        Assert.Equal(History.BreakKind.StrengthB, planned.Kind);
        Assert.Equal(strengthBreak.MovementIds, planned.MovementIds);
        Assert.Equal(History.BreakKind.StrengthA, new PlannedBreak.Strength(Build(4, StrengthDayLetter.DayA)).Kind);
    }

    // Determinism and fallback

    [Fact]
    public void testTheSameContextBuildsTheIdenticalBreak()
    {
        foreach (var plan in StrengthTestSupport.Plans)
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var first = Build((ulong)seed, plan.Letter, plan.Order, context => context.Focus = StrengthFocus.MoreCore);
                var second = Build((ulong)seed, plan.Letter, plan.Order, context => context.Focus = StrengthFocus.MoreCore);
                Assert.Equal(first, second);
            }
        }
        var ids = new HashSet<string>(Enumerable.Range(0, 40).Select(seed => string.Join(",", Build((ulong)seed).MovementIds)));
        Assert.True(ids.Count > 10, "different seeds should build different breaks");
    }

    /// <summary>
    /// A day that has served and excluded everything still gets a full break, and says which rules
    /// it let go of.
    /// </summary>
    [Fact]
    public void testAnExhaustedPoolStillBuildsAFullBreak()
    {
        var everything = new HashSet<string>(Library.Movements.Select(movement => movement.Id));
        foreach (var plan in StrengthTestSupport.Plans)
        {
            var strengthBreak = Build(9, plan.Letter, plan.Order, context =>
            {
                context.UsedStrengthIdsToday = everything;
                context.Excluded = everything;
                context.Equipment = Kit();
                context.DifficultyCap = 1;
            });
            Assert.Equal(3, strengthBreak.Sets.Count);
            Assert.Equal(plan.Order.Select(StrengthBreakBuilder.BucketFor), strengthBreak.Sets.Select(set => set.Movement.Bucket));
            Assert.Equal(StrengthBucket.End, strengthBreak.CoolDown.Movement.Bucket);
            var rules = new HashSet<Rule>(strengthBreak.Relaxed.Select(relaxation => relaxation.Rule));
            Assert.Contains(Rule.ServedToday, rules);
            Assert.Contains(Rule.Excluded, rules);
            Assert.Contains(strengthBreak.Relaxed, relaxation => relaxation.Slot == Slot.WarmUp);
            Assert.Contains(strengthBreak.Relaxed, relaxation => relaxation.Slot == Slot.CoolDown);
        }
    }

    /// <summary>A short pool lets the per-break limits go before anything served today comes back.</summary>
    [Fact]
    public void testTheFallbackLetsTheBreakLimitsGoFirst()
    {
        Assert.Equal(Rule.BreakLimits, StrengthBreakBuilder.WorkingLadder[0]);
        Assert.Equal([Rule.BreakLimits, Rule.ServedToday, Rule.Vigorous], StrengthBreakBuilder.WorkingLadder.Take(3)); // repeating a vigorous move comes before serving a light one
        Assert.Equal(Rule.WarmUpShape, StrengthBreakBuilder.WarmUpLadder[0]);
        Assert.Equal(Rule.CoolDownRegion, StrengthBreakBuilder.CoolDownLadder[0]);
        Assert.Equal(Rule.Anything, StrengthBreakBuilder.WorkingLadder[^1]);
    }
}
