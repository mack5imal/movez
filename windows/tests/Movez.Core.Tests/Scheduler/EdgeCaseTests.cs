using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// The corners: the ends of the ranges, the ends of the day, and the moments two things happen at
/// once.
/// </summary>
/// <remarks>
/// Only the tests that drive the scheduler alone are here so far. The rest of the Swift class
/// drives <c>CoordinatorHarness</c> (settings, menu, debug and overlay view models, the signal
/// aggregator), and the coordinator phase ports them into this class and maps them.
/// </remarks>
public sealed class EdgeCaseTests
{
    // Total handling

    /// <summary>
    /// <c>Handle</c> promises that an event a state does not take changes nothing. Starting a
    /// session by hand from a running break is one the menu never offers.
    /// </summary>
    [Fact]
    public void testStartingASessionDuringABreakChangesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsPendingFull(), limit: 3600);
        harness.Send(new SchedulerEvent.Input(12));
        harness.Clock.Advance(4);
        harness.Send(new SchedulerEvent.UserStartNow());
        Assert.True(harness.State.IsFullBreak());

        Assert.Empty(harness.Send(new SchedulerEvent.UserStartSession()));
        Assert.True(harness.State.IsFullBreak());
    }

    /// <summary>"I was sitting" after the state has moved on leaves the new state alone.</summary>
    [Fact]
    public void testReversingAnAbsenceAfterTheStateMovedOnChangesNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(600);
        harness.Scheduler.Snapshot.CreditRestore = new CreditRestore(
            BoutStartedAt: harness.Start, NextFullDueAt: harness.Now, NextMicroDueAt: null, MicroAnchorAt: null,
            LastCompletedBreakAt: null, DoneToday: 0, LongestBoutSeconds: 0, ExpiresAt: harness.Now.AddSeconds(15));
        harness.Run(state => state.IsPendingFull(), limit: 3600);
        if (harness.Scheduler.Snapshot.CreditRestore is { } restore)
        {
            harness.Scheduler.Snapshot.CreditRestore = restore with { ExpiresAt = harness.Now.AddSeconds(15) };
        }
        harness.Send(new SchedulerEvent.Input(12));
        Assert.True(harness.State.IsHeadsUp());

        Assert.Empty(harness.Send(new SchedulerEvent.ToastReverse(ToastReversal.WasSitting)));
        Assert.True(harness.State.IsHeadsUp());
    }
}
