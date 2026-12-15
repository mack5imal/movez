using Movez.App.Notice;

namespace Movez.App.Tests.Overlay;

/// <summary>
/// The part of Swift's <c>OverlayTimingTests</c> about the notice window, whose view is WPF. The rest
/// of the class is the core's, in <c>Movez.Core.Tests.UI.OverlayTimingTests</c>.
/// </summary>
public sealed class OverlayTimingTests
{
    [Fact]
    public void testTheNoticeFitsAShortDisplay()
    {
        Assert.Equal(760, NoticeScreen.HeightFitting(1079));
        // A 1280 × 720 scaling keeps its footer on screen.
        Assert.Equal(640, NoticeScreen.HeightFitting(680));
        Assert.Equal(760, NoticeScreen.HeightFitting(null));
    }
}
