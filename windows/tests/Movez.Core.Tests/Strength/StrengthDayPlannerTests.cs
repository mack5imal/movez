using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Strength;

namespace Movez.Core.Tests.Strength;

/// <summary>
/// The strength day plan: which letter a day is, strength versus end-range, and each break's set
/// order, all read back from history (S22, S6).
/// </summary>
public sealed class StrengthDayPlannerTests
{
    private readonly StrengthDayPlanner planner = new();
    private List<BreakRecord> records = [];

    /// <summary>
    /// The focus and kit every <see cref="Serve"/> plans with; no focus and bodyweight only unless a
    /// test changes them.
    /// </summary>
    private StrengthFocus focus = StrengthFocus.None;
    private IReadOnlySet<StrengthEquipment> equipment = new HashSet<StrengthEquipment>();

    private static readonly StrengthSetSlot Squat = StrengthSetSlot.Pattern(StrengthBucket.Sqt);
    private static readonly StrengthSetSlot Push = StrengthSetSlot.Pattern(StrengthBucket.Psh);
    private static readonly StrengthSetSlot Hinge = StrengthSetSlot.Pattern(StrengthBucket.Hng);
    private static readonly StrengthSetSlot Pull = StrengthSetSlot.Pattern(StrengthBucket.Pul);
    private static readonly StrengthSetSlot Core = StrengthSetSlot.Core;

    private static readonly ValueList<StrengthSetSlot> TricepsBreak = new[]
    {
        StrengthSetSlot.Arm(StrengthBucket.Tri), StrengthSetSlot.Arm(StrengthBucket.Tri), StrengthSetSlot.ArmAlternate(StrengthBucket.Tri),
    };

    private static readonly ValueList<StrengthSetSlot> BicepsBreak = new[]
    {
        StrengthSetSlot.Arm(StrengthBucket.Bic), StrengthSetSlot.Arm(StrengthBucket.Bic), StrengthSetSlot.ArmAlternate(StrengthBucket.Bic),
    };

    private static ValueList<StrengthSetSlot> Order(params StrengthSetSlot[] slots) => slots;

    private static DateTimeOffset Day(int offset) => StrengthTestSupport.Day(offset);

    /// <summary>
    /// Asks for the next break, then records it as served with <paramref name="outcome"/>, the way
    /// the coordinator will. Each break lands an hour after the one before.
    /// </summary>
    private NextFullBreak Serve(int dayOffset, int perDay, BreakResult outcome = BreakResult.Done)
    {
        var at = Day(dayOffset).AddSeconds(records.Count(record => SameDay(record.At, Day(dayOffset))) * 3600.0);
        var plan = Next(perDay, at);
        var kind = plan is NextFullBreak.Strength strength ? strength.Letter.BreakKind() : BreakKind.EndRange;
        records.Add(Record(at, kind, outcome));
        return plan;
    }

    private NextFullBreak Next(int perDay, DateTimeOffset today) =>
        planner.Next(records, perDay, focus, StrengthDayPlanner.ArmBreakPossible(equipment), today);

    private List<NextFullBreak> ServeDay(int dayOffset, int perDay, int breaks) =>
        Enumerable.Range(0, breaks).Select(_ => Serve(dayOffset, perDay)).ToList();

    private static BreakRecord Record(DateTimeOffset at, BreakKind? kind, BreakResult outcome = BreakResult.Done) =>
        StrengthTestSupport.Record(at, kind, outcome, blocks: 5);

    private static bool SameDay(DateTimeOffset left, DateTimeOffset right) => DayKey.Key(left) == DayKey.Key(right);

    private static StrengthDayLetter? Letter(NextFullBreak plan) =>
        plan is NextFullBreak.Strength strength ? strength.Letter : null;

    private static List<StrengthDayLetter> Letters(IEnumerable<NextFullBreak> plans) =>
        plans.Select(Letter).OfType<StrengthDayLetter>().ToList();

    private static List<ValueList<StrengthSetSlot>> Orders(IEnumerable<NextFullBreak> plans) =>
        plans.OfType<NextFullBreak.Strength>().Select(strength => strength.SetOrder).ToList();

    private static NextFullBreak.Strength Strength(StrengthDayLetter letter, int index, int of, params StrengthSetSlot[] order) =>
        new NextFullBreak.Strength(letter, index, of, order);

