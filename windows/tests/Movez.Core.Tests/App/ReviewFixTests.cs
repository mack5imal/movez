using System.Text.Json.Nodes;
using Movez.Core.App;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;
using Movez.Core.Tests.Settings;

namespace Movez.Core.Tests.App;

using Scheduler = Movez.Core.Scheduler.Scheduler;

/// <summary>One test per defect found in the phase-14 review, each pinned so it cannot come back.</summary>
public sealed class ReviewFixTests
{
    private static DateTimeOffset Date(int month, int day, int hour, int minute = 0) =>
        SchedulerHarness.LocalTime(new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Unspecified));

    // MARK: - Sleep and lock

    /// <summary>
    /// A lock on top of an idle stretch used to re-enter <c>.away</c> with a fresh <c>since</c>, so
    /// six minutes away were measured as the four since the screen locked — a full-break credit
    /// became a micro-break credit.
    /// </summary>
    [Fact]
    public void testLockingWhileAlreadyAwayDoesNotRestartTheAbsence()
    {
        var harness = new SchedulerHarness();
        harness.Send(new SchedulerEvent.Idle(4 * 60));
        var first = Assert.IsType<SchedulerState.Away>(harness.State);

        harness.Clock.Advance(120);
        harness.Send(new SchedulerEvent.Lock());

        var still = Assert.IsType<SchedulerState.Away>(harness.State);
        // The absence is still measured from when it began.
        Assert.Equal(first.Since, still.Since);
    }

    /// <summary>
    /// Closing the lid during a pause used to cancel the pause and credit a break the user never
    /// took.
    /// </summary>
    [Fact]
    public void testSleepingWhilePausedKeepsThePause()
    {
        var harness = new SchedulerHarness();
        harness.Send(new SchedulerEvent.UserPause(60 * 60));
        var held = harness.Snapshot.RemainingAtPauseSeconds;

        harness.Send(new SchedulerEvent.Sleep());

        // A pause outlasts a closed lid.
        Assert.Equal("paused", harness.State.Name);
        Assert.Equal(held, harness.Snapshot.RemainingAtPauseSeconds);
        // And nothing is credited.
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    /// <summary>
    /// The mirror of the sleep guard: <c>PowerMonitor</c> fires a wake on the other side of the lid,
    /// and without a guard it cancelled the pause and credited a break.
    /// </summary>
    [Fact]
    public void testWakingWhilePausedKeepsThePause()
    {
        var harness = new SchedulerHarness();
        harness.Send(new SchedulerEvent.UserPause(60 * 60));
        var paused = Assert.IsType<SchedulerState.Paused>(harness.State);

        harness.Send(new SchedulerEvent.Wake(2 * 3600));

        // A pause outlasts a closed lid in both directions.
        var still = Assert.IsType<SchedulerState.Paused>(harness.State);
        DateAssert.Equal(paused.Until, still.Until, accuracy: 2);
        Assert.Equal(0, harness.Snapshot.DoneToday);
    }

    [Fact]
    public void testSleepingOffHoursChangesNothing()
    {
        var harness = new SchedulerHarness(workingHours: WorkingHours.Standard, startAt: Date(9, 12, 10));
        harness.Send(new SchedulerEvent.Tick());
        Assert.Equal("off_hours", harness.State.Name);

        harness.Send(new SchedulerEvent.Sleep());
        Assert.Equal("off_hours", harness.State.Name);
    }

    // MARK: - Pause and Focus

    /// <summary>
    /// A Focus turning on over a manual pause used to stretch it to the end of the working day and
    /// leave the Focus unable to lift what it had not set.
    /// </summary>
    [Fact]
    public void testAFocusTurningOnDoesNotRewriteAManualPause()
    {
        var harness = new SchedulerHarness();
        harness.Send(new SchedulerEvent.UserPause(15 * 60));
        var paused = Assert.IsType<SchedulerState.Paused>(harness.State);

        harness.Send(new SchedulerEvent.FocusFilter(true));

        var still = Assert.IsType<SchedulerState.Paused>(harness.State);
        // The pause the user set is unchanged.
        Assert.Equal(paused.Until, still.Until);
        Assert.False(harness.Snapshot.PauseIsFocusInitiated);

        harness.Send(new SchedulerEvent.FocusFilter(false));
        // And a Focus cannot lift it.
        Assert.Equal("paused", harness.State.Name);
    }

    // MARK: - Suppression

    /// <summary>A snooze running out during a call used to put the heads-up on screen until the next poll.</summary>
    [Fact]
    public void testASnoozeThatRunsOutDuringACallIsDeferred()
    {
        var harness = new SchedulerHarness();
        // Typing straight through, so the heads-up arrives on the input-wait cap rather than on a
        // pause in typing.
        harness.Run((55 * 60) + 70, inputAge: 0);
        Assert.Equal("heads_up", harness.State.Name);

        harness.Send(new SchedulerEvent.UserSnooze());
        Assert.Equal("snoozed", harness.State.Name);

        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.Equal("suppressed", harness.State.Name);
        // The break is owed, not dropped.
        Assert.NotNull(harness.Snapshot.DeferredFullDueAt);

        harness.Run(10 * 60);
        // And no panel appeared while the call ran.
        Assert.Equal("suppressed", harness.State.Name);
    }

    // MARK: - A day that ended before the app came back

    [Fact]
    public void testASnapshotRestoredOnALaterDayRollsTheCountersWithoutRestartingTheCountdown()
    {
        var friday = Date(9, 11, 17);
        var scheduler = new Scheduler(new SchedulerConfig { WorkingHours = WorkingHours.AlwaysOn }, friday);
        scheduler.Snapshot.DoneToday = 6;
        scheduler.Snapshot.SkipsToday = 2;
        scheduler.Snapshot.SnoozedToday = 1;

        var monday = Date(9, 14, 10);
        var restored = new Scheduler(scheduler.Snapshot, new SchedulerConfig { WorkingHours = WorkingHours.AlwaysOn });
        _ = restored.RollDayIfStale(monday);

        Assert.Equal(0, restored.Snapshot.DoneToday);
        Assert.Equal(0, restored.Snapshot.SkipsToday);
        Assert.Equal(0, restored.Snapshot.SnoozedToday);
        Assert.Equal(SchedulerCalendar.AutoupdatingCurrent.DayKey(monday), restored.Snapshot.DayKey);
        DateAssert.Equal(scheduler.Snapshot.NextFullDueAt, restored.Snapshot.NextFullDueAt, accuracy: 1,
            "rolling the day is not licence to restart the countdown");
        DateAssert.Equal(scheduler.Snapshot.BoutStartedAt, restored.Snapshot.BoutStartedAt, accuracy: 1);
    }

    [Fact]
    public void testASnapshotRestoredOnTheSameDayKeepsItsCounters()
    {
        var morning = Date(9, 11, 9);
        var scheduler = new Scheduler(new SchedulerConfig { WorkingHours = WorkingHours.AlwaysOn }, morning);
        scheduler.Snapshot.DoneToday = 3;

        var restored = new Scheduler(scheduler.Snapshot, new SchedulerConfig { WorkingHours = WorkingHours.AlwaysOn });
        _ = restored.RollDayIfStale(Date(9, 11, 14));

        Assert.Equal(3, restored.Snapshot.DoneToday);
    }

    // MARK: - A break the lid closed on

    [Fact]
    public void testAnInterruptedBreakResumesAsTheSameBreak()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        harness.Coordinator.TakeBreakNow();
        var original = harness.Coordinator.CurrentBreak;
        Assert.NotNull(original);

        harness.Clock.Advance(60);
        harness.Coordinator.NextBlock();
        harness.Coordinator.Inject(new SchedulerEvent.Sleep());
        // The overlay is gone, but the break is kept.
        Assert.Null(harness.Coordinator.CurrentBreak);
        Assert.NotNull(harness.Coordinator.InterruptedSession);

        harness.Clock.Advance(60);
        harness.Coordinator.Inject(new SchedulerEvent.Wake(60));
        harness.Run(90);

        var resumed = harness.Coordinator.CurrentBreak;
        // The same movements, not a fresh routine, and it picks up where it left off.
        Assert.Equal(original?.Planned.Id, resumed?.Planned.Id);
        Assert.Equal(1, resumed?.CompletedBlocks);
        // Counted against the day once.
        Assert.Single(harness.Coordinator.BreaksToday);
    }

    // MARK: - Working hours

    /// <remarks>
    /// Swift decodes the blob with <c>JSONDecoder</c>; the port decodes working hours only where
    /// the settings read them back, so the blob is written into a settings store and read there.
    /// </remarks>
    [Fact]
    public void testWorkingHoursDecodedFromAShortBlobDoNotCrash()
    {
        var defaults = ScratchSettings.Make();
        defaults.Write("workingHours", JsonNode.Parse("""{"days":[{"enabled":true,"startMinutes":540,"endMinutes":1080}]}"""));
        var hours = new SettingsStore(defaults).WorkingHours;

        // Decoding goes through the validating initialiser.
        Assert.Equal(7, hours.Days.Count);
        Assert.NotNull(hours.NextStart(SchedulerHarness.MondayMorning, SchedulerCalendar.AutoupdatingCurrent));
    }

    /// <summary>
    /// Day boundaries are built with the calendar, not by adding seconds to midnight, so the two
    /// days a year the clocks change do not move the working day by an hour.
    /// </summary>
    [Fact]
    public void testDayBoundariesSurviveADaylightSavingChange()
    {
        var calendar = SchedulerCalendar.Fixed(TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles"));

        // 8 March 2026: the clocks go forward at 02:00 local.
        var springForward = new DateTimeOffset(2026, 3, 8, 0, 0, 0, TimeSpan.FromHours(-8));

        var nine = WorkingHours.Moment(springForward, 9 * 60, calendar);
        var (hour, minute) = calendar.HourAndMinute(nine);
        // Nine o'clock is nine o'clock.
        Assert.Equal(9, hour);
        Assert.Equal(0, minute);
    }

    [Fact]
    public void testMidnightIsTheEndOfTheDayNotTheStartOfIt()
    {
        var calendar = SchedulerCalendar.AutoupdatingCurrent;
        var day = Date(9, 11, 12);
        var end = WorkingHours.Moment(day, 24 * 60, calendar);

        Assert.Equal(calendar.AddingDays(1, calendar.StartOfDay(day)), end);
    }

    // MARK: - Purity

    /// <remarks>
    /// Swift's wall-clock read is <c>Date()</c>; .NET's are <c>DateTime.Now</c>,
    /// <c>DateTimeOffset.Now</c>, their <c>UtcNow</c> forms and <c>DateTime.Today</c>.
    /// </remarks>
    [Fact]
    public void testTheSchedulerNeverReadsTheWallClock()
    {
        // Clock.cs is the one file whose job is to read the wall clock; everything else in the
        // scheduler is a function of what it hands them.
        var folder = Path.Combine(RoutineTestSupport.RepoRoot, "windows", "src", "Movez.Core", "Scheduler");
        var schedulerFiles = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) != "Clock.cs")
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(schedulerFiles);

        string[] wallClock = ["DateTime.Now", "DateTimeOffset.Now", "DateTime.UtcNow", "DateTimeOffset.UtcNow", "DateTime.Today"];
        foreach (var path in schedulerFiles)
        {
            var lines = File.ReadAllLines(path);
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                var comment = line.IndexOf("//", StringComparison.Ordinal);
                var code = comment >= 0 ? line[..comment] : line;
                foreach (var read in wallClock)
                {
                    Assert.False(
                        code.Contains(read, StringComparison.Ordinal),
                        $"{Path.GetFileName(path)}:{index + 1} reads the wall clock; the scheduler is a function of the clock it is handed");
                }
            }
        }
    }
}
