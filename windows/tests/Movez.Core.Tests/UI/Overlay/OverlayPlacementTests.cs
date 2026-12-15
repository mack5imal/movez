using Movez.Core.UI;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Panels;

namespace Movez.Core.Tests.UI;

/// <summary>
/// Where the overlay's windows and the floating panels land on desks of several displays at mixed
/// DPI, with displays left of and above the primary one (negative coordinates) and a layout that
/// changes while a break is up. Windows-only tests: the Mac's placement is AppKit's, and its
/// hygiene harness is its evidence, as <c>Movez.exe --overlay-hygiene</c> is on Windows.
/// </summary>
public sealed class OverlayPlacementTests
{
    // Layouts, in physical pixels as Windows reports them under per-monitor DPI awareness.

    /// <summary>A 1920×1080 primary at 100% with a 48 px taskbar along its bottom.</summary>
    private static readonly MonitorLayout Primary100 = new(
        new ScreenRect(0, 0, 1920, 1080), new ScreenRect(0, 0, 1920, 1032), 96, IsPrimary: true);

    /// <summary>A 2560×1440 display at 150% to the left of the primary, so entirely at negative x.</summary>
    private static readonly MonitorLayout Left150 = new(
        new ScreenRect(-2560, -180, 2560, 1440), new ScreenRect(-2560, -180, 2560, 1440), 144);

    /// <summary>A 3840×2160 display at 200% above the primary, at negative y, with its taskbar at the top.</summary>
    private static readonly MonitorLayout Above200 = new(
        new ScreenRect(0, -2160, 3840, 2160), new ScreenRect(0, -2064, 3840, 2064), 192);

    private static readonly MonitorLayout[] TwoMonitors = [Primary100, Left150];

    private static readonly MonitorLayout[] ThreeMonitors = [Primary100, Left150, Above200];

    private static void AssertOneOverlayPerMonitorCoveringItsBounds(MonitorLayout[] monitors, OverlayPlacement.Placement placement)
    {
        Assert.Equal(monitors.Length, placement.Frames.Count);
        for (var index = 0; index < monitors.Length; index++)
        {
            var frame = placement.Frames[index];
            Assert.Equal(index, frame.MonitorIndex);
            Assert.Equal(monitors[index].Bounds, frame.Bounds);
            Assert.Equal(monitors[index].Dpi, frame.Dpi);
        }
        Assert.Equal(monitors.Length, placement.Frames.Select(frame => frame.MonitorIndex).Distinct().Count());
    }

    [Fact]
    public void testTwoMonitorsAtMixedDpiEachGetOneOverlayCoveringTheirBounds()
    {
        var placement = OverlayPlacement.Place(TwoMonitors, new ScreenPoint(500, 500));
        AssertOneOverlayPerMonitorCoveringItsBounds(TwoMonitors, placement);
        Assert.Equal(0, placement.ActiveIndex);
    }

    [Fact]
    public void testThreeMonitorsAt100And150And200PercentEachGetOneOverlayCoveringTheirBounds()
    {
        var placement = OverlayPlacement.Place(ThreeMonitors, new ScreenPoint(1000, -1000));
        AssertOneOverlayPerMonitorCoveringItsBounds(ThreeMonitors, placement);
        Assert.True(placement.ActiveIndex == 2, "the pointer is on the display above the primary");
        Assert.Equal(Above200.Bounds, placement.Active?.Bounds);
    }

    [Fact]
    public void testTheOverlayCoversTheTaskbarToo()
    {
        var placement = OverlayPlacement.Place([Primary100], new ScreenPoint(10, 10));
        Assert.Equal(new ScreenRect(0, 0, 1920, 1080), placement.Frames[0].Bounds);
        Assert.NotEqual(Primary100.WorkArea, placement.Frames[0].Bounds);
    }

    [Fact]
    public void testThePointerAtNegativeCoordinatesPicksTheDisplayItIsOn()
    {
        var placement = OverlayPlacement.Place(ThreeMonitors, new ScreenPoint(-1, -180));
        Assert.Equal(1, placement.ActiveIndex);
    }

    [Fact]
    public void testAPointerOnAnEdgeBelongsToTheDisplayBeyondIt()
    {
        // x = 0 is the primary's left edge and one past the left display's right edge.
        Assert.Equal(0, OverlayPlacement.Place(TwoMonitors, new ScreenPoint(0, 100)).ActiveIndex);
        Assert.Equal(1, OverlayPlacement.Place(TwoMonitors, new ScreenPoint(-0.5, 100)).ActiveIndex);
    }

    [Fact]
    public void testAPointerOffEveryDisplayFallsBackToThePrimary()
    {
        // Listed with the primary last, so "first" and "primary" disagree.
        MonitorLayout[] monitors = [Left150, Above200, Primary100];
        var placement = OverlayPlacement.Place(monitors, new ScreenPoint(99_999, 99_999));
        Assert.Equal(2, placement.ActiveIndex);
    }

    [Fact]
    public void testWithNoPrimaryFlagTheFirstDisplayIsTheFallback()
    {
        MonitorLayout[] monitors = [Left150, Above200];
        Assert.Equal(0, OverlayPlacement.Place(monitors, new ScreenPoint(99_999, 99_999)).ActiveIndex);
    }

