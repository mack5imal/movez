namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// "Longest sitting bout" on a day of skipped breaks. A skip leaves the bout running, and the bout
/// was measured only when it ended, so a morning of skips read "0 m" on exactly the day the number
/// mattered most (APP-5).
/// </summary>
/// <remarks>
/// Both tests drive the Swift <c>CoordinatorHarness</c> (history stats and the menu's view model),
/// which the port gains with the coordinator. Until then each is here under its Swift name and
/// skipped, so the map ties it to the place its port goes; the coordinator phase ports the bodies
/// and removes the skips. The scheduler's own share, the bout a skip leaves running, is replayed
/// by <see cref="TimelineReplayTests"/>.
/// </remarks>
public sealed class LongestBoutTests
{
    private const string NeedsTheCoordinator =
        "Drives CoordinatorHarness, which the port gains with the coordinator; ported there.";

    [Fact(Skip = NeedsTheCoordinator)]
    public void testADayOfSkipsRecordsTheBoutThatIsStillRunning()
    {
    }

    [Fact(Skip = NeedsTheCoordinator)]
    public void testTheMenuIncludesTheBoutInProgress()
    {
    }
}
