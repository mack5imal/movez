using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Strength;
using Movez.Core.Tests.Scheduler;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.App;

/// <summary>
/// The support Swift's <c>StrengthCoordinatorTests</c> and <c>StrengthEdgeTests</c> each keep as
/// private methods: a coordinator in Strength mode, a break taken whole, a mode switch and the
/// kinds of break history recorded.
/// </summary>
internal static class StrengthCoordinatorSupport
{
    /// <summary>A coordinator in Strength mode, set up, with always-on hours so a whole day fits.</summary>
    public static CoordinatorHarness StrengthHarness(
        int perDay = 3,
        bool micro = false,
        Action<SettingsStore>? configure = null) =>
        new(WorkingHours.AlwaysOn, configure: settings =>
        {
            settings.MicroEnabled = micro;
            settings.StrengthSetUp = true;
            settings.StrengthBreaksPerDay = perDay;
            settings.Mode = BreakMode.Strength;
            configure?.Invoke(settings);
        });

    /// <summary>Runs to the next heads-up, starts the break and works through every part of it.</summary>
    public static BreakSession? TakeBreak(CoordinatorHarness harness)
    {
        if (!harness.Run(state => state.IsHeadsUp()))
        {
            return null;
        }
        harness.Coordinator.StartNow();
        var session = harness.Coordinator.CurrentBreak;
        harness.CompleteBreak();
        return session;
    }

    public static void SwitchMode(CoordinatorHarness harness, BreakMode mode)
    {
        harness.Coordinator.Settings.Mode = mode;
        harness.Coordinator.SettingsChanged();
    }

    public static List<BreakKind> Kinds(CoordinatorHarness harness) =>
        harness.Coordinator.History.Data.BreakRecords
            .Where(record => !record.Outcome.IsAbsence())
            .Select(record => record.BreakKind)
            .ToList();
}

/// <summary>
/// Modes at app level (S13, S22, S23, S8): the coordinator builds, previews, starts and records
/// breaks through the mode in use when each one is built, and a session already on screen keeps
/// the mode it started in.
/// </summary>
public sealed class StrengthCoordinatorTests
{
    private const double Minute = 60;

    private static CoordinatorHarness StrengthHarness(int perDay = 3, bool micro = false, Action<SettingsStore>? configure = null) =>
        StrengthCoordinatorSupport.StrengthHarness(perDay, micro, configure);

    private static BreakSession? TakeBreak(CoordinatorHarness harness) => StrengthCoordinatorSupport.TakeBreak(harness);

    private static void SwitchMode(CoordinatorHarness harness, BreakMode mode) => StrengthCoordinatorSupport.SwitchMode(harness, mode);

    private static List<BreakKind> Kinds(CoordinatorHarness harness) => StrengthCoordinatorSupport.Kinds(harness);

    // A switch applies from the next session (S13)

    [Fact]
    public void testSwitchingDuringAHeadsUpKeepsTheAnnouncedBreak()
    {
        var harness = StrengthHarness();
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        var announced = harness.Coordinator.HeadsUpBreak;
        Assert.NotNull(announced);
        Assert.Equal(BreakMode.Strength, announced.Mode);
        Assert.Equal(BreakKind.StrengthA, announced.Planned.Kind);
        var info = harness.Coordinator.HeadsUpInfo;
        Assert.NotNull(info);
        // The heads-up says what kind of break is coming.
        Assert.Equal(BreakKind.StrengthA, info.BreakKind);
        Assert.Equal((int)Math.Round(announced.Planned.PlannedSeconds / 60.0, MidpointRounding.AwayFromZero), info.BreakMinutes);

        SwitchMode(harness, BreakMode.Movement);
        harness.Coordinator.StartNow();

        var session = harness.Coordinator.CurrentBreak;
        Assert.NotNull(session);
        // The break the heads-up announced is the one served.
        Assert.Equal(announced.Planned, session.Planned);
        Assert.Equal(BreakMode.Strength, session.Mode);
        Assert.Equal(announced.Planned.PlannedSeconds, harness.Scheduler.Config.BreakSeconds);
        harness.CompleteBreak();
        Assert.Equal<BreakKind>([BreakKind.StrengthA], Kinds(harness));

        var next = TakeBreak(harness);
        Assert.NotNull(next);
        // The next session is built in the new mode.
        Assert.Equal(BreakMode.Movement, next.Mode);
        Assert.NotNull(next.Routine);
        Assert.Equal<BreakKind>([BreakKind.StrengthA, BreakKind.Movement], Kinds(harness));
    }

