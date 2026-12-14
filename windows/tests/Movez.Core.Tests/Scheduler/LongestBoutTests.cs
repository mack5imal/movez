using Movez.Core.Scheduler;
using Movez.Core.Tests.App;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// "Longest sitting bout" on a day of skipped breaks. A skip leaves the bout running, and the bout
/// was measured only when it ended, so a morning of skips read "0 m" on exactly the day the number
/// mattered most (APP-5).
/// </summary>
public sealed class LongestBoutTests
{
    /// <summary>Sits from 9:00, skipping every heads-up, for three hours.</summary>
    private static void SkipAllMorning(CoordinatorHarness harness)
    {
        var end = harness.Now.AddSeconds(3 * 3600);
        while (harness.Now < end)
        {
            if (!harness.Run(state => state is SchedulerState.HeadsUp, limit: (end - harness.Now).TotalSeconds))
            {
                return;
            }
            harness.Run(4);
            harness.Coordinator.Inject(new SchedulerEvent.UserSkip());
        }
    }

    [Fact]
    public void testADayOfSkipsRecordsTheBoutThatIsStillRunning()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        var start = harness.Now;
        SkipAllMorning(harness);

        var longest = harness.History.Stats(harness.Now).LongestBoutSeconds;
        Assert.True(longest >= 2 * 3600, "three skips into a bout that began at 9:00");
        Assert.True(longest <= (int)(harness.Now - start).TotalSeconds);
    }

    /// <summary>The menu counts the bout in progress, so it is right between skips as well.</summary>
    [Fact]
    public void testTheMenuIncludesTheBoutInProgress()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        harness.Run(seconds: 30 * 60);
        var menu = new MenuBarViewModel(harness.Coordinator);
        Assert.Equal("Longest sitting bout 30 m", menu.State.LongestBout);
    }
}