    // Strength versus end-range

    [Fact]
    public void testAFiveBreakDayAtThreeIsThreeStrengthThenEndRangeWithTheAgreedOrders()
    {
        var plans = ServeDay(0, perDay: 3, breaks: 5);

        Assert.Equal(new NextFullBreak[]
        {
            Strength(StrengthDayLetter.DayA, 1, 3, Squat, Push, Core),
            Strength(StrengthDayLetter.DayA, 2, 3, Squat, Push, Squat),
            Strength(StrengthDayLetter.DayA, 3, 3, Push, Squat, Push),
            NextFullBreak.EndRangeBreak,
            NextFullBreak.EndRangeBreak,
        }, plans);
    }

    [Fact]
    public void testOneStrengthBreakADayIsFollowedByEndRange()
    {
        var plans = ServeDay(0, perDay: 1, breaks: 5);
        Assert.Equal([StrengthDayLetter.DayA], Letters(plans.Take(1)));
        Assert.Equal(Enumerable.Repeat(NextFullBreak.EndRangeBreak, 4), plans.Skip(1));
        Assert.Equal([Order(Squat, Push, Core)], Orders(plans));
    }

    [Fact]
    public void testFourStrengthBreaksADayComeBeforeEndRangeTheFourthAnArmBreak()
    {
        var plans = ServeDay(0, perDay: 4, breaks: 5);
        Assert.Equal(4, Letters(plans.Take(4)).Count);
        Assert.Equal(NextFullBreak.EndRangeBreak, plans[^1]);
        Assert.Equal(
            [Order(Squat, Push, Core), Order(Squat, Push, Squat), Order(Push, Squat, Push), TricepsBreak],
            Orders(plans));
    }

    // Arm break

    [Fact]
    public void testAtFourADayTheFourthBreakIsTricepsOnAnADayAndBicepsOnABDay()
    {
        var monday = ServeDay(0, perDay: 4, breaks: 4);
        var tuesday = ServeDay(1, perDay: 4, breaks: 4);
        Assert.Equal(TricepsBreak, Orders(monday)[3]);
        Assert.Equal(
            [Order(Hinge, Pull, Core), Order(Hinge, Pull, Hinge), Order(Pull, Hinge, Pull), BicepsBreak],
            Orders(tuesday));
        Assert.Equal(Enumerable.Repeat(StrengthDayLetter.DayB, 4), Letters(tuesday)); // an arm break keeps the day's letter
        Assert.Equal(
            Enumerable.Repeat(BreakKind.StrengthA, 4).Concat(Enumerable.Repeat(BreakKind.StrengthB, 4)),
            records.Select(record => record.BreakKind));
    }

    [Fact]
    public void testMoreArmsMovesTheArmBreakToTheThirdAndTheFourthIsTheThirdWithoutIt()
    {
        focus = StrengthFocus.MoreArms;
        var atThree = ServeDay(0, perDay: 3, breaks: 3);
        Assert.Equal([Order(Squat, Push, Core), Order(Squat, Push, Squat), TricepsBreak], Orders(atThree));

        records = [];
        var atFour = ServeDay(0, perDay: 4, breaks: 4);
        Assert.Equal(
            [Order(Squat, Push, Core), Order(Squat, Push, Squat), TricepsBreak, Order(Push, Squat, Push)],
            Orders(atFour));

        records = [];
        focus = StrengthFocus.None;
        var withoutFocus = ServeDay(0, perDay: 3, breaks: 3);
        Assert.Equal(Orders(atFour)[3], Orders(withoutFocus)[2]); // the arm break steps over the pattern breaks
    }

    [Fact]
    public void testOneOrTwoBreaksADayNeverGetAnArmBreak()
    {
        foreach (var each in new[] { StrengthFocus.None, StrengthFocus.MoreArms })
        {
            for (var perDay = 1; perDay <= 2; perDay++)
            {
                records = [];
                focus = each;
                var plans = ServeDay(0, perDay, perDay);
                Assert.False(Orders(plans).SelectMany(order => order).Any(slot => slot.IsArm), $"{perDay} a day, {each}");
            }
        }
    }

