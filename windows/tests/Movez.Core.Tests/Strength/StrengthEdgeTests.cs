using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Movez.Core.Tests.App;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Strength;

/// <summary>
/// The edges of a Strength day the polish pass checks end to end through the coordinator: a
/// bodyweight-only setup, a mode switch during the session kinds the other tests do not cover, a
/// relaunch part-way through the day, the four-strength-break day and the arm break.
/// </summary>
/// <remarks>
/// Each drives the coordinator through <see cref="CoordinatorHarness"/>, with the same Strength
/// support <see cref="StrengthCoordinatorTests"/> uses.
/// </remarks>
public sealed class StrengthEdgeTests
{
    private const double Minute = 60;

    private static CoordinatorHarness StrengthHarness(int perDay = 3, bool micro = false, Action<SettingsStore>? configure = null) =>
        StrengthCoordinatorSupport.StrengthHarness(perDay, micro, configure);

    private static BreakSession? TakeBreak(CoordinatorHarness harness) => StrengthCoordinatorSupport.TakeBreak(harness);

    private static void SwitchMode(CoordinatorHarness harness, BreakMode mode) => StrengthCoordinatorSupport.SwitchMode(harness, mode);

    private static List<BreakKind> Kinds(CoordinatorHarness harness) => StrengthCoordinatorSupport.Kinds(harness);

    // Bodyweight only

    /// <summary>
    /// The setup may be confirmed with nothing ticked and the wall off; every break that day is
    /// still built, in full, from bodyweight moves that need no wall.
    /// </summary>
    [Fact]
    public void testABodyweightOnlySetupWithTheWallOffBuildsEveryBreakOfTheDay()
    {
        var harness = StrengthHarness(perDay: 4, configure: settings =>
        {
            settings.StrengthEquipment = new HashSet<StrengthEquipment>();
            settings.StrengthSolidWallNearby = false;
        });
        var library = RoutineTestSupportLibraries.StrengthLibrary;
        for (var index = 0; index < 6; index++)
        {
            var session = TakeBreak(harness);
            Assert.True(session is not null, $"break {index + 1} was never offered");
            var ids = session.Planned.MovementIds;
            Assert.True(ids.Count > 0, $"break {index + 1} is empty");
            foreach (var id in ids)
            {
                var movement = library.Movement(id);
                Assert.NotNull(movement);
                Assert.True(movement.IsBodyweight, $"{id} needs equipment the user does not own");
                Assert.False(movement.Settings.Contains(MovementSetting.Wall), $"{id} needs a wall the user does not have");
            }
            if (session.Planned.StrengthBreak is { } strengthBreak)
            {
                Assert.Equal(3, strengthBreak.Sets.Count);
            }
            else
            {
                Assert.Equal(4, session.Planned.EndRangeBreak?.Blocks.Count);
            }
        }
        Assert.Equal<BreakKind>(
            [BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.EndRange, BreakKind.EndRange],
            Kinds(harness));
    }

    // A switch during each kind of session

    [Fact]
    public void testSwitchingDuringAnEndRangeBreakKeepsTheBreakOnScreen()
    {
        var harness = StrengthHarness(perDay: 1);
        TakeBreak(harness);
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        var session = harness.Coordinator.CurrentBreak;
        Assert.NotNull(session);
        Assert.NotNull(session.Planned.EndRangeBreak);
        harness.Clock.Advance(60);
        harness.Coordinator.NextBlock();

        SwitchMode(harness, BreakMode.Movement);
        harness.Coordinator.Tick();

        var current = harness.Coordinator.CurrentBreak;
        Assert.NotNull(current);
        Assert.Equal(session.Planned, current.Planned);
        Assert.Equal(BreakMode.Strength, current.Mode);
        harness.CompleteBreak();

        var next = TakeBreak(harness);
        Assert.NotNull(next);
        Assert.Equal(BreakMode.Movement, next.Mode);
        Assert.Equal<BreakKind>([BreakKind.StrengthA, BreakKind.EndRange, BreakKind.Movement], Kinds(harness));
    }

