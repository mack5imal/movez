using Movez.App.Signals;

namespace Movez.App.Tests.Signals;

/// <summary>
/// The Windows half of <c>MicrophoneMonitorTests.swift</c>: the real reads. The decision's tests
/// run on the Mac in Movez.Core.Tests.
/// </summary>
public class MicrophoneMonitorTests
{
    /// <summary>
    /// The real consent-store and Core Audio reads run without a prompt and without crashing. What
    /// they return depends on the machine; a CI runner has no microphone, so its session list is
    /// empty, but it must be readable.
    /// </summary>
    [Fact]
    public void testTheRealMonitorReads()
    {
        _ = WindowsSignals.Microphone().IsInUse();
        _ = WindowsSignals.Microphone().ConsentStoreInUse();
        Assert.NotNull(CoreAudioSessions.CaptureSessions());
    }
}
