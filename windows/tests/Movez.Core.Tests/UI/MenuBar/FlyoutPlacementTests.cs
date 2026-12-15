using Movez.Core.UI;
using Movez.Core.UI.MenuBar;

namespace Movez.Core.Tests.UI.MenuBar;

/// <summary>
/// Where the tray flyout opens (DECISIONS 116). Windows only: the Mac's dropdown is placed by
/// AppKit, so there is no Swift test to port.
/// </summary>
public sealed class FlyoutPlacementTests
{
    /// <summary>A 1920x1080 display at 100% with a 48-pixel taskbar along the bottom.</summary>
    private static readonly MonitorLayout BottomTaskbar = new(
        new ScreenRect(0, 0, 1920, 1080), new ScreenRect(0, 0, 1920, 1032), 96, IsPrimary: true);

    [Fact]
    public void testTheFlyoutSitsAboveABottomTaskbarCentredOnTheIcon()
    {
        var icon = new ScreenRect(1500, 1040, 24, 32);
        var frame = FlyoutPlacement.Place(icon, [BottomTaskbar], 300, 400);
        Assert.Equal(new ScreenRect(1362, 624, 300, 400), frame);
    }

    [Fact]
    public void testAnIconNearTheEdgeIsClampedIntoTheWorkArea()
    {
        var icon = new ScreenRect(1890, 1040, 24, 32);
        var frame = FlyoutPlacement.Place(icon, [BottomTaskbar], 300, 400);
        Assert.Equal(new ScreenRect(1612, 624, 300, 400), frame);
    }

    [Fact]
    public void testAnUnknownIconFallsBackToTheTaskbarCorner()
    {
        var frame = FlyoutPlacement.Place(null, [BottomTaskbar], 300, 400);
        Assert.Equal(new ScreenRect(1612, 624, 300, 400), frame);
    }

    [Fact]
    public void testTheSizeAndGapScaleWithTheDisplay()
    {
        var display = new MonitorLayout(new ScreenRect(0, 0, 2880, 1620), new ScreenRect(0, 0, 2880, 1548), 144, IsPrimary: true);
        var frame = FlyoutPlacement.Place(null, [display], 300, 400);
        Assert.Equal(new ScreenRect(2418, 936, 450, 600), frame);
    }

    [Fact]
    public void testTopLeftAndRightTaskbarsAreHonoured()
    {
        var top = new MonitorLayout(new ScreenRect(0, 0, 1920, 1080), new ScreenRect(0, 48, 1920, 1032), 96, IsPrimary: true);
        Assert.Equal(FlyoutPlacement.TaskbarEdge.Top, FlyoutPlacement.Edge(top));
        Assert.Equal(new ScreenRect(1362, 56, 300, 400), FlyoutPlacement.Place(new ScreenRect(1500, 8, 24, 32), [top], 300, 400));
        Assert.Equal(new ScreenRect(1612, 56, 300, 400), FlyoutPlacement.Place(null, [top], 300, 400));

        var left = new MonitorLayout(new ScreenRect(0, 0, 1920, 1080), new ScreenRect(60, 0, 1860, 1080), 96, IsPrimary: true);
        Assert.Equal(FlyoutPlacement.TaskbarEdge.Left, FlyoutPlacement.Edge(left));
        Assert.Equal(new ScreenRect(68, 612, 300, 400), FlyoutPlacement.Place(new ScreenRect(10, 800, 32, 24), [left], 300, 400));

        var right = new MonitorLayout(new ScreenRect(0, 0, 1920, 1080), new ScreenRect(0, 0, 1860, 1080), 96, IsPrimary: true);
        Assert.Equal(FlyoutPlacement.TaskbarEdge.Right, FlyoutPlacement.Edge(right));
        Assert.Equal(new ScreenRect(1552, 612, 300, 400), FlyoutPlacement.Place(new ScreenRect(1880, 800, 32, 24), [right], 300, 400));
    }

    [Fact]
    public void testTheIconsDisplayIsChosenOverThePrimary()
    {
        var second = new MonitorLayout(new ScreenRect(1920, 0, 1280, 1024), new ScreenRect(1920, 0, 1280, 984), 96);
        var frame = FlyoutPlacement.Place(new ScreenRect(3100, 990, 24, 32), [BottomTaskbar, second], 300, 400);
        Assert.Equal(new ScreenRect(2892, 576, 300, 400), frame);
        Assert.Null(FlyoutPlacement.Place(null, [], 300, 400));
    }
}
