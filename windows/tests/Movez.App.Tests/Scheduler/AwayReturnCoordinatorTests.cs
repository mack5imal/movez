using Movez.App.Audio;
using Movez.Core.Scheduler;

namespace Movez.App.Tests.Scheduler;

/// <summary>
/// The part of Swift's <c>AwayReturnCoordinatorTests</c> that looks for the toast chime in what the
/// app carries. The rest of the class is the core's, in
/// <c>Movez.Core.Tests.Scheduler.AwayReturnCoordinatorTests</c>.
/// </summary>
public sealed class AwayReturnCoordinatorTests
{
    [Fact]
    public void testTheToastChimeShipsWithTheApp()
    {
        Assert.NotNull(WindowsChimes.Bytes(Chime.Toast));
    }
}
