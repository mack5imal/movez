using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// A break deferred for a call belongs to the countdown it was deferred from. Once that countdown
/// starts again (a reset absence, a skip, a finished break) the deferral is spent, and must not
/// relabel the next break or make a later call end in an early one.
/// </summary>
public class SchedulerDeferralTests
{
    private const double Minute = 60;
    private static readonly SignalSnapshot Call = new() { MicrophoneActive = true };
    private static readonly SignalSnapshot Quiet = new();

    private static SchedulerHarness Harness() => new(new SchedulerConfig { MicroEnabled = false });

    /// <summary>
    /// A break comes due during a call at 09:55; the call ends at 09:57, and the lid closes in the
    /// grace before the break is served. Back twenty minutes later, the countdown resets.
    /// </summary>
    private static void DeferThenResetByAnAbsence(SchedulerHarness harness)
    {
        harness.Run(50 * Minute);
        harness.Send(new SchedulerEvent.Signals(Call));
        harness.Run(7 * Minute);
        Assert.True(harness.Snapshot.DeferredFullDueAt is not null, "the break came due during the call");

        harness.Send(new SchedulerEvent.Signals(Quiet));
        harness.Run(30);
        harness.Send(new SchedulerEvent.Sleep());
        harness.Clock.Advance(20 * Minute);
        harness.Send(new SchedulerEvent.Wake(20 * 60));
        harness.Run(70);
        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        DateAssert.Equal(harness.Now.AddSeconds(55 * Minute), harness.Snapshot.NextFullDueAt, accuracy: 70,
            "the absence reset the countdown");
    }

    [Fact]
    public void testAResetCountdownSpendsTheDeferral()
    {
        var harness = Harness();
        DeferThenResetByAnAbsence(harness);
        Assert.Null(harness.Snapshot.DeferredFullDueAt);
        Assert.Null(harness.Snapshot.DeferredReason);
    }

    [Fact]
    public void testALaterCallDoesNotEndInAnEarlyBreak()
    {
        var harness = Harness();
        DeferThenResetByAnAbsence(harness);

        harness.Run(20 * Minute);
        harness.Send(new SchedulerEvent.Signals(Call));
        harness.Run(5 * Minute);
        harness.Send(new SchedulerEvent.Signals(Quiet));
        harness.Run(3 * Minute);

        Assert.True(harness.State.IsSitting(), $"nothing was due when this call ended, got {harness.State}");
    }

    [Fact]
    public void testTheNextBreakIsNotLabelledAsWaitingForACall()
    {
        var harness = Harness();
        DeferThenResetByAnAbsence(harness);

        harness.Run(state => state.IsPendingFull(), limit: 60 * Minute);
        harness.Send(new SchedulerEvent.Input(12));
        var headsUp = Assert.IsType<SchedulerState.HeadsUp>(harness.State);
        Assert.Null(headsUp.DeferredSince); // a fresh break never waited for a call
        Assert.Null(harness.Snapshot.SnoozeAllowanceThisBreak); // and keeps its full two snoozes
    }

    /// <summary>
    /// A call that comes back inside the two-minute grace after it (a rejoined call, a back-to-back
    /// meeting) is the same deferral, so the scheduler goes straight back to suppressing instead of
    /// serving the break into the call.
    /// </summary>
    [Fact]
    public void testACallThatComesBackInsideTheGraceIsSuppressedAgain()
    {
        var harness = Harness();
        harness.Run(50 * Minute);
        harness.Send(new SchedulerEvent.Signals(Call));
        harness.Run(7 * Minute);
        var deferred = harness.Snapshot.DeferredFullDueAt;
        Assert.NotNull(deferred);

        harness.Send(new SchedulerEvent.Signals(Quiet));
        harness.Run(60);
        harness.Send(new SchedulerEvent.Signals(Call));
        Assert.Equal("suppressed", harness.State.Name);
        Assert.Equal(deferred, harness.Snapshot.DeferredFullDueAt);

        harness.Run(3 * Minute);
        Assert.Equal("suppressed", harness.State.Name); // no heads-up while the call is live
    }
}