    [Fact]
    public void testAKettlebellOnlyUserGetsNoArmBreak()
    {
        Assert.False(StrengthDayPlanner.ArmBreakPossible(new HashSet<StrengthEquipment> { StrengthEquipment.Kettlebell }));
        Assert.True(StrengthDayPlanner.ArmBreakPossible(new HashSet<StrengthEquipment>()));
        Assert.True(StrengthDayPlanner.ArmBreakPossible(new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells }));
        Assert.True(StrengthDayPlanner.ArmBreakPossible(
            new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell }));

        equipment = new HashSet<StrengthEquipment> { StrengthEquipment.Kettlebell };
        Assert.Equal(Order(Squat, Push, Squat), Orders(ServeDay(0, perDay: 4, breaks: 4))[3]);
        records = [];
        focus = StrengthFocus.MoreArms;
        Assert.Equal(Order(Push, Squat, Push), Orders(ServeDay(0, perDay: 3, breaks: 3))[2]);
    }

    /// <summary>
    /// The arm break counts toward neither pattern and leads with neither, so the next A day's tie
    /// goes the way it would have after a three-break day.
    /// </summary>
    [Fact]
    public void testTheArmBreakLeavesTheLeadAcrossDaysAlone()
    {
        var replay = StrengthDayPlanner.Replay(StrengthDayLetter.DayA, 4, null, 3);
        Assert.Equal(StrengthBucket.Psh, replay.LastLead);
        Assert.Equal(StrengthDayPlanner.Replay(StrengthDayLetter.DayA, 3, null).LastLead, replay.LastLead);

        ServeDay(0, perDay: 4, breaks: 4);
        ServeDay(1, perDay: 4, breaks: 4);
        var wednesday = ServeDay(2, perDay: 4, breaks: 2);
        Assert.Equal([Order(Squat, Push, Core), Order(Squat, Push, Squat)], Orders(wednesday));
    }

    /// <summary>
    /// An earlier day's arm break is found from where it falls, not from today's breaks a day: a day
    /// that reached the fourth break had it there, however many breaks today has.
    /// </summary>
    [Fact]
    public void testAnEarlierDaysArmBreakIsSteppedOverWhateverTodaysBreaksADay()
    {
        ServeDay(0, perDay: 4, breaks: 4);
        ServeDay(1, perDay: 4, breaks: 4);
        var wednesday = ServeDay(2, perDay: 3, breaks: 2);
        Assert.Equal(Order(Squat, Push, Squat), Orders(wednesday)[1]); // Monday's last lead was push, at its third break
    }

    [Fact]
    public void testASkippedOrSnoozedFirstBreakLeavesTheNextOneTheFirstBreak()
    {
        foreach (var outcome in new[] { BreakResult.Skipped, BreakResult.Snoozed })
        {
            records = [];
            Serve(0, perDay: 3, outcome);
            var next = Serve(0, perDay: 3);
            Assert.Equal(Strength(StrengthDayLetter.DayA, 1, 3, Squat, Push, Core), next);
        }
    }

    [Fact]
    public void testAnAbsenceOrAMovementBreakDoesNotCountTowardTheDaysStrengthBreaks()
    {
        records =
        [
            Record(Day(0), BreakKind.StrengthA, BreakResult.AwayReset),
            Record(Day(0).AddSeconds(600), null),
            Record(Day(0).AddSeconds(1200), BreakKind.Movement),
        ];
        var plan = Next(perDay: 1, today: Day(0).AddSeconds(1800));
        Assert.Equal(Strength(StrengthDayLetter.DayA, 1, 1, Squat, Push, Core), plan);
    }

    // Day letter

    [Fact]
    public void testTheFirstEverStrengthDayIsA()
    {
        Assert.Equal(StrengthDayLetter.DayA, planner.Letter([], Day(0)));
        var plan = Next(perDay: 3, today: Day(0));
        Assert.Equal(StrengthDayLetter.DayA, Letter(plan));
    }

    [Fact]
    public void testTheDayAfterAnADayIsBAndTheDayAfterThatIsA()
    {
        ServeDay(0, perDay: 3, breaks: 4);
        var monday = ServeDay(1, perDay: 3, breaks: 3);
        Assert.Equal([StrengthDayLetter.DayB, StrengthDayLetter.DayB, StrengthDayLetter.DayB], Letters(monday));
        Assert.Equal(Order(Hinge, Pull, Core), Orders(monday)[0]);
        Assert.Equal(StrengthDayLetter.DayA, Letter(Serve(2, perDay: 3)));
    }

    [Fact]
    public void testAMovementOnlyDayBetweenKeepsTheNextStrengthDayB()
    {
        ServeDay(0, perDay: 3, breaks: 3);
        for (var hour = 0; hour < 5; hour++)
        {
            records.Add(Record(Day(1).AddSeconds(hour * 3600.0), BreakKind.Movement));
        }
        records.Add(Record(Day(2), null));

        Assert.Equal(StrengthDayLetter.DayB, planner.Letter(records, Day(3)));
        Assert.Equal(StrengthDayLetter.DayB, Letter(Serve(3, perDay: 3)));
    }

    [Fact]
    public void testADayOfOnlySkippedStrengthBreaksIsNotAStrengthDay()
    {
        ServeDay(0, perDay: 3, breaks: 3);
        Serve(1, perDay: 3, BreakResult.Skipped);
        Serve(1, perDay: 3, BreakResult.Snoozed);
        Assert.Equal(StrengthDayLetter.DayB, planner.Letter(records, Day(2))); // Tuesday had no completed strength break
    }

    [Fact]
    public void testTheLetterIsFixedOnceTheDaysFirstStrengthBreakCompletes()
    {
        ServeDay(0, perDay: 3, breaks: 2);
        // A record written as B later the same day, which the planner never produces, cannot
        // change a day already fixed as A.
        records.Add(Record(Day(0).AddSeconds(9000), BreakKind.StrengthB));
        Assert.Equal(StrengthDayLetter.DayA, planner.Letter(records, Day(0).AddSeconds(10000)));
    }

    // Lead pattern

    [Fact]
    public void testATieGoesToThePatternThatLedLessRecentlyToday()
    {
        // Fourth pattern break of a day whose arm break is out of reach (kettlebell only): squat
        // led the second, push the third, both stand at four sets, so squat, which led less
        // recently, leads again.
        equipment = new HashSet<StrengthEquipment> { StrengthEquipment.Kettlebell };
        var plans = ServeDay(0, perDay: 4, breaks: 4);
        Assert.Equal(Order(Squat, Push, Squat), Orders(plans)[3]);
    }

    [Fact]
    public void testATieWithNoLeadTodayGoesToThePatternThatDidNotLeadLastOnTheLastDayWithThisLetter()
    {
        // Monday's A day ends with squat leading. Wednesday's second break is a tie with no lead
        // yet today, so push, which led less recently on Monday, leads.
        equipment = new HashSet<StrengthEquipment> { StrengthEquipment.Kettlebell };
        ServeDay(0, perDay: 4, breaks: 4);
        ServeDay(1, perDay: 4, breaks: 4);
        var wednesday = ServeDay(2, perDay: 4, breaks: 2);
        Assert.Equal([StrengthDayLetter.DayA, StrengthDayLetter.DayA], Letters(wednesday));
        Assert.Equal([Order(Squat, Push, Core), Order(Push, Squat, Push)], Orders(wednesday));
    }

    [Fact]
    public void testTheLeadRotatesAcrossDaysWithTheSameLetterAtThreeADay()
    {
        // At three a day an A day's last lead is push, so the next A day's second break leads with
        // squat again: the three-a-day pattern repeats exactly.
        var monday = ServeDay(0, perDay: 3, breaks: 3);
        ServeDay(1, perDay: 3, breaks: 3);
        var wednesday = ServeDay(2, perDay: 3, breaks: 3);
        Assert.Equal(Orders(monday), Orders(wednesday));
    }

    [Fact]
    public void testTheReplayFallsBackToTheFirstPatternWithNoHistory()
    {
        var replay = StrengthDayPlanner.Replay(StrengthDayLetter.DayB, 3, null);
        Assert.Equal([Order(Hinge, Pull, Core), Order(Hinge, Pull, Hinge), Order(Pull, Hinge, Pull)], replay.Orders);
        Assert.Equal(StrengthBucket.Pul, replay.LastLead);
    }
}
