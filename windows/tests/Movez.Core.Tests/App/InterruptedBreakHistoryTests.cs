using Movez.Core.App;
using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.App;

/// <summary>
/// A break the lid closed on, and the user came back to after it was due to end, is judged by the
/// completion rule. Whatever the verdict, it reaches history, which is what the menu's Today, the
/// strength planner and recency all read.
/// </summary>
public sealed class InterruptedBreakHistoryTests
{
    private const double Minute = 60;

    /// <summary>Starts a break, lets it run for <paramref name="ran"/> seconds and closes the lid on it.</summary>
    private static CoordinatorHarness SleepDuringABreak(double ran)
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        Assert.NotNull(harness.Coordinator.CurrentBreak);
        harness.Clock.Advance(ran);
        harness.Coordinator.Inject(new SchedulerEvent.Sleep());
        Assert.NotNull(harness.Coordinator.InterruptedSession);
        return harness;
    }

    private static void Wake(CoordinatorHarness harness, double gap)
    {
        harness.Clock.Advance(gap);
        harness.Coordinator.Inject(new SchedulerEvent.Wake((int)gap));
        harness.Run(90);
    }

    private static List<BreakResult> Outcomes(CoordinatorHarness harness) =>
        harness.History.Breaks(harness.Now).Select(record => record.Outcome).ToList();

    [Fact]
    public void testABreakThatAlreadyCountedIsRecordedAsDone()
    {
        var harness = SleepDuringABreak(3 * Minute);
        Wake(harness, 20 * Minute);

        // Three minutes of a break is past the half.
        Assert.Equal<BreakResult>([BreakResult.Done], Outcomes(harness));
        Assert.Equal(1, harness.Scheduler.Snapshot.DoneToday);
        Assert.Null(harness.Coordinator.InterruptedSession);
    }

    [Fact]
    public void testABreakThatHadNotCountedIsRecordedAsSkippedWithAFreshAllowance()
    {
        var harness = SleepDuringABreak(Minute);
        Wake(harness, 20 * Minute);

        Assert.Equal<BreakResult>([BreakResult.Skipped], Outcomes(harness));
        Assert.Equal(1, harness.Scheduler.Snapshot.SkipsToday);
        Assert.Equal(0, harness.Scheduler.Snapshot.SnoozesUsedThisBreak);
        // The next break keeps both snoozes.
        Assert.Null(harness.Scheduler.Snapshot.SnoozeAllowanceThisBreak);
    }

    [Fact]
    public void testStandbyStillCreditsABreakThatHadCounted()
    {
        var harness = SleepDuringABreak(3 * Minute);
        Wake(harness, 2 * 3600);

        Assert.Equal<BreakResult>([BreakResult.Done], Outcomes(harness).Where(outcome => !outcome.IsAbsence()).ToList());
        Assert.Equal(1, harness.Scheduler.Snapshot.DoneToday);
    }

    [Fact]
    public void testStandbyLetsGoOfABreakThatHadNotCountedWithoutASkip()
    {
        var harness = SleepDuringABreak(Minute);
        Wake(harness, 2 * 3600);

        // The user left; they did not turn it down.
        Assert.DoesNotContain(Outcomes(harness), outcome => !outcome.IsAbsence());
        Assert.Equal(0, harness.Scheduler.Snapshot.SkipsToday);
    }

    /// <summary>
    /// Back before the break was due to end, the break resumes, even though the wake is only
    /// confirmed a quiet minute later.
    /// </summary>
    [Fact]
    public void testComingBackJustBeforeThePlannedEndResumesTheBreak()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        double length = harness.Scheduler.Config.BreakSeconds;
        harness.Clock.Advance(Minute);
        harness.Coordinator.Inject(new SchedulerEvent.Sleep());
        // Asleep until thirty seconds before the end; the quiet minute then runs past it.
        var gap = length - Minute - 30;
        harness.Clock.Advance(gap);
        harness.Coordinator.Inject(new SchedulerEvent.Wake((int)gap));
        harness.Run(70);

        Assert.True(harness.State.IsFullBreak(), $"got {harness.State}");
    }

    /// <summary>The overlay names each block it finishes; the same block named twice is written once.</summary>
    [Fact]
    public void testABlockRecordedTwiceIsWrittenOnce()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        Assert.True(harness.Run(state => state.IsHeadsUp()));
        harness.Coordinator.StartNow();
        var routine = harness.Coordinator.CurrentBreak?.Routine;
        Assert.NotNull(routine);
        var before = harness.History.UsedMovementIds(harness.Now).Count;   // the morning's micro-break
        harness.Coordinator.RecordOverlayBlock(routine.Blocks[0], 0);
        harness.Coordinator.RecordOverlayBlock(routine.Blocks[0], 0);
        harness.Coordinator.RecordOverlayBlock(routine.Blocks[1], 1);

        Assert.Equal(2, harness.Coordinator.CurrentBreak?.CompletedBlocks);
        Assert.Equal(2, harness.History.UsedMovementIds(harness.Now).Count - before);
    }

    /// <summary>
    /// The lid closed on a break, and the app was relaunched before the user came back. The kept
    /// session died with the process, so the break served on return is a new one, starting now,
    /// with nothing done.
    /// </summary>
    [Fact]
    public void testAResumeAfterARelaunchServesAFreshBreakFromNow()
    {
        var harness = SleepDuringABreak(2 * Minute);
        harness.Clock.Advance(5);
        harness.Relaunch();
        Assert.Null(harness.Coordinator.InterruptedSession);

        harness.Clock.Advance(30);
        harness.Coordinator.Inject(new SchedulerEvent.Wake(35));
        harness.Coordinator.Inject(new SchedulerEvent.Input(0));
        _ = harness.Run(state => state.IsFullBreak(), limit: 2 * Minute);

        var session = harness.Coordinator.CurrentBreak;
        Assert.True(session is not null, $"got {harness.State}");
        Assert.Equal(0, session.CompletedBlocks);
        DateAssert.Equal(harness.Now, session.StartedAt, accuracy: 70, "not backdated by the two minutes the old break ran");
    }
}
