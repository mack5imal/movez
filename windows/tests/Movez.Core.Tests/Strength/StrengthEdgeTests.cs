namespace Movez.Core.Tests.Strength;

/// <summary>
/// The edges of a Strength day the polish pass checks end to end through the coordinator: a
/// bodyweight-only setup, a mode switch during the session kinds the other tests do not cover, a
/// relaunch part-way through the day, the four-strength-break day and the arm break.
/// </summary>
/// <remarks>
/// Every one of these drives the Swift <c>CoordinatorHarness</c> (the coordinator, its settings,
/// history and the mode table), none of which the port has yet: the coordinator arrives with the
/// coordinator phase and <c>StrengthModeBuilder</c> with the mode table. Until then each test is
/// here under its Swift name and skipped, so the map ties it to the place its port goes and the
/// skip shows in every test run; the port of the body is owed by the coordinator phase, which
/// removes the skip. The builders and the planner these tests reach through the coordinator are
/// already held to the Mac app by <see cref="StrengthSimulationPicksTests"/> and the other
/// strength tests.
/// </remarks>
public sealed class StrengthEdgeTests
{
    private const string NeedsTheCoordinator =
        "Drives CoordinatorHarness, which the port gains with the coordinator; ported there.";

    // Bodyweight only

    [Fact(Skip = NeedsTheCoordinator)]
    public void testABodyweightOnlySetupWithTheWallOffBuildsEveryBreakOfTheDay()
    {
    }

    // A switch during each kind of session

    [Fact(Skip = NeedsTheCoordinator)]
    public void testSwitchingDuringAnEndRangeBreakKeepsTheBreakOnScreen()
    {
    }

    [Fact(Skip = NeedsTheCoordinator)]
    public void testSwitchingDuringAStrengthMicroBreakKeepsItAndTheNextOneIsMovement()
    {
    }

    // Relaunch

    [Fact(Skip = NeedsTheCoordinator)]
    public void testARelaunchMidDayKeepsTheLetterAndTheCount()
    {
    }

    // Four strength breaks

    [Fact(Skip = NeedsTheCoordinator)]
    public void testAFourStrengthBreakDayServesFourStrengthBreaksThenEndRange()
    {
    }

    // Arm break

    [Fact(Skip = NeedsTheCoordinator)]
    public void testAFourBreakDaysFourthBreakIsTheTricepsArmBreak()
    {
    }

    [Fact(Skip = NeedsTheCoordinator)]
    public void testMoreArmsMakesAThreeBreakDaysThirdBreakTheArmBreak()
    {
    }

    [Fact(Skip = NeedsTheCoordinator)]
    public void testAMicroBreakAfterASwitchKnowsThePreviousOnesRegions()
    {
    }

    [Fact(Skip = NeedsTheCoordinator)]
    public void testAStrengthMicroBreakLeftPartWayRecordsOnlyWhatRan()
    {
    }
}
