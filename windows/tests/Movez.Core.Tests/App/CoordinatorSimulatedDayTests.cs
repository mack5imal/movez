using System.Globalization;
using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.App;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// Runs a working day, taking each break the moment it comes due and completing it in five
/// minutes. That keeps the arithmetic honest: every break is due exactly 55 minutes after the
/// previous one ended.
/// </summary>
internal sealed record TakenBreak(DateTimeOffset Start, DateTimeOffset End, Routine Routine);

public sealed class CoordinatorSimulatedDayTests
{
    private const double Minute = 60;

    private static List<TakenBreak> SimulateDay(CoordinatorHarness harness, int? skipBreakIndex = null, double hours = 9 * 3600)
    {
        var breaks = new List<TakenBreak>();
        double elapsed = 0;

        while (elapsed < hours)
        {
            harness.Clock.Advance(2);
            elapsed += 2;
            harness.Coordinator.Tick();

            if (!harness.State.IsPendingFull())
            {
                continue;
            }
            harness.Coordinator.TakeBreakNow();
            if (harness.Coordinator.CurrentBreak is not { } session || session.Routine is not { } routine)
            {
                continue;
            }
            var start = harness.Now;

            if (breaks.Count == skipBreakIndex)
            {
                harness.Clock.Advance(10);
                harness.Coordinator.Skip();
            }
            else
            {
                harness.Clock.Advance(5 * Minute);
                harness.Coordinator.Inject(new SchedulerEvent.BreakEnded(session.TotalBlocks, session.TotalBlocks, 300));
            }
            breaks.Add(new TakenBreak(start, harness.Now, routine));
            elapsed += breaks.Count == skipBreakIndex ? 10 : 5 * Minute;
        }
        return breaks;
    }

    [Fact]
    public void testAFullWorkingDayServesNineBreaks()
    {
        var harness = new CoordinatorHarness();
        var breaks = SimulateDay(harness);

        Assert.Equal(9, breaks.Count);
        DateAssert.Equal(SchedulerHarness.MondayMorning.AddSeconds(55 * Minute), breaks[0].Start, accuracy: 2);
        for (var index = 1; index < breaks.Count; index++)
        {
            DateAssert.Equal(breaks[index - 1].End.AddSeconds(55 * Minute), breaks[index].Start, accuracy: 2);
        }
        DateAssert.Equal(SchedulerHarness.MondayMorning.AddSeconds((8 * 3600) + (55 * Minute)), breaks[8].Start, accuracy: 2);

        var stats = harness.History.Stats(harness.Now);
        Assert.Equal(9, stats.Done);

        for (var index = 0; index < breaks.Count; index++)
        {
            var problems = RoutineValidator.Validate(breaks[index].Routine, harness.Coordinator.Library);
            Assert.True(problems.Count == 0, $"break {index + 1} does not have the one shape every break takes: {string.Join("; ", problems)}");
        }

        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in breaks.SelectMany(entry => entry.Routine.MovementIds))
        {
            seen[id] = seen.GetValueOrDefault(id) + 1;
        }
        var repeated = seen.Where(pair => pair.Value > 1).Select(pair => pair.Key).OrderBy(id => id, StringComparer.Ordinal).ToList();
        Assert.True(repeated.Count == 0, $"nothing is served twice in a day: {string.Join(", ", repeated)}");