    [Fact]
    public void testSwitchingDuringAFullBreakKeepsTheBreakOnScreen()
    {
        var harness = StrengthHarness();
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        var session = harness.Coordinator.CurrentBreak;
        Assert.NotNull(session);
        harness.Clock.Advance(60);
        harness.Coordinator.NextBlock();

        SwitchMode(harness, BreakMode.Movement);
        harness.Coordinator.Tick();

        var current = harness.Coordinator.CurrentBreak;
        Assert.NotNull(current);
        Assert.Equal(session.Planned, current.Planned);
        Assert.Equal(BreakMode.Strength, current.Mode);
        Assert.Equal(1, current.CompletedBlocks);
        // The menu shows the break on screen.
        Assert.Equal(session.Planned, harness.Coordinator.NextBreakPreview);
        // Done at half is still measured against the break on screen.
        Assert.Equal(session.Planned.PlannedSeconds, harness.Scheduler.Config.BreakSeconds);
        harness.CompleteBreak();
        Assert.Equal<BreakKind>([BreakKind.StrengthA], Kinds(harness));

        var next = TakeBreak(harness);
        Assert.NotNull(next);
        Assert.Equal(BreakMode.Movement, next.Mode);
        Assert.Equal(BreakKind.Movement, next.Planned.Kind);
        Assert.Equal(new SchedulerConfig().BreakSeconds, harness.Scheduler.Config.BreakSeconds);
    }

    [Fact]
    public void testSwitchingDuringAMicroBreakKeepsTheMicroBreakOnScreen()
    {
        var harness = new CoordinatorHarness(WorkingHours.AlwaysOn, configure: settings => settings.StrengthSetUp = true);
        Assert.True(harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute));
        var micro = harness.Coordinator.CurrentMicro;
        Assert.NotNull(micro);
        Assert.NotNull(micro.MovementMicro);
        Assert.Equal(BreakMode.Movement, harness.Coordinator.CurrentMicroMode);

        SwitchMode(harness, BreakMode.Strength);
        Assert.True(harness.Run(state => state.IsMicroRunning(), limit: Minute));
        Assert.Equal(micro, harness.Coordinator.CurrentMicro);
        Assert.Equal(BreakMode.Movement, harness.Coordinator.CurrentMicroMode);
        harness.Clock.Advance(70);
        harness.Coordinator.MicroEnded();
        Assert.Null(harness.Coordinator.CurrentMicro);

