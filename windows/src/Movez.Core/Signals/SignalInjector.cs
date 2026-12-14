using Movez.Core.Library;
using Movez.Core.Scheduler;

namespace Movez.Core.Signals;

/// <summary>
/// The events the debug panel's injector buttons send. Kept as one list so the panel, the tests
/// and the documentation cannot drift apart. The port of
/// <c>Sources/movez/Signals/SignalInjector.swift</c>; the raw values are the Swift case names.
/// </summary>
public enum SignalInjector
{
    [RawValue("idleFour")] IdleFour,
    [RawValue("idleSeven")] IdleSeven,
    [RawValue("sleep")] Sleep,
    [RawValue("wake")] Wake,
    [RawValue("wakeFiveHours")] WakeFiveHours,
    [RawValue("lock")] Lock,
    [RawValue("unlock")] Unlock,
    [RawValue("micOn")] MicOn,
    [RawValue("micOff")] MicOff,
    [RawValue("captureOn")] CaptureOn,
    [RawValue("captureOff")] CaptureOff,
    [RawValue("fullscreenOn")] FullscreenOn,
    [RawValue("fullscreenOff")] FullscreenOff,
    [RawValue("fireFullBreak")] FireFullBreak,
    [RawValue("fireMicro")] FireMicro,
    [RawValue("simulateFourHourGap")] SimulateFourHourGap,
}

public static class SignalInjectorExtensions
{
    public static IReadOnlyList<SignalInjector> AllCases => RawValues.AllCases<SignalInjector>();

    public static string RawValue(this SignalInjector injector) => RawValues.Of(injector);

    /// <summary>Swift's <c>Identifiable</c> id, which is the raw value.</summary>
    public static string Id(this SignalInjector injector) => injector.RawValue();

    public static string Label(this SignalInjector injector) => injector switch
    {
        SignalInjector.IdleFour => "Idle 4 min",
        SignalInjector.IdleSeven => "Idle 7 min",
        SignalInjector.Sleep => "Sleep",
        SignalInjector.Wake => "Wake +2 min",
        SignalInjector.WakeFiveHours => "Wake +5 h",
        SignalInjector.Lock => "Lock",
        SignalInjector.Unlock => "Unlock +15 s",
        SignalInjector.MicOn => "Mic on",
        SignalInjector.MicOff => "Mic off",
        SignalInjector.CaptureOn => "Capture on",
        SignalInjector.CaptureOff => "Capture off",
        SignalInjector.FullscreenOn => "Fullscreen on",
        SignalInjector.FullscreenOff => "Fullscreen off",
        SignalInjector.FireFullBreak => "Fire full break now",
        SignalInjector.FireMicro => "Fire micro now",
        SignalInjector.SimulateFourHourGap => "Simulate 4 h gap",
        _ => throw new ArgumentOutOfRangeException(nameof(injector), injector, null),
    };

    /// <summary>
    /// The event this injector sends. <see cref="SignalInjector.FireMicro"/> has no event of its
    /// own (the coordinator re-anchors the micro-break instead), so it is the one case that
    /// returns null.
    /// </summary>
    /// <remarks>
    /// <paramref name="holds"/> is what the panel is holding on, so a suppression event carries
    /// every held signal and not only this one.
    /// </remarks>
    public static SchedulerEvent? Event(this SignalInjector injector, DateTimeOffset now, SignalOverrides holds)
    {
        _ = now;
        return PowerEvent(injector) ?? SuppressionEvent(injector, holds);
    }

    /// <summary>Idle, sleep, wake, lock, unlock and the two "do it now" shortcuts.</summary>
    private static SchedulerEvent? PowerEvent(SignalInjector injector) => injector switch
    {
        SignalInjector.IdleFour => new SchedulerEvent.Idle(4 * 60),
        SignalInjector.IdleSeven => new SchedulerEvent.Idle(7 * 60),
        SignalInjector.Sleep => new SchedulerEvent.Sleep(),
        SignalInjector.Wake => new SchedulerEvent.Wake(120),
        SignalInjector.WakeFiveHours => new SchedulerEvent.Wake(5 * 3600),
        SignalInjector.Lock => new SchedulerEvent.Lock(),
        SignalInjector.Unlock => new SchedulerEvent.Unlock(15),
        SignalInjector.FireFullBreak => new SchedulerEvent.UserTakeBreakNow(),
        SignalInjector.SimulateFourHourGap => new SchedulerEvent.Wake(4 * 3600),
        _ => null,
    };

    /// <summary>
    /// The override this injector holds until its opposite is pressed. A held signal survives
    /// every poll in between, which is the whole point of injecting one.
    /// </summary>
    /// <remarks>
    /// Idle is deliberately not held: being away is a stretch of time that ends when the user
    /// types, not a switch that stays flipped.
    /// </remarks>
    public static SignalHold? Hold(this SignalInjector injector) => injector switch
    {
        SignalInjector.MicOn => new SignalHold.Mic(true),
        SignalInjector.MicOff => new SignalHold.Mic(false),
        SignalInjector.CaptureOn => new SignalHold.Capture(true),
        SignalInjector.CaptureOff => new SignalHold.Capture(false),
        SignalInjector.FullscreenOn => new SignalHold.Fullscreen(true),
        SignalInjector.FullscreenOff => new SignalHold.Fullscreen(false),
        _ => null,
    };

    /// <summary>True for the buttons that drive the scheduler rather than a signal.</summary>
    public static bool IsSchedulerAction(this SignalInjector injector) =>
        injector is SignalInjector.FireFullBreak or SignalInjector.FireMicro or SignalInjector.SimulateFourHourGap;

    /// <summary>
    /// The three suppression signals, on and off. The snapshot is built from every held signal
    /// with this injector's own one set as it says: "Mic off" used to send a quiet snapshot, which
    /// ended a suppression that a capture still held on should have kept.
    /// </summary>
    private static SchedulerEvent.Signals? SuppressionEvent(SignalInjector injector, SignalOverrides holds)
    {
        if (injector.Hold() is not { } hold)
        {
            return null;
        }
        var snapshot = new SignalSnapshot
        {
            MicrophoneActive = holds.MicInUse == true,
            ScreenCaptureActive = holds.Captured == true,
            FullscreenActive = holds.Fullscreen == true,
        };
        snapshot = hold switch
        {
            SignalHold.Mic mic => snapshot with { MicrophoneActive = mic.On },
            SignalHold.Capture capture => snapshot with { ScreenCaptureActive = capture.On },
            SignalHold.Fullscreen fullscreen => snapshot with { FullscreenActive = fullscreen.On },
            _ => throw new ArgumentOutOfRangeException(nameof(injector), injector, null),
        };
        return new SchedulerEvent.Signals(snapshot);
    }
}

/// <summary>What an injector holds in front of the real sources.</summary>
public abstract record SignalHold
{
    private SignalHold()
    {
    }

    public sealed record Mic(bool On) : SignalHold;

    public sealed record Capture(bool On) : SignalHold;

    public sealed record Fullscreen(bool On) : SignalHold;

    /// <summary>Applies the hold, or lifts it when the signal is switched back off.</summary>
    public void Apply(SignalOverrides overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        switch (this)
        {
            case Mic mic:
                overrides.MicInUse = mic.On ? true : null;
                break;
            case Capture capture:
                overrides.Captured = capture.On ? true : null;
                break;
            case Fullscreen fullscreen:
                overrides.Fullscreen = fullscreen.On ? true : null;
                break;
        }
    }
}