        var distinctMovements = breaks.SelectMany(entry => entry.Routine.MovementIds).ToHashSet(StringComparer.Ordinal).Count;
        var lines = breaks.Select((entry, index) =>
        {
            var start = TimeZoneInfo.ConvertTime(entry.Start, TimeZoneInfo.Local).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            var names = string.Join(", ", entry.Routine.Blocks.Select(block => $"{block.Movement.Id} {block.Seconds.ToString(CultureInfo.InvariantCulture)}s"));
            var shape = string.Join(" ", entry.Routine.Buckets.Select(bucket => bucket.RawValue()));
            return $"{(index + 1).ToString(CultureInfo.InvariantCulture)}. {start}  {shape.Padded(22)}{names}";
        });
        RoutineTestSupport.Write(
            $"""
            Simulated working day — Monday 09:00 to 18:00, 55/5, every break completed

            {string.Join("\n", lines)}

            done {stats.Done} · snoozed {stats.Snoozed} · skipped {stats.Skipped}
            longest sitting bout {AppCoordinator.Duration(stats.LongestBoutSeconds)}
            distinct movements served {distinctMovements}
            """,
            "simulated-day.txt");
    }

    [Fact]
    public void testASkippedBreakIsRecordedInPlace()
    {
        var harness = new CoordinatorHarness();
        var breaks = SimulateDay(harness, skipBreakIndex: 2, hours: 5 * 3600);
        Assert.True(breaks.Count >= 4);

        var today = harness.Now;
        Assert.Equal(1, harness.History.Stats(today).Skipped);

        var records = harness.History.Breaks(today);
        Assert.Equal(BreakResult.Skipped, records[2].Outcome);
        Assert.Equal(BreakResult.Done, records[3].Outcome);
        Assert.Equal(records.Count - 1, harness.History.Stats(today).Done);
    }

    [Fact]
    public void testEffectOrderForOneCompletedBreak()
    {
        var harness = new CoordinatorHarness();
        harness.Run(state => state.IsPendingFull(), limit: 60 * Minute);
        harness.Sink.Clear();

        harness.Run(state => state.IsHeadsUp(), limit: 5 * Minute);
        harness.Run(state => state.IsFullBreak(), limit: 5 * Minute);
        Assert.NotNull(harness.Coordinator.CurrentBreak);

        var blocks = harness.Coordinator.CurrentBreak?.TotalBlocks ?? 0;
        harness.CompleteBreak();

        var interesting = new HashSet<string>(StringComparer.Ordinal)
        {
            "showHeadsUp", "chime(headsUp)", "hideHeadsUp", "startFullBreak",
            "chime(transition)", "chime(completion)", "endFullBreak",
        };
        // Block transitions are the overlay's own chimes, played inside the break; the scheduler
        // only rings the break's start and its end.
        Assert.Equal<string>(
            ["showHeadsUp", "chime(headsUp)", "hideHeadsUp", "startFullBreak", "chime(completion)", "endFullBreak"],
            harness.Sink.Order(interesting));
        Assert.Contains("persist", harness.Sink.Names);
        Assert.Equal(1, harness.History.Stats(harness.Now).Done);
        var served = harness.History.Breaks(harness.Now).Select(record => record.RoutineName).ToHashSet(StringComparer.Ordinal);
        Assert.Single(served);
        Assert.True(harness.History.UsedMovementIds(harness.Now).Count >= blocks);
    }

    [Fact]
    public void testChangingThePresetMidBoutKeepsTheBout()
    {
        var harness = new CoordinatorHarness();
        harness.Run(seconds: 20 * Minute);
        var boutStart = harness.Scheduler.Snapshot.BoutStartedAt;
        DateAssert.Equal(SchedulerHarness.MondayMorning, boutStart);

        harness.Settings.Preset = PresetId.TwentyFiveFive;
        harness.Coordinator.SettingsChanged();

        DateAssert.Equal(boutStart, harness.Scheduler.Snapshot.BoutStartedAt);
        DateAssert.Equal(boutStart.AddSeconds(25 * Minute), harness.Scheduler.Snapshot.NextFullDueAt);
        Assert.True(harness.Scheduler.Snapshot.NextMicroDueAt is null, "25/5 serves no micro-breaks");
    }

    [Fact]
    public void testChangingTheAwayThresholdTakesEffectOnTheNextIdleCheck()
    {
        var harness = new CoordinatorHarness();
        harness.Run(seconds: 10 * Minute);

        harness.Settings.AwayThresholdMinutes = 5;
        harness.Coordinator.SettingsChanged();

        harness.Clock.Advance(4 * Minute);
        harness.Coordinator.Inject(new SchedulerEvent.Idle(240));
        Assert.True(harness.State.IsSitting(), "four minutes is no longer away");

        harness.Clock.Advance(6 * Minute);
        harness.Coordinator.Inject(new SchedulerEvent.Idle(360));
        Assert.True(harness.State is SchedulerState.Away, $"six minutes should be away, got {harness.State}");
    }

    [Fact]
    public void testStateAndHistoryAreWrittenOnEveryChange()
    {
        var harness = new CoordinatorHarness();
        harness.Run(state => state.IsFullBreak(), limit: 90 * Minute);
        harness.CompleteBreak();

        var persists = harness.Sink.Names.Count(name => name == "persist");
        Assert.True(harness.SnapshotStore.SaveCount == persists, "one state write per persist effect");
        Assert.NotEmpty(harness.Scheduler.Snapshot.Transitions.Transitions);

        var blocks = harness.History.Data.Completions.Count;
        var records = harness.History.Data.BreakRecords.Count;
        Assert.True(harness.HistoryStore.SaveCount == blocks + records, "one history write per mutation");
    }

    [Fact]
    public void testMenuStateReflectsTheScheduler()
    {
        var harness = new CoordinatorHarness();
        harness.Run(seconds: 10 * Minute);
        Assert.Equal(MenuMode.Sitting, harness.Coordinator.MenuState.Mode);
        Assert.InRange(harness.Coordinator.MenuState.SecondsUntilBreak ?? 0, (45 * 60) - 2, (45 * 60) + 2);

        harness.Coordinator.Pause(forSeconds: 30 * 60);
        Assert.Equal(MenuMode.Paused, harness.Coordinator.MenuState.Mode);
        Assert.NotNull(harness.Coordinator.MenuState.PausedUntil);

        harness.Coordinator.Resume();
        Assert.Equal(MenuMode.Sitting, harness.Coordinator.MenuState.Mode);
        Assert.Equal("1 h 12 m", AppCoordinator.Duration(4_320));
        Assert.Equal("32 m", AppCoordinator.Duration(1_920));
    }

    /// <summary>Saying there is no floor rebuilds the menu's preview without any floor movement in it.</summary>
    [Fact]
    public void testTurningTheFloorOffChangesThePreview()
    {
        var harness = new CoordinatorHarness();
        var library = RoutineTestSupport.Library;
        harness.Settings.FloorAvailable = false;
        harness.Coordinator.SettingsChanged();
        PlannedBreak? preview = harness.Coordinator.PreviewNextBreak(harness.Now);
        Assert.NotNull(preview);
        Assert.DoesNotContain(preview.MovementIds, id => library.Movement(id)?.RequiresFloor == true);
    }

    [Fact]
    public void testThePreviewMatchesTheRoutineTheOverlayServes()
    {
        var harness = new CoordinatorHarness();
        harness.Run(state => state.IsPendingFull(), limit: 90 * Minute);
        var preview = harness.Coordinator.NextBreakPreview;
        Assert.NotNull(preview);

        harness.Run(state => state.IsFullBreak(), limit: 5 * Minute);
        Assert.Equal(preview.MovementIds, harness.Coordinator.CurrentBreak?.Planned.MovementIds);
    }

    /// <summary>
    /// An absence is written down, moves none of the day's numbers, and "I was sitting" takes the
    /// entry back out.
    /// </summary>
    [Fact]
    public void testAnAbsenceIsLoggedButIsNotABreakAndIsReversible()
    {
        foreach (var behaviour in RawValues.AllCases<AwayBehaviour>())
        {
            var harness = new CoordinatorHarness(configure: settings => settings.AwayBehaviour = behaviour);
            harness.Run(seconds: 10 * Minute);

            harness.Clock.Advance(7 * Minute);
            harness.Coordinator.Inject(new SchedulerEvent.Idle(7 * 60));
            harness.Coordinator.Inject(new SchedulerEvent.Input(0));
            var expected = behaviour == AwayBehaviour.Reset ? BreakResult.AwayReset : BreakResult.AwayPaused;
            Assert.Equal<BreakResult>([expected], harness.History.Data.BreakRecords.Select(record => record.Outcome).ToList());
            Assert.Equal("Away 7 min", harness.History.Data.BreakRecords[0].RoutineName);
            var stats = harness.History.Stats(harness.Now);
            Assert.Equal<int>([0, 0, 0], [stats.Done, stats.Skipped, stats.Snoozed]);
            Assert.Equal(behaviour, harness.Coordinator.ToastInfo?.Behaviour);

            harness.Clock.Advance(3);
            harness.Coordinator.ReverseToast();
            Assert.Empty(harness.History.Data.BreakRecords);
            Assert.Null(harness.Coordinator.ToastInfo);
        }
    }

    /// <summary>
    /// A break turned away at the heads-up never becomes a session, so the coordinator used to see
    /// nothing but <c>hideHeadsUp</c> (which sleep, idle and a pause all send too) and the day's
    /// snoozes and skips were the overlay's alone.
    /// </summary>
    [Fact]
    public void testSnoozingAndSkippingAtTheHeadsUpIsRecorded()
    {
        var snoozed = new CoordinatorHarness();
        snoozed.Run(state => state.IsHeadsUp(), limit: 90 * Minute);
        snoozed.Coordinator.Inject(new SchedulerEvent.UserSnooze());

        var snoozeStats = snoozed.History.Stats(snoozed.Now);
        Assert.Equal(1, snoozeStats.Snoozed);
        Assert.Equal(0, snoozeStats.Done);
        Assert.Equal("Movement break", snoozed.History.Breaks(snoozed.Now)[^1].RoutineName);

        var skipped = new CoordinatorHarness();
        skipped.Run(state => state.IsHeadsUp(), limit: 90 * Minute);
        skipped.Run(seconds: 6);
        skipped.Coordinator.Inject(new SchedulerEvent.UserSkip());

        Assert.Equal(1, skipped.History.Stats(skipped.Now).Skipped);
    }

    /// <summary>
    /// History used to be written whenever the panel came down, so a micro-break taken off screen
    /// by a call (or by a lid, or by an idle stretch) was recorded as done, and its movements then
    /// weighed themselves down for three days (23e).
    /// </summary>
    [Fact]
    public void testOnlyAMicroBreakThatRanReachesHistory()
    {
        var dismissed = new CoordinatorHarness();
        dismissed.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        Assert.NotNull(dismissed.Coordinator.CurrentMicro);
        dismissed.Coordinator.Inject(new SchedulerEvent.UserMicroSkip());

        Assert.True(dismissed.History.Data.Completions.Count == 0, "a count-in nobody saw through is not a movement");
        Assert.Null(dismissed.Coordinator.CurrentMicro);

        var taken = new CoordinatorHarness();
        taken.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        var movements = taken.Coordinator.CurrentMicro?.MovementIds ?? [];
        Assert.NotEmpty(movements);
        taken.Run(state => state.IsSitting());

        Assert.Equal(movements, taken.History.Data.Completions.Select(completion => completion.MovementId).ToList());
    }

    /// <summary>
    /// A micro-break left part-way records the movements the user got halfway through, not all of
    /// them.
    /// </summary>
    [Fact]
    public void testAMicroBreakLeftPartWayRecordsOnlyWhatRan()
    {
        var harness = new CoordinatorHarness();
        harness.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        var micro = harness.Coordinator.CurrentMicro;
        Assert.NotNull(micro);
        harness.Clock.Advance(40);
        harness.Coordinator.Inject(new SchedulerEvent.UserMicroSkip());

        Assert.Equal(
            micro.PartsRun(40).Select(part => part.MovementId).ToList(),
            harness.History.Data.Completions.Select(completion => completion.MovementId).ToList());
        Assert.True(harness.History.Data.Completions.Count > 0, "forty seconds is past half of either kind");
    }
}
