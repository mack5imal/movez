using Movez.App.Audio;
using Movez.Core.Scheduler;

namespace Movez.App.Tests.Overlay;

/// <summary>
/// The part of Swift's <c>OverlayViewModelTests</c> that needs the real chime player, which only the
/// app ships. The rest of the class is the core's, in <c>Movez.Core.Tests.UI.OverlayViewModelTests</c>.
/// </summary>
public sealed class OverlayViewModelTests
{
    [Fact]
    public void testTheRealPlayerLoadsAllThreeChimes()
    {
        using var player = new WindowsChimes();
        Assert.Equal(ChimeExtensions.AllCases.Count, player.LoadedChimes);
    }
}