        // The next micro-break comes after the full break the countdown reaches first.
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
        Assert.NotNull(nextMicro.StrengthMicro);
        Assert.Equal(BreakMode.Strength, harness.Coordinator.CurrentMicroMode);
    }

    /// <summary>
    /// A wake after the slept-through break's planned end settles that break without resuming
    /// it, so the session kept for a resume must not stand in for the next break: not in the
    /// preview, not in the length the scheduler measures, and not in the break that starts.
    /// </summary>
    [Fact]
    public void testAWakeAfterTheBreakWasDueToEndDropsTheKeptSession()
    {
        var harness = StrengthHarness();
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        var stale = harness.Coordinator.CurrentBreak;
        Assert.NotNull(stale);
        harness.Clock.Advance(60);
        harness.Coordinator.NextBlock();
        harness.Coordinator.Inject(new SchedulerEvent.Sleep());
        Assert.NotNull(harness.Coordinator.InterruptedSession);

        SwitchMode(harness, BreakMode.Movement);
        var gap = stale.Planned.PlannedSeconds + (10 * Minute);
        harness.Clock.Advance(gap);
        harness.Coordinator.Inject(new SchedulerEvent.Wake((int)gap));
        harness.Run(90);

        // The interruption is settled.
        Assert.Null(harness.Coordinator.InterruptedSession);
        var preview = harness.Coordinator.PreviewNextBreak(harness.Now);
        // The menu no longer shows the slept-through break.
        Assert.NotEqual(stale.Planned, preview);
        // And the next break is built in the mode in use now.
        Assert.Equal(BreakKind.Movement, preview.Kind);
        Assert.Equal(preview.PlannedSeconds, harness.Scheduler.Config.BreakSeconds);

        Assert.True(harness.Run(state => state.IsHeadsUp()));
        var announced = harness.Coordinator.HeadsUpBreak;
        Assert.NotNull(announced);
        harness.Coordinator.StartNow();
        var served = harness.Coordinator.CurrentBreak;
        Assert.NotNull(served);
        // The break served is the one the heads-up announced.
        Assert.Equal(announced.Planned, served.Planned);
        Assert.Equal(BreakMode.Movement, served.Mode);
        Assert.Equal(0, served.CompletedBlocks);
    }

    // Relaunch

    [Fact]
    public void testARelaunchKeepsTheModeAndTheNextBreak()
    {
        var harness = StrengthHarness();
        TakeBreak(harness);
        var before = harness.Coordinator.PreviewNextBreak(harness.Now);
        Assert.Equal(BreakKind.StrengthA, before.Kind);

        harness.Relaunch();

        Assert.Equal(BreakMode.Strength, harness.Coordinator.Settings.Mode);
        Assert.Equal(before, harness.Coordinator.PreviewNextBreak(harness.Now));
        Assert.Equal(before.PlannedSeconds, harness.Scheduler.Config.BreakSeconds);
        Assert.Equal(2, harness.Coordinator.MenuState.DayProgress?.BreakNumber);

        var served = TakeBreak(harness);
        Assert.NotNull(served);
        // The break the menu advertised before the relaunch is served.
        Assert.Equal(before, served.Planned);
    }

    // The day plan through the coordinator (S22)

    [Fact]
    public void testAFiveBreakStrengthDayRecordsThreeStrengthBreaksThenEndRange()
    {
        var harness = StrengthHarness(perDay: 3);
        var progress = new List<int?>();
        for (var index = 0; index < 5; index++)
        {
            progress.Add(harness.Coordinator.MenuState.DayProgress?.BreakNumber);
            var preview = harness.Coordinator.PreviewNextBreak(harness.Now);
            Assert.Equal(preview.PlannedSeconds, harness.Scheduler.Config.BreakSeconds);
            var session = TakeBreak(harness);
            Assert.NotNull(session);
            // The preview is the break that starts.
            Assert.Equal(preview, session.Planned);
        }
        Assert.Equal<BreakKind>(
            [BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.EndRange, BreakKind.EndRange],
            Kinds(harness));
        Assert.Equal<int?>([1, 2, 3, null, null], progress);
        Assert.Equal(StrengthDayLetter.DayA, harness.Coordinator.MenuState.DayProgress?.DayLetter);
        Assert.Equal(3, harness.Coordinator.MenuState.DayProgress?.BreaksPerDay);
        Assert.Equal(BreakMode.Strength, harness.Coordinator.MenuState.BreakMode);

        // Every set is a completion, so the planner, recency and the unlock can read them.
        var records = harness.Coordinator.History.Data.BreakRecords;
        Assert.Equal<int>([5, 5, 5, 4, 4], records.Select(record => record.CompletedBlocks).ToList());
        Assert.Equal((5 * 3) + (4 * 2), harness.Coordinator.History.Data.Completions.Count);
    }

    [Fact]
    public void testASkippedFirstStrengthBreakLeavesTheNextOneAStrengthBreak()
    {
        var harness = StrengthHarness();
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        harness.Clock.Advance(10);
        harness.Coordinator.Skip();
        Assert.Equal<BreakKind>([BreakKind.StrengthA], Kinds(harness));
        Assert.Equal<BreakResult>(
            [BreakResult.Skipped],
            harness.Coordinator.History.Data.BreakRecords.Select(record => record.Outcome).ToList());

        var next = TakeBreak(harness);
        Assert.NotNull(next);
        var sets = next.Planned.StrengthBreak?.Sets;
        Assert.NotNull(sets);
        // Still the day's first-break shape.
        Assert.Equal<StrengthBucket>(
            [StrengthBucket.Sqt, StrengthBucket.Psh, StrengthBucket.Cor],
            sets.Select(set => set.Movement.Bucket).ToList());
        Assert.Equal(2, harness.Coordinator.MenuState.DayProgress?.BreakNumber);
    }

    [Fact]
    public void testAMovementBreakMidDayCountsNoneOfTheDaysStrengthBreaks()
    {
        var harness = StrengthHarness(perDay: 3);
        TakeBreak(harness);
        TakeBreak(harness);
        SwitchMode(harness, BreakMode.Movement);
        TakeBreak(harness);
        SwitchMode(harness, BreakMode.Strength);
        TakeBreak(harness);
        TakeBreak(harness);
        Assert.Equal<BreakKind>(
            [BreakKind.StrengthA, BreakKind.StrengthA, BreakKind.Movement, BreakKind.StrengthA, BreakKind.EndRange],
            Kinds(harness));
    }

    // Preview cache

    [Fact]
    public void testThePreviewKeyMovesWithTheModeTheDayLetterAndEveryStrengthSetting()
    {
        var harness = StrengthHarness();
        var coordinator = harness.Coordinator;
        var settings = coordinator.Settings;
        var keys = new List<string> { coordinator.PreviewKey(harness.Now) };
        void Changed(string what)
        {
            var key = coordinator.PreviewKey(harness.Now);
            Assert.False(keys.Contains(key), $"{what} leaves the key unchanged");
            keys.Add(key);
        }

        settings.Mode = BreakMode.Movement;
        Changed("mode");
        settings.Mode = BreakMode.Strength;
        Assert.Equal(keys[0], coordinator.PreviewKey(harness.Now));

        settings.StrengthEquipment = new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells };
        Changed("equipment");
        settings.StrengthSolidWallNearby = !settings.StrengthSolidWallNearby;
        Changed("solid wall");
        settings.StrengthBreaksPerDay = 2;
        Changed("breaks a day");
        settings.StrengthDifficultyCap = 2;
        Changed("difficulty cap");
        settings.StrengthFocus = StrengthFocus.MoreCore;
        Changed("focus");
        settings.StrengthBreaksPerDay = 3;
        settings.StrengthFocus = StrengthFocus.MoreArms;
        Changed("focus that moves the arm break");
        settings.StrengthExcludedIds = new HashSet<string>(StringComparer.Ordinal) { "SQT-01" };
        Changed("exclusions");

        var yesterday = harness.Now.AddSeconds(-24 * 3600);
        coordinator.History.Record(new BreakRecord(
            yesterday, BreakRecord.MovementBreakName, BreakResult.Done, 5, 5, BreakKind.StrengthA));
        Changed("day letter");
        Assert.Equal(StrengthDayLetter.DayB, coordinator.NextBreak(harness.Now).StrengthBreak?.Letter);

        var preview = coordinator.PreviewNextBreak(harness.Now);
        coordinator.SettingsChanged();
        var session = TakeBreak(harness);
        Assert.NotNull(session);
        // The preview equals the started break.
        Assert.Equal(preview, session.Planned);
    }

    // Cross-mode used-today (S8)

    [Fact]
    public void testAMovementServedTodayRulesItsSameCounterpartOutOfStrength()
    {
        // Yesterday was an A day, so today is B: hinge, whose HNG-01 is the same exercise as
        // STR-01. FLX-26's counterpart END-08 is micro-eligible.
        var harness = StrengthHarness(perDay: 3, micro: true, configure: settings =>
        {
            settings.StrengthEquipment = new HashSet<StrengthEquipment> { StrengthEquipment.Dumbbells, StrengthEquipment.Kettlebell };
            settings.StrengthDifficultyCap = 2;
        });
        var coordinator = harness.Coordinator;
        var start = harness.Now;
        coordinator.History.Record(new BreakRecord(
            start.AddSeconds(-24 * 3600), BreakRecord.MovementBreakName, BreakResult.Done, 5, 5, BreakKind.StrengthA));
        foreach (var id in new[] { "STR-01", "FLX-26" })
        {
            coordinator.History.Record(new MovementCompletion(id, start, 60, null));
        }
        coordinator.History.Record(new BreakRecord(
            start, BreakRecord.MovementBreakName, BreakResult.Done, 5, 5, BreakKind.Movement));
        coordinator.InvalidatePreview();

        var builder = new StrengthModeBuilder(
            RoutineTestSupportLibraries.StrengthLibrary,
            new CrossModeUsage(RoutineTestSupportLibraries.Library, RoutineTestSupportLibraries.StrengthLibrary));
        var used = builder.UsedStrengthIds(coordinator, harness.Now);
        Assert.True(used.IsSupersetOf(["HNG-01", "END-08"]));

        // "While the pool allows": a draw that ran today's pool dry says so on the break, and
        // only such a draw may bring a used move back.
        var micros = 0;
        var fullBreaks = new List<PlannedBreak>();
        var offenders = new List<string>();
        void Check(IReadOnlyList<string> ids, IReadOnlyList<StrengthRelaxation> relaxed, string what)
        {
            var repeated = ids.Where(id => id is "HNG-01" or "END-08").ToList();
            if (repeated.Count > 0 && !relaxed.Any(relaxation => relaxation.Rule == StrengthRelaxationRule.ServedToday))
            {
                offenders.Add($"{what}: {Show(repeated)}");
            }
        }
        while (fullBreaks.Count < 6)
        {
            if (!harness.Run(state => state.IsMicroCountIn() || state.IsHeadsUp()))
            {
                break;
            }
            if (harness.State.IsHeadsUp())
            {
                coordinator.StartNow();
                if (coordinator.CurrentBreak?.Planned is { } planned)
                {
                    fullBreaks.Add(planned);
                    IReadOnlyList<StrengthRelaxation> relaxed =
                        (IReadOnlyList<StrengthRelaxation>?)planned.StrengthBreak?.Relaxed
                        ?? (IReadOnlyList<StrengthRelaxation>?)planned.EndRangeBreak?.Relaxed
                        ?? [];
                    Check(planned.MovementIds, relaxed, $"break {fullBreaks.Count}");
                }
                harness.CompleteBreak();
            }
            else
            {
                micros += 1;
                var micro = coordinator.CurrentMicro?.StrengthMicro;
                Assert.NotNull(micro);
                Check(micro.MovementIds, micro.Relaxed, $"micro {micros}");
                harness.Clock.Advance(70);
                coordinator.MicroEnded();
            }
        }
        Assert.Equal<BreakKind>(
            [BreakKind.StrengthB, BreakKind.StrengthB, BreakKind.StrengthB, BreakKind.EndRange, BreakKind.EndRange, BreakKind.EndRange],
            fullBreaks.Select(planned => planned.Kind).ToList());
        Assert.True(micros > 0);
        // The same exercise as this morning's STR-01.
        Assert.DoesNotContain("HNG-01", fullBreaks[0].MovementIds);
        // A same-exercise counterpart served without the pool running dry.
        Assert.Empty(offenders);
    }

    // Absences (S23)

    private sealed record AbsenceOutcome(
        IReadOnlyList<SchedulerEffect> Effects,
        IReadOnlyList<BreakRecord> Records,
        string ToastTitle,
        string ToastBody)
    {
        public bool Equals(AbsenceOutcome? other) =>
            other is not null
            && Effects.SequenceEqual(other.Effects)
            && Records.SequenceEqual(other.Records)
            && ToastTitle == other.ToastTitle
            && ToastBody == other.ToastBody;

        public override int GetHashCode() => HashCode.Combine(ToastTitle, ToastBody);
    }

    private static AbsenceOutcome Absence(BreakMode mode, AwayBehaviour behaviour, double sitMinutes, double awayMinutes)
    {
        var harness = StrengthHarness(configure: settings =>
        {
            settings.Mode = mode;
            settings.AwayBehaviour = behaviour;
        });
        harness.Run(sitMinutes * Minute);
        harness.Sink.Clear();

        var idle = 0;
        while (idle < awayMinutes * Minute)
        {
            harness.Clock.Advance(2);
            idle += 2;
            harness.Coordinator.Inject(new SchedulerEvent.Input(idle));
            harness.Coordinator.Inject(new SchedulerEvent.Idle(idle));
            harness.Coordinator.Tick();
        }
        harness.Clock.Advance(2);
        harness.Coordinator.Inject(new SchedulerEvent.Input(0));
        var toast = new PanelViewModel(PanelPhase.Toast, harness.Clock, harness.Now, 15)
        {
            Toast = harness.Coordinator.ToastInfo,
        };
        harness.Run(30);

        var effects = harness.Sink.Effects.Select(effect => effect is SchedulerEffect.ShowHeadsUp headsUp
            ? new SchedulerEffect.ShowHeadsUp(headsUp.Info with { BreakKind = null, BreakMinutes = null })
            : effect).ToList();
        return new AbsenceOutcome(effects, harness.Coordinator.History.Data.BreakRecords.ToList(), toast.Title, toast.Body);
    }

    [Fact]
    public void testAbsencesHaveTheSameEffectsInBothModes()
    {
        var scenarios = new[]
        {
            (Name: "40 min spanning the due time", Sit: 35.0, Away: 40.0),
            (Name: "10 min before the due time", Sit: 30.0, Away: 10.0),
        };
        foreach (var behaviour in RawValues.AllCases<AwayBehaviour>())
        {
            foreach (var scenario in scenarios)
            {
                var movement = Absence(BreakMode.Movement, behaviour, scenario.Sit, scenario.Away);
                var strength = Absence(BreakMode.Strength, behaviour, scenario.Sit, scenario.Away);
                var label = $"{RawValues.Of(behaviour)} · {scenario.Name}";
                Assert.True(movement == strength, label);
                var expected = behaviour == AwayBehaviour.Reset ? BreakResult.AwayReset : BreakResult.AwayPaused;
                Assert.True(movement.Records.Select(record => record.Outcome).SequenceEqual([expected]), label);
                Assert.True(
                    movement.ToastTitle.StartsWith($"Away {(int)scenario.Away} min", StringComparison.Ordinal),
                    $"{label}: {movement.ToastTitle}");
                Assert.True(movement.Effects.Count(effect => effect is SchedulerEffect.ShowToast) == 1, label);
            }
        }
    }

    // The scheduler's planned length

    /// <summary>Ends a break after <paramref name="elapsed"/> seconds with no part done; true when it counted as done.</summary>
    private static bool EndsAsDone(int plannedSeconds, int elapsed)
    {
        var harness = new SchedulerHarness();
        harness.Send(new SchedulerEvent.BreakLength(plannedSeconds));
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.UserStartNow());
        harness.Send(new SchedulerEvent.BreakEnded(0, 5, elapsed));
        Assert.True(harness.State.IsSitting());
        // The break is one or the other.
        Assert.Equal(1, harness.Snapshot.DoneToday + harness.Snapshot.SkipsToday);
        return harness.Snapshot.DoneToday == 1;
    }

    private static (int RefusedAt, int AcceptedAt) CompletionAt(int plannedSeconds)
    {
        var half = plannedSeconds / 2;
        Assert.False(EndsAsDone(plannedSeconds, half - 1), $"a skip before half of {plannedSeconds} s");
        Assert.True(EndsAsDone(plannedSeconds, half), $"done at half of {plannedSeconds} s");
        return (half - 1, half);
    }

    [Fact]
    public void testA290SecondBreakCountsAtHalfItsLength()
    {
        Assert.Equal(145, CompletionAt(290).AcceptedAt);
    }

    [Fact]
    public void testA325SecondBreakCountsAtHalfItsLength()
    {
        Assert.Equal(162, CompletionAt(325).AcceptedAt);
    }

    /// <summary>The length is not a setting: it re-plans nothing, so a skip's fresh interval stands.</summary>
    [Fact]
    public void testABreakLengthLeavesTheDueTimesAlone()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Clock.Advance(5);
        harness.Send(new SchedulerEvent.UserSkip());
        var due = harness.Snapshot.NextFullDueAt;
        Assert.Empty(harness.Send(new SchedulerEvent.BreakLength(290)));
        Assert.Equal(due, harness.Snapshot.NextFullDueAt);
        Assert.Equal(290, harness.Scheduler.Config.BreakSeconds);
    }

    // A resumed break

    /// <summary>
    /// A wake rebuilds the overlay, which replays the parts already done from the backdated
    /// start. Each part is written once, in order, and the cool-down is not written again for
    /// every part the replay reports.
    /// </summary>
    /// <remarks>
    /// Swift drives the break through <c>StrengthOverlayViewModel</c>'s tick, its
    /// <c>onWorkCompleted</c> and <c>onFinished</c> callbacks and its replay on a rebuild, which
    /// is what this test holds to.
    /// </remarks>
    [Fact]
    public void testAResumedStrengthBreakRecordsEachPartOnceInOrder()
    {
        var harness = StrengthHarness();
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        var session = harness.Coordinator.CurrentBreak;
        Assert.NotNull(session);
        var strengthBreak = session.Planned.StrengthBreak;
        Assert.NotNull(strengthBreak);
        var breakId = session.Planned.Id;

        StrengthOverlayViewModel Overlay(BreakSession forSession) => new(strengthBreak, forSession.StartedAt, harness.Clock)
        {
            OnWorkCompleted = index => harness.Coordinator.RecordOverlayPart(index),
            OnFinished = (completed, total, elapsed) => harness.Coordinator.FinishOverlayBreak(completed, total, elapsed),
        };
        List<string> Recorded() =>
            harness.Coordinator.History.Data.Completions.Where(completion => completion.RoutineId == breakId)
                .Select(completion => completion.MovementId).ToList();

        var first = Overlay(session);
        while ((harness.Coordinator.CurrentBreak?.CompletedBlocks ?? 0) < 2)
        {
            harness.Clock.Advance(1);
            first.Tick();
        }
        harness.Coordinator.Inject(new SchedulerEvent.Sleep());
        Assert.NotNull(harness.Coordinator.InterruptedSession);

        harness.Clock.Advance(60);
        harness.Coordinator.Inject(new SchedulerEvent.Wake(60));
        harness.Run(90);
        var resumed = harness.Coordinator.CurrentBreak;
        Assert.True(resumed is not null, "the break resumes");
        Assert.Equal(breakId, resumed.Planned.Id);
        Assert.Equal(2, resumed.CompletedBlocks);

        var second = Overlay(resumed);
        second.Tick();
        Assert.Equal(session.Planned.Parts.Take(2).Select(part => part.MovementId).ToList(), Recorded());
        while (harness.Coordinator.CurrentBreak is not null && !second.IsClosed)
        {
            harness.Clock.Advance(1);
            second.Tick();
        }

        // Each part once, in order, with no extra cool-down records.
        Assert.Equal(session.Planned.Parts.Select(part => part.MovementId).ToList(), Recorded());
    }

    // Cross-mode used-today, strength first (S8, S18)

    /// <summary>
    /// The reverse direction of S8: a strength move served today rules its same counterpart, and
    /// that counterpart's whole family, out of the day's Movement breaks.
    /// </summary>
    [Fact]
    public void testAStrengthMoveServedTodayRulesItsSameCounterpartsFamilyOutOfMovement()
    {
        // HNG-01 is `same` as the movement library's STR-01, whose glute-bridge family is
        // STR-01, STR-02 and STR-03 (movement-library-v4.json).
        var glutebridge = new HashSet<string>(StringComparer.Ordinal) { "STR-01", "STR-02", "STR-03" };
        var harness = new CoordinatorHarness(WorkingHours.AlwaysOn, configure: settings =>
        {
            settings.MicroEnabled = true;
            settings.StrengthSetUp = true;
            settings.Mode = BreakMode.Strength;
        });
        var coordinator = harness.Coordinator;
        var start = harness.Now;
        coordinator.History.Record(new MovementCompletion("HNG-01", start, 60, null));
        coordinator.History.Record(new BreakRecord(
            start, BreakRecord.MovementBreakName, BreakResult.Done, 3, 3, BreakKind.StrengthB));
        SwitchMode(harness, BreakMode.Movement);
        coordinator.InvalidatePreview();

        var used = coordinator.MovementIdsUsedToday(harness.Now);
        // The whole family of HNG-01's counterpart.
        Assert.True(used.IsSupersetOf(glutebridge));
        // What was served stays served.
        Assert.Contains("HNG-01", used);

        // The Movement builders report no relaxation, so no draw is excepted: within the first
        // breaks of the day the pool is far from dry and none of the family may come back.
        var micros = 0;
        var fullBreaks = new List<PlannedBreak>();
        var offenders = new List<string>();
        while (fullBreaks.Count < 3)
        {
            if (!harness.Run(state => state.IsMicroCountIn() || state.IsHeadsUp()))
            {
                break;
            }
            if (harness.State.IsHeadsUp())
            {
                coordinator.StartNow();
                if (coordinator.CurrentBreak?.Planned is { } planned)
                {
                    fullBreaks.Add(planned);
                    var repeated = planned.MovementIds.Where(glutebridge.Contains).ToList();
                    if (repeated.Count > 0)
                    {
                        offenders.Add($"break {fullBreaks.Count}: {Show(repeated)}");
                    }
                }
                harness.CompleteBreak();
            }
            else
            {
                micros += 1;
                var ids = coordinator.CurrentMicro?.MovementIds ?? [];
                Assert.True(ids.Count > 0, $"micro {micros} serves movements");
                var repeated = ids.Where(glutebridge.Contains).ToList();
                if (repeated.Count > 0)
                {
                    offenders.Add($"micro {micros}: {Show(repeated)}");
                }
                harness.Clock.Advance(70);
                coordinator.MicroEnded();
            }
        }
        Assert.Equal<BreakKind>(
            [BreakKind.Movement, BreakKind.Movement, BreakKind.Movement],
            fullBreaks.Select(planned => planned.Kind).ToList());
        Assert.True(micros > 0);
        // A glute bridge served after this morning's HNG-01.
        Assert.Empty(offenders);
    }

    [Fact]
    public void testWithNoStrengthMoveServedMovementSeesExactlyWhatWasServed()
    {
        var harness = new CoordinatorHarness(WorkingHours.AlwaysOn, configure: settings =>
        {
            settings.MicroEnabled = false;
            settings.Mode = BreakMode.Movement;
        });
        var coordinator = harness.Coordinator;
        Assert.True(coordinator.MovementIdsUsedToday(harness.Now).SetEquals(coordinator.IdsServedToday(harness.Now)));
        coordinator.History.Record(new MovementCompletion("STR-01", harness.Now, 60, null));
        Assert.NotNull(TakeBreak(harness));
        var served = coordinator.IdsServedToday(harness.Now);
        Assert.Contains("STR-01", served);
        Assert.True(served.Count > 1);
        // S18: Movement is unaffected.
        Assert.True(coordinator.MovementIdsUsedToday(harness.Now).SetEquals(served));
    }

    /// <summary>Swift's <c>"\(ids)"</c>: <c>["A", "B"]</c>.</summary>
    private static string Show(IEnumerable<string> ids) => "[" + string.Join(", ", ids.Select(id => $"\"{id}\"")) + "]";
}