    [Fact]
    public void testSwitchingDuringAStrengthMicroBreakKeepsItAndTheNextOneIsMovement()
    {
        var harness = StrengthHarness(micro: true);
        Assert.True(harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute));
        var micro = harness.Coordinator.CurrentMicro;
        Assert.NotNull(micro);
        Assert.NotNull(micro.StrengthMicro);
        Assert.Equal(BreakMode.Strength, harness.Coordinator.CurrentMicroMode);

        SwitchMode(harness, BreakMode.Movement);
        Assert.True(harness.Run(state => state.IsMicroRunning(), limit: Minute));
        Assert.Equal(micro, harness.Coordinator.CurrentMicro);
        Assert.Equal(BreakMode.Strength, harness.Coordinator.CurrentMicroMode);
        harness.Clock.Advance(70);
        harness.Coordinator.MicroEnded();
        Assert.Null(harness.Coordinator.CurrentMicro);

        PlannedMicro? nextMicro = null;
        for (var attempt = 0; attempt < 4 && nextMicro is null; attempt++)
        {
            Assert.True(harness.Run(state => state.IsMicroCountIn() || state.IsHeadsUp()));
            if (harness.State.IsHeadsUp())
            {
                harness.Coordinator.StartNow();
                harness.CompleteBreak();
            }
            else
            {
                nextMicro = harness.Coordinator.CurrentMicro;
            }
        }
        Assert.NotNull(nextMicro);
        // The next micro-break is built in the new mode.
        Assert.NotNull(nextMicro.MovementMicro);
        Assert.Equal(BreakMode.Movement, harness.Coordinator.CurrentMicroMode);
    }

    // Relaunch

    /// <summary>
    /// A relaunch after two of the day's three strength breaks keeps the day's letter and count:
    /// the third break is still a strength break, and the fourth is end-range.
    /// </summary>
    [Fact]
    public void testARelaunchMidDayKeepsTheLetterAndTheCount()
    {
        var harness = StrengthHarness(perDay: 3);
        TakeBreak(harness);
        TakeBreak(harness);
        Assert.Equal(3, harness.Coordinator.MenuState.DayProgress?.BreakNumber);

        harness.Relaunch();

        var progress = harness.Coordinator.MenuState.DayProgress;
        Assert.NotNull(progress);
        Assert.Equal(StrengthDayLetter.DayA, progress.Value.DayLetter);
        Assert.Equal(3, progress.Value.BreakNumber);
        Assert.Equal(3, progress.Value.BreaksPerDay);
        var third = TakeBreak(harness);
        Assert.NotNull(third);
        Assert.Equal(BreakKind.StrengthA, third.Planned.Kind);
        // The day's strength breaks are done.
        Assert.Null(harness.Coordinator.MenuState.DayProgress?.BreakNumber);
        var fourth = TakeBreak(harness);
        Assert.NotNull(fourth);
        Assert.Equal(BreakKind.EndRange, fourth.Planned.Kind);
    }

    // Four strength breaks

    [Fact]
    public void testAFourStrengthBreakDayServesFourStrengthBreaksThenEndRange()
    {
        var harness = StrengthHarness(perDay: 4);
        var progress = new List<int?>();
        var shapes = new List<List<StrengthBucket>>();
        for (var index = 0; index < 5; index++)
        {
            progress.Add(harness.Coordinator.MenuState.DayProgress?.BreakNumber);
            var session = TakeBreak(harness);
            Assert.NotNull(session);
            if (session.Planned.StrengthBreak?.Sets is { } sets)
            {
                shapes.Add(sets.Select(set => set.Movement.Bucket).ToList());
            }
        }
        Assert.Equal<BreakKind>(
            [BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.EndRange],
            Kinds(harness));
        Assert.Equal<int?>([1, 2, 3, 4, null], progress);
        // The first break ends on core.
        Assert.Equal<StrengthBucket>([StrengthBucket.Sqt, StrengthBucket.Psh, StrengthBucket.Cor], shapes[0]);
        // The fourth is the push day's arm break.
        Assert.Equal<StrengthBucket>([StrengthBucket.Tri, StrengthBucket.Tri, StrengthBucket.Tri], shapes[^1]);
        foreach (var shape in shapes.Skip(1).SkipLast(1))
        {
            Assert.True(shape[0] == shape[^1], $"a later break repeats its lead pattern: {string.Join(", ", shape)}");
            Assert.True(shape.ToHashSet().SetEquals([StrengthBucket.Sqt, StrengthBucket.Psh]), string.Join(", ", shape));
        }
    }

    // Arm break

    /// <summary>At four a day the fourth break is the arm break, recorded like any other A-day break.</summary>
    [Fact]
    public void testAFourBreakDaysFourthBreakIsTheTricepsArmBreak()
    {
        var harness = StrengthHarness(perDay: 4);
        var sessions = new List<BreakSession>();
        for (var index = 0; index < 4; index++)
        {
            var taken = TakeBreak(harness);
            Assert.NotNull(taken);
            sessions.Add(taken);
        }
        Assert.Equal<BreakKind>(Enumerable.Repeat(BreakKind.StrengthA, 4).ToList(), Kinds(harness));

        var armSets = sessions[3].Planned.StrengthBreak?.Sets;
        Assert.NotNull(armSets);
        var sets = armSets.Select(set => set.Movement).ToList();
        Assert.Equal<StrengthBucket>([StrengthBucket.Tri, StrengthBucket.Tri, StrengthBucket.Tri], sets.Select(movement => movement.Bucket).ToList());
        Assert.Equal(sets[0].Id, sets[1].Id);
        // At the default Beginner cap with no kit TRI-05 is the triceps bucket's one move, so the
        // third set repeats it rather than serving a move above the cap, and says so (DECISIONS 82).
        Assert.Equal<string>(["TRI-05", "TRI-05", "TRI-05"], sets.Select(movement => movement.Id).ToList());
        Assert.True(sets.All(movement => movement.Difficulty <= SettingsStore.StrengthDifficultyDefault));
        var relaxed = sessions[3].Planned.StrengthBreak?.Relaxed;
        Assert.NotNull(relaxed);
        Assert.True(
            relaxed.Contains(new StrengthRelaxation(StrengthRelaxationSlot.Set(3), StrengthRelaxationRule.ArmAlternate)),
            "[" + string.Join(", ", relaxed) + "]");
        Assert.Equal(StrengthBucket.Psh, sessions[3].Planned.StrengthBreak?.WarmUp.Movement.Bucket);
        foreach (var session in sessions.Take(3))
        {
            var sessionSets = session.Planned.StrengthBreak?.Sets;
            Assert.NotNull(sessionSets);
            var buckets = sessionSets.Select(set => set.Movement.Bucket).ToList();
            Assert.True(
                buckets.ToHashSet().IsSubsetOf([StrengthBucket.Sqt, StrengthBucket.Psh, StrengthBucket.Cor]),
                string.Join(", ", buckets));
        }
    }

    [Fact]
    public void testMoreArmsMakesAThreeBreakDaysThirdBreakTheArmBreak()
    {
        var harness = StrengthHarness(perDay: 3, configure: settings => settings.StrengthFocus = StrengthFocus.MoreArms);
        var sessions = new List<BreakSession>();
        for (var index = 0; index < 3; index++)
        {
            var taken = TakeBreak(harness);
            Assert.NotNull(taken);
            sessions.Add(taken);
        }
        Assert.Equal<BreakKind>(Enumerable.Repeat(BreakKind.StrengthA, 3).ToList(), Kinds(harness));
        var sets = sessions[2].Planned.StrengthBreak?.Sets;
        Assert.NotNull(sets);
        Assert.Equal<StrengthBucket>(
            [StrengthBucket.Tri, StrengthBucket.Tri, StrengthBucket.Tri],
            sets.Select(set => set.Movement.Bucket).ToList());
        // The day's strength breaks are done.
        Assert.Null(harness.Coordinator.MenuState.DayProgress?.BreakNumber);
    }

    /// <summary>
    /// The micro-break after a switch still leaves the previous one's regions alone, whichever
    /// library that one came from (S7, LIB-15).
    /// </summary>
    [Fact]
    public void testAMicroBreakAfterASwitchKnowsThePreviousOnesRegions()
    {
        var harness = StrengthHarness(micro: true);
        var coordinator = harness.Coordinator;
        var shoulder = RoutineTestSupportLibraries.Library.MicroEligible
            .FirstOrDefault(movement => movement.Regions.SequenceEqual([Region.Shoulder]));
        Assert.NotNull(shoulder);
        coordinator.LastMicroIds = new HashSet<string>(StringComparer.Ordinal) { shoulder.Id };
        var builder = new StrengthModeBuilder(
            RoutineTestSupportLibraries.StrengthLibrary,
            new CrossModeUsage(RoutineTestSupportLibraries.Library, RoutineTestSupportLibraries.StrengthLibrary));
        var context = builder.MicroContext(coordinator, harness.Now, new HashSet<string>());
        Assert.True(context.LastMicroRegions.SetEquals([Region.Shoulder]));
        for (var seed = 0; seed < 100; seed++)
        {
            context.Seed = (ulong)seed;
            var micro = new StrengthMicroBuilder(RoutineTestSupportLibraries.StrengthLibrary).Build(context);
            Assert.False(
                micro.Blocks.Any(block => block.Movement.Regions.Contains(Region.Shoulder)),
                StrengthTestSupport.Show(micro.MovementIds));
        }

        // And the other way: a Movement micro-break after a strength one leaves its `same` twin alone.
        var twin = RoutineTestSupportLibraries.StrengthLibrary.Movements
            .FirstOrDefault(movement => movement.Bucket == StrengthBucket.End && movement.V4Overlap?.Kind == StrengthOverlapKind.Same);
        Assert.NotNull(twin);
        coordinator.LastMicroIds = new HashSet<string>(StringComparer.Ordinal) { twin.Id };
        var overlap = twin.V4Overlap;
        Assert.NotNull(overlap);
        Assert.Contains(overlap.Id, coordinator.LastMicroMovementIds());
    }

    /// <summary>
    /// A two-move strength micro-break left at 40 s records only its first move: the second
    /// appeared at 35 s and starts moving at 40, after its own lead-in (LIB-5).
    /// </summary>
    [Fact]
    public void testAStrengthMicroBreakLeftPartWayRecordsOnlyWhatRan()
    {
        // Excluding the one-sided END moves leaves only the pairs of two-sided ones.
        var oneSided = RoutineTestSupportLibraries.StrengthLibrary.Movements
            .Where(movement => movement.Bucket == StrengthBucket.End && movement.PerSide)
            .Select(movement => movement.Id);
        var harness = StrengthHarness(micro: true, configure: settings =>
            settings.StrengthExcludedIds = new HashSet<string>(oneSided, StringComparer.Ordinal));
        StrengthMicroBreak? pair = null;
        for (var attempt = 0; attempt < 12 && pair is null; attempt++)
        {
            Assert.True(harness.Run(state => state.IsMicroRunning() || state.IsHeadsUp()));
            if (harness.State.IsHeadsUp())
            {
                harness.Coordinator.StartNow();
                harness.CompleteBreak();
                continue;
            }
            var running = harness.Coordinator.CurrentMicro?.StrengthMicro;
            Assert.NotNull(running);
            if (running.Blocks.Count == 2)
            {
                pair = running;
            }
            else
            {
                harness.Clock.Advance(running.TotalSeconds);
                harness.Coordinator.MicroEnded();
            }
        }
        Assert.True(pair is not null, "no two-move strength micro-break in twelve tries");
        var micro = pair;
        Assert.Equal<int>([30, 30], micro.Blocks.Select(block => block.Seconds).ToList());
        var before = harness.History.Data.Completions.Count;

        harness.Clock.Advance(40);
        harness.Coordinator.Inject(new SchedulerEvent.UserMicroSkip());

        var recorded = harness.History.Data.Completions.Skip(before).Select(completion => completion.MovementId).ToList();
        Assert.Equal<string>([micro.Blocks[0].Movement.Id], recorded);
    }
}
