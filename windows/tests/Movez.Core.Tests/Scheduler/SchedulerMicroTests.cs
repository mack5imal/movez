using Movez.Core.Library;
using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

public class SchedulerMicroTests
{
    private const double Minute = 60;

    private static List<double> MicroTimes(PresetId preset, double within, int? customMinutes = null)
    {
        var config = SchedulerConfig.From(preset, customSitMinutes: customMinutes);
        var harness = new SchedulerHarness(config);
        var start = harness.Start;
        var fired = new List<double>();
        double elapsed = 0;

        while (elapsed < within)
        {
            harness.Clock.Advance(SchedulerHarness.TickSeconds);
            elapsed += SchedulerHarness.TickSeconds;
            foreach (var effect in harness.Send(new SchedulerEvent.Tick()))
            {
                if (effect is SchedulerEffect.ShowMicroCountIn)
                {
                    fired.Add((harness.Now - start).TotalSeconds);
                }
            }
            if (harness.State.IsMicroCountIn())
            {
                harness.Send(new SchedulerEvent.UserMicroStartNow());
            }
            if (harness.State.IsMicroRunning())
            {
                harness.Clock.Advance(60);
                harness.Send(new SchedulerEvent.Tick());
            }
            if (harness.State.IsPendingFull())
            {
                break;
            }
        }
        return fired;
    }

    private static List<int> InMinutes(List<double> times) => times.Select(time => (int)(time / 60)).ToList();

    [Fact]
    public void testMicroCadencePerPreset()
    {
        Assert.Equal<int>([30], InMinutes(MicroTimes(PresetId.FiftyFiveFive, within: 60 * Minute)));
        Assert.Equal<int>([30, 60], InMinutes(MicroTimes(PresetId.EightyFiveFive, within: 90 * Minute)));
        Assert.Empty(MicroTimes(PresetId.TwentyFiveFive, within: 30 * Minute));
        Assert.Equal<int>([30], InMinutes(MicroTimes(PresetId.Custom, within: 50 * Minute, customMinutes: 45)));
        Assert.Empty(MicroTimes(PresetId.Custom, within: 40 * Minute, customMinutes: 35));
    }

    [Fact]
    public void testTwentyFiveFiveNeverEnablesMicroBreaks()
    {
        var config = SchedulerConfig.From(PresetId.TwentyFiveFive, microOn: true);
        Assert.False(config.MicroEnabled, "25/5 bouts are already short enough");
        Assert.Equal(25 * 60, config.SitSeconds);
    }

    [Fact]
    public void testCustomPresetIsClampedAndStepped()
    {
        Assert.Equal(15, SchedulerConfig.ClampCustom(3));
        Assert.Equal(120, SchedulerConfig.ClampCustom(200));
        Assert.Equal(45, SchedulerConfig.ClampCustom(47));
        Assert.False(SchedulerConfig.From(PresetId.Custom, customSitMinutes: 40, microOn: true).MicroEnabled);
        Assert.True(SchedulerConfig.From(PresetId.Custom, customSitMinutes: 45, microOn: true).MicroEnabled);
    }

    [Fact]
    public void testCountInBecomesTheRunningMicroThenEnds()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        Assert.True(harness.State.IsMicroCountIn());
        Assert.Contains("showMicroCountIn", harness.EffectNames);

        harness.Run(state => state.IsMicroRunning());
        Assert.True(harness.State.IsMicroRunning());