    [Fact]
    public void testNoDisplayMeansNoOverlayAndNoActiveWindow()
    {
        var placement = OverlayPlacement.Place([], new ScreenPoint(0, 0));
        Assert.Empty(placement.Frames);
        Assert.Equal(-1, placement.ActiveIndex);
        Assert.Null(placement.Active);
    }

    [Fact]
    public void testUnpluggingADisplayWhileShownLeavesNoOverlayBehind()
    {
        var shown = OverlayPlacement.Place(ThreeMonitors, new ScreenPoint(1000, -1000));
        Assert.True(OverlayPlacement.Fits(shown, ThreeMonitors));

        // The display above, which held the pointer, goes away; Windows moves the pointer onto the
        // primary.
        Assert.False(OverlayPlacement.Fits(shown, TwoMonitors), "a display went away, so the overlay is rebuilt");
        var rebuilt = OverlayPlacement.Place(TwoMonitors, new ScreenPoint(1000, 0));
        AssertOneOverlayPerMonitorCoveringItsBounds(TwoMonitors, rebuilt);
        Assert.Equal(0, rebuilt.ActiveIndex);
        Assert.DoesNotContain(rebuilt.Frames, frame => frame.Bounds == Above200.Bounds);
    }

    [Fact]
    public void testPluggingInADisplayWhileShownGivesItItsOwnCopyOfTheBreak()
    {
        var shown = OverlayPlacement.Place([Primary100], new ScreenPoint(10, 10));
        Assert.False(OverlayPlacement.Fits(shown, TwoMonitors));
        var rebuilt = OverlayPlacement.Place(TwoMonitors, new ScreenPoint(10, 10));
        AssertOneOverlayPerMonitorCoveringItsBounds(TwoMonitors, rebuilt);
    }

    [Fact]
    public void testChangingADisplaysScaleWhileShownRebuildsTheOverlay()
    {
        var shown = OverlayPlacement.Place(TwoMonitors, new ScreenPoint(10, 10));
        // The left display goes from 150% to 125%: same bounds, different DPI.
        var rescaled = Left150 with { Dpi = 120 };
        MonitorLayout[] changed = [Primary100, rescaled];
        Assert.False(OverlayPlacement.Fits(shown, changed), "a window drawn at the old DPI would be blurred or mis-sized");
        AssertOneOverlayPerMonitorCoveringItsBounds(changed, OverlayPlacement.Place(changed, new ScreenPoint(10, 10)));
    }

    [Fact]
    public void testANotificationThatChangedNothingNeedsNoRebuild()
    {
        var shown = OverlayPlacement.Place(ThreeMonitors, new ScreenPoint(10, 10));
        MonitorLayout[] same = [Primary100, Left150, Above200];
        Assert.True(OverlayPlacement.Fits(shown, same));
    }

    // The panels on the same desks.

    [Fact]
    public void testAPanelOnA150PercentDisplaySitsTopCentreInPhysicalPixels()
    {
        var frame = PanelPlacement.PanelFrame(new MovezSize(400, 140), Left150.WorkArea, Left150.Scale);
        Assert.Equal(600, frame.Width);
        Assert.Equal(210, frame.Height);
        Assert.Equal(Left150.WorkArea.MidX, frame.MidX);
        Assert.Equal(Left150.WorkArea.MinY + 18, frame.MinY);
        Assert.True(frame.MinX < 0, "the display is left of the primary, so the panel is at negative x");
    }

    [Fact]
    public void testTheToastOnA200PercentDisplayBelowATopTaskbarKeepsItsInsets()
    {
        var frame = PanelPlacement.ToastFrame(new MovezSize(380, 64), Above200.WorkArea, Above200.Scale);
        Assert.Equal(Above200.WorkArea.MaxX - 40, frame.MaxX);
        Assert.Equal(Above200.WorkArea.MinY + 24, frame.MinY);
        Assert.Equal(new ScreenRect(3040, -2040, 760, 128), frame);
    }

    [Fact]
    public void testTheShadowMarginScalesWithTheDisplay()
    {
        var shell = PanelPlacement.PanelFrame(new MovezSize(400, 140), Above200.WorkArea, Above200.Scale);
        var window = PanelPlacement.WindowFrame(shell, Above200.Scale);
        Assert.Equal(shell.Width + 176, window.Width);
        Assert.Equal(shell, PanelPlacement.ShellFrame(window, Above200.Scale));
    }

    [Fact]
    public void testPanelEdgesAreWholePixelsAt125Percent()
    {
        // 401 DIP at 1.25 is 501.25 px, and an odd width centred on an even one lands on a half.
        var frame = PanelPlacement.PanelFrame(new MovezSize(401, 141), new ScreenRect(0, 0, 1920, 1032), 1.25);
        Assert.Equal(Math.Round(frame.MinX), frame.MinX);
        Assert.Equal(Math.Round(frame.MinY), frame.MinY);
        Assert.Equal(Math.Round(frame.Width), frame.Width);
        Assert.Equal(Math.Round(frame.Height), frame.Height);
    }

    [Fact]
    public void testThePanelGoesOnTheDisplayWithThePointer()
    {
        var active = PanelPlacement.ActiveScreen(ThreeMonitors, Primary100, new ScreenPoint(-100, 0));
        Assert.Equal(Left150, active);
        Assert.Equal(Primary100, PanelPlacement.ActiveScreen(ThreeMonitors, Primary100, new ScreenPoint(99_999, 0)));
    }
}
