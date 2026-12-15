using Movez.Core.App;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.App;

/// <summary>
/// The coordinator ticks every 2 s for as long as the app runs, so a tick that allocates freely
/// keeps the collector waking an idle PC all day. This is the port's own check, with no Swift
/// counterpart: a tick while sitting, including the heartbeat persist that falls on some of them,
/// allocates less than 64 KB.
/// </summary>
public sealed class TickAllocationTests
{
    private const long Budget = 64 * 1024;

    [Fact]
    public void testOneTickAllocatesLessThan64KB()
    {
        var harness = new CoordinatorHarness(workingHours: WorkingHours.AlwaysOn);
        // The first ticks fill the preview cache and the library's lazy indexes; the budget is
        // for the ticks after that, which are all the app ever runs.
        harness.Run(60);
        Assert.True(harness.State.IsSitting(), $"got {harness.State}");

        long worst = 0;
        for (var tick = 0; tick < 150; tick++)
        {
            harness.Clock.Advance(AppCoordinator.TickSeconds);
            var before = GC.GetAllocatedBytesForCurrentThread();
            harness.Coordinator.Tick();
            worst = Math.Max(worst, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(harness.State.IsSitting(), $"got {harness.State}");
        Assert.True(worst < Budget, $"the worst tick allocated {worst} bytes");
    }
}
