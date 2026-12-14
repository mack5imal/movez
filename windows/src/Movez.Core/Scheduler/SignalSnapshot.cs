using Movez.Core.Library;

namespace Movez.Core.Scheduler;

/// <summary>One reading of every system signal the scheduler cares about.</summary>
/// <remarks>
/// The monitors that fill this in arrive later; the scheduler only ever sees the value, which is
/// what lets every interruption rule be tested with fakes. A locked screen and a sleeping display
/// are not here: they reach the scheduler as their own lock and sleep events.
/// </remarks>
public readonly record struct SignalSnapshot
{
    public SignalSnapshot()
    {
    }

    public static SignalSnapshot Quiet { get; } = new();

    public int IdleSeconds { get; init; }

    public bool MicrophoneActive { get; init; }

    public bool ScreenCaptureActive { get; init; }

    public bool FullscreenActive { get; init; }

    /// <summary>True when any suppression signal is raised.</summary>
    public bool Suppressing => MicrophoneActive || ScreenCaptureActive || FullscreenActive;

    /// <summary>Which signal to blame, for the deferred-break badge.</summary>
    public SuppressionReason? Reason
    {
        get
        {
            if (MicrophoneActive)
            {
                return SuppressionReason.Microphone;
            }
            if (ScreenCaptureActive)
            {
                return SuppressionReason.ScreenCapture;
            }
            if (FullscreenActive)
            {
                return SuppressionReason.Fullscreen;
            }
            return null;
        }
    }
}

/// <summary>Why a break was held back, phrased the way the heads-up badge says it.</summary>
public enum SuppressionReason
{
    [RawValue("microphone")] Microphone,
    [RawValue("screenCapture")] ScreenCapture,
    [RawValue("fullscreen")] Fullscreen,
}

public static class SuppressionReasonExtensions
{
    public static IReadOnlyList<SuppressionReason> AllCases => RawValues.AllCases<SuppressionReason>();

    public static string RawValue(this SuppressionReason reason) => RawValues.Of(reason);

    /// <summary>"break waited for your call"</summary>
    public static string Phrase(this SuppressionReason reason) => reason switch
    {
        SuppressionReason.Microphone => "your call",
        SuppressionReason.ScreenCapture => "your screen share",
        SuppressionReason.Fullscreen => "your fullscreen app",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };
}
