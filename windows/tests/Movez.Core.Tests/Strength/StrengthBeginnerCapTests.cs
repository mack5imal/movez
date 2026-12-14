using Movez.Core.Library;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Rule = Movez.Core.Strength.StrengthRelaxationRule;
using Slot = Movez.Core.Strength.StrengthRelaxationSlot;

namespace Movez.Core.Tests.Strength;

/// <summary>
/// What the strength builder does where a pool runs short: the default Beginner cap is kept, and a
/// rule that has to give is recorded on the break and kept part by part (DECISIONS 58, 71, 82).
/// </summary>
public sealed class StrengthBeginnerCapTests
{
    private static StrengthLibrary Library => StrengthTestSupport.Library;

    private static StrengthBreakBuilder Builder => new(Library);

    /// <summary>
    /// With the one shaped hinge served, the warm-up shape is let go, but the parts of it are still
    /// kept where the pool allows: a difficulty-1, two-sided hinge, never one that is also
    /// difficulty 2 or per-side (DECISIONS 58, LIB-12).
    /// </summary>
    [Fact]
    public void testALetGoWarmUpShapeIsStillKeptPartByPart()
    {
        var shaped = Library.MovementsIn(StrengthBucket.Hng).Where(StrengthBreakBuilder.IsWarmUpShaped).ToList();
        Assert.Equal(["HNG-07"], shaped.Select(movement => movement.Id));
        var order = StrengthTestSupport.Plans.FirstOrDefault(plan => plan.Letter == StrengthDayLetter.DayB).Order
            ?? new ValueList<StrengthSetSlot>([]);
        Assert.Equal(StrengthSetSlot.Pattern(StrengthBucket.Hng), order[0]);
        var warmUps = new HashSet<string>();
        for (var seed = 0; seed < 200; seed++)
        {
            var context = new StrengthContext
            {
                DifficultyCap = 3,
                UnlockedBuckets = new HashSet<StrengthBucket>(StrengthBucketExtensions.AllCases),
                UsedStrengthIdsToday = new HashSet<string> { "HNG-07" },
                Seed = (ulong)seed,
            };
            var warmUp = Builder.Build(StrengthDayLetter.DayB, order, context).WarmUp.Movement;
            Assert.True(warmUp.Difficulty == 1, warmUp.Id);
            Assert.False(warmUp.PerSide, warmUp.Id);
            warmUps.Add(warmUp.Id);
        }
        Assert.Equal(new HashSet<string> { "HNG-01", "HNG-15", "HNG-16" }, warmUps);
    }

    /// <summary>
    /// At the default Beginner cap no squat or lunge is vigorous, so with kit the vigorous rule is
    /// let go for those sets and the cap is kept: a light bodyweight squat, never a loaded one above
    /// the cap (DECISIONS 71, LIB-2).
    /// </summary>
    [Fact]
    public void testWithKitAtTheBeginnerCapTheCapWinsOverTheVigorousRule()
    {
        Assert.Equal(1, SettingsStore.StrengthDifficultyDefault);
        var order = StrengthTestSupport.Plans[0].Order;
        Assert.Equal(StrengthSetSlot.Pattern(StrengthBucket.Sqt), order[0]);
        for (var seed = 0; seed < 100; seed++)
        {
            var context = new StrengthContext
            {
                Equipment = new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells },
                Seed = (ulong)seed,
            };
            var built = Builder.Build(StrengthDayLetter.DayA, order, context);
            var ids = StrengthTestSupport.Show(built.MovementIds);
            Assert.True(built.Sets.All(set => set.Movement.Difficulty <= 1), ids);
            Assert.False(built.Relaxed.Any(relaxation => relaxation.Rule == Rule.Difficulty), ids);
            var squat = built.Sets[0].Movement;
            Assert.False(squat.Vigorous, $"{squat.Id}: no vigorous squat is difficulty 1");
            Assert.Contains(new StrengthRelaxation(Slot.Set(1), Rule.Vigorous), built.Relaxed);
        }
    }

    /// <summary>
    /// The Beginner bodyweight triceps bucket has one difficulty-1 move, so an arm break repeats it
    /// for the third set rather than serving a move above the cap (DECISIONS 82, TST-3).
    /// </summary>
    [Fact]
    public void testAOneMoveArmBucketRepeatsItsMoveBeforeTheCapIsLetGo()
    {
        var beginnerTriceps = Library.MovementsIn(StrengthBucket.Tri).Where(movement => movement.IsBodyweight && movement.Difficulty == 1);
        Assert.Equal(["TRI-05"], beginnerTriceps.Select(movement => movement.Id));
        for (var seed = 0; seed < 50; seed++)
        {
            var context = new StrengthContext { Seed = (ulong)seed };
            var built = Builder.Build(StrengthDayLetter.DayA, StrengthTestSupport.ArmOrder(StrengthDayLetter.DayA), context);
            Assert.Equal(["TRI-05", "TRI-05", "TRI-05"], built.Sets.Select(set => set.Movement.Id));
            Assert.Equal([Rule.ArmAlternate], built.Relaxed.Where(relaxation => relaxation.Slot == Slot.Set(3)).Select(relaxation => relaxation.Rule));
        }
        // With a second move inside the cap, the third set is still a different one.
        for (var seed = 0; seed < 50; seed++)
        {
            var context = StrengthTestSupport.EverythingContext((ulong)seed);
            context.DifficultyCap = 2;
            var built = Builder.Build(StrengthDayLetter.DayA, StrengthTestSupport.ArmOrder(StrengthDayLetter.DayA), context);
            Assert.NotEqual(built.Sets[0].Movement.Id, built.Sets[2].Movement.Id);
            Assert.DoesNotContain(built.Relaxed, relaxation => relaxation.Rule == Rule.ArmAlternate);
        }
    }

    /// <summary>
    /// With kit, an arm break whose only different move left is a light bodyweight one repeats its
    /// loaded move instead: repeating a vigorous move does more good than serving a light one
    /// (DECISIONS 71, 82). A Beginner with dumbbells who has excluded the kickback has the overhead
    /// extension and the light press-down left in the triceps bucket.
    /// </summary>
    [Fact]
    public void testWithKitAnArmBreakRepeatsItsLoadedMoveRatherThanServingALightOne()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var context = new StrengthContext
            {
                Equipment = new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells },
                Excluded = new HashSet<string> { "TRI-04" },
                Seed = (ulong)seed,
            };
            var built = Builder.Build(StrengthDayLetter.DayA, StrengthTestSupport.ArmOrder(StrengthDayLetter.DayA), context);
            Assert.Equal(["TRI-01", "TRI-01", "TRI-01"], built.Sets.Select(set => set.Movement.Id));
            Assert.Equal([Rule.ArmAlternate], built.Relaxed.Where(relaxation => relaxation.Slot == Slot.Set(3)).Select(relaxation => relaxation.Rule));
        }
    }
}