        harness.ClearEffects();
        harness.Run(state => state.IsSitting());
        Assert.Contains("hideMicro", harness.EffectNames);
        Assert.Equal(1, harness.Snapshot.MicroEmphasisIndex);
    }

    [Fact]
    public void testMicroSnoozeOnceThenSkip()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        var originalAnchor = harness.Snapshot.MicroAnchorAt;
        Assert.NotNull(originalAnchor);

        harness.Send(new SchedulerEvent.UserMicroSnooze());
        Assert.True(harness.State.IsSitting());
        Assert.Equal(harness.Now.AddSeconds(5 * Minute), harness.Snapshot.NextMicroDueAt);
        Assert.True(harness.Snapshot.MicroSnoozeUsed);

        harness.Run(state => state.IsMicroCountIn());
        Assert.True(harness.State.IsMicroCountIn());
        Assert.Equal(originalAnchor, harness.Snapshot.MicroAnchorAt); // the snooze keeps the original anchor

        harness.Send(new SchedulerEvent.UserMicroSnooze());
        Assert.True(harness.State.IsSitting());
        // 55/5: the next micro would be anchor + 30 min, which lands inside the quiet zone before the
        // full break, so it is dropped rather than served.
        Assert.Null(harness.Snapshot.NextMicroDueAt);
        Assert.False(harness.Snapshot.MicroSnoozeUsed);
    }

    [Fact]
    public void testMicroSkipReAnchorsToTheOriginalStart()
    {
        var config = SchedulerConfig.From(PresetId.EightyFiveFive);
        var harness = new SchedulerHarness(config);
        harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        var anchor = harness.Snapshot.MicroAnchorAt;

        harness.Clock.Advance(20);
        harness.Send(new SchedulerEvent.UserMicroSkip());
        Assert.True(harness.State.IsSitting());
        Assert.Equal(anchor?.AddSeconds(30 * Minute), harness.Snapshot.NextMicroDueAt);
    }

    // MARK: - A micro-break on screen

    /// <summary>
    /// A call that starts while the micro-break is up used to take it down, and the re-anchor then
    /// landed inside the quiet zone before the full break, where a micro-break is dropped — so the
    /// user lost it altogether. What is on screen is seconds from over; it is allowed to finish.
    /// </summary>
    [Fact]
    public void testSignalsDoNotInterruptAMicroBreakAlreadyOnScreen()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);

        Assert.Empty(harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true })));
        Assert.True(harness.State.IsMicroCountIn());

        harness.Run(state => state.IsMicroRunning());
        Assert.Empty(harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true })));
        Assert.True(harness.State.IsMicroRunning());

        harness.ClearEffects();
        harness.Run(state => state.IsSitting());
        Assert.True(
            harness.Effects.Any(effect => effect is SchedulerEffect.RecordMicroDone),
            "the micro-break on screen ran to its end and was recorded");

        // Only once it is over does the call take hold.
        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        Assert.Equal("suppressed", harness.State.Name);
    }

    // MARK: - What reaches history

    private static List<int> RanSeconds(SchedulerHarness harness) =>
        harness.Effects.OfType<SchedulerEffect.RecordMicroDone>().Select(done => done.Seconds).ToList();

    [Fact]
    public void testAMicroBreakThatRanItsMinuteIsRecorded()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        harness.ClearEffects();

        harness.Run(state => state.IsSitting());
        // The backstop is the longest micro-break, 70 s, which a two-second tick lands on exactly.
        Assert.Equal<int>([70], RanSeconds(harness));
    }

    /// <summary>A micro-break that runs its course ends on the completion chime a full break ends on.</summary>
    [Fact]
    public void testAMicroBreakThatRanToTheEndChimes()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        harness.Clock.Advance(60);
        harness.ClearEffects();

        // The panel ends a single-movement micro-break at sixty seconds.
        harness.Send(new SchedulerEvent.MicroEnded());
        Assert.True(harness.State.IsSitting());
        Assert.Single(harness.Effects, effect => effect == new SchedulerEffect.Chime(Chime.Completion));
    }

    [Fact]
    public void testSkippingSnoozingOrNeverStartingIsQuiet()
    {
        var completion = new SchedulerEffect.Chime(Chime.Completion);

        var skipped = new SchedulerHarness();
        skipped.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        skipped.Clock.Advance(40);
        skipped.ClearEffects();
        skipped.Send(new SchedulerEvent.UserMicroSkip());
        Assert.False(skipped.Contains(completion), "a skip is not a finish");

        var snoozed = new SchedulerHarness();
        snoozed.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        snoozed.ClearEffects();
        snoozed.Send(new SchedulerEvent.UserMicroSnooze());
        Assert.False(snoozed.Contains(completion));

        var countIn = new SchedulerHarness();
        countIn.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        countIn.ClearEffects();
        countIn.Send(new SchedulerEvent.MicroEnded());
        Assert.False(countIn.Contains(completion), "nothing was done during a count-in");
    }

    [Fact]
    public void testAMicroBreakSkippedPastHalfItsLengthIsRecorded()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        harness.Clock.Advance(35);
        harness.ClearEffects();

        harness.Send(new SchedulerEvent.UserMicroSkip());
        Assert.Equal<int>([35], RanSeconds(harness)); // half the minute is the full break's rule too
    }

    /// <summary>
    /// The count-in is not the micro-break: nothing has been asked of the user yet. Recording it put
    /// movements nobody did into history, where they weighed themselves down for three days.
    /// </summary>
    [Fact]
    public void testACountInThatNeverStartedRecordsNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        harness.ClearEffects();

        harness.Send(new SchedulerEvent.UserMicroSkip());
        Assert.Empty(RanSeconds(harness));
        Assert.Contains("hideMicro", harness.EffectNames); // the panel still comes down
    }

    [Fact]
    public void testAMicroBreakSkippedAtOnceRecordsNothing()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        harness.Clock.Advance(2);
        harness.ClearEffects();

        harness.Send(new SchedulerEvent.UserMicroSkip());
        Assert.Empty(RanSeconds(harness));
    }

    /// <summary>
    /// Idle, sleep and a pause all take the panel down through DismissSurfaces, and are judged on the
    /// same rule rather than never being recorded at all.
    /// </summary>
    [Fact]
    public void testAnIdleStretchRecordsAMicroBreakThatHadAlreadyRun()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsMicroRunning(), limit: 40 * Minute);
        harness.Clock.Advance(40);
        harness.ClearEffects();

        harness.Send(new SchedulerEvent.Idle(5 * (int)Minute));
        Assert.Equal<int>([40], RanSeconds(harness));
    }

    [Fact]
    public void testMicroDueDuringHeadsUpIsDropped()
    {
        var harness = new SchedulerHarness();
        harness.Run(state => state.IsHeadsUp(), limit: 60 * Minute);
        harness.Scheduler.Snapshot.NextMicroDueAt = harness.Now.AddSeconds(-60);
        harness.ClearEffects();
        harness.Run(10);
        Assert.DoesNotContain("showMicroCountIn", harness.EffectNames);
        Assert.True(harness.State.IsHeadsUp() || harness.State.IsFullBreak());
    }

    /// <summary>
    /// On 85/5: the 09:30 micro-break is snoozed, and a call from 09:34 to 09:50 swallows it. The
    /// micro-break planned after the call is a fresh cycle, with its own snooze, and the one after it
    /// is not due the moment it closes.
    /// </summary>
    [Fact]
    public void testAMicroBreakACallSwallowedLeavesNoStaleCycleBehind()
    {
        var harness = new SchedulerHarness(SchedulerConfig.From(PresetId.EightyFiveFive));
        harness.Run(state => state.IsMicroCountIn(), limit: 40 * Minute);
        harness.Clock.Advance(10);
        harness.Send(new SchedulerEvent.UserMicroSnooze());
        Assert.True(harness.Snapshot.MicroSnoozeUsed);

        harness.Run(3 * Minute);
        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot { MicrophoneActive = true }));
        harness.Run(16 * Minute);
        harness.Send(new SchedulerEvent.Signals(new SignalSnapshot()));
        Assert.False(harness.Snapshot.MicroSnoozeUsed, "the swallowed micro-break's snooze is not carried over");

        Assert.True(harness.Run(state => state.IsMicroCountIn(), limit: 30 * Minute), $"got {harness.State}");
        harness.Run(state => state.IsSitting(), limit: 3 * Minute);
        harness.Run(10);
        Assert.True(harness.State.IsSitting(), $"no second count-in straight after, got {harness.State}");
        if (harness.Snapshot.NextMicroDueAt is { } next)
        {
            Assert.True(next > harness.Now, "the next micro-break is in the future");
        }
    }
}
