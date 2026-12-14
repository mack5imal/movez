using Movez.Core.Signals;
using static Movez.Core.Signals.FullscreenMonitor;

namespace Movez.Core.Tests.Signals;

/// <summary>
/// The port of <c>Tests/movezTests/FullscreenMonitorTests.swift</c>. The window-bounds rule is
/// ported whole, notch and all, so the Mac's cases run as they are; the shell's notification state,
/// Windows' first answer, has its own cases below them.
/// </summary>
public sealed class FullscreenMonitorTests
{
    private static readonly Bounds Laptop = new(0, 0, 1440, 900);
    private static readonly Bounds External = new(1440, 0, 2560, 1440);

    /// <summary>
    /// A 16-inch MacBook Pro's built-in panel: the frame includes the strip either side of the
    /// camera housing, and macOS puts native fullscreen content below it.
    /// </summary>
    private static readonly Bounds Notched = new(0, 0, 1728, 1117);
    private const double NotchInset = 32;
    private const string Own = "com.kylemack.movez";

    private static List<Screen> Screens(params Bounds[] frames) => frames.Select(frame => new Screen(frame)).ToList();

    private static HashSet<string> Set(params string[] names) => new(names, StringComparer.Ordinal);

    [Fact]
    public void testAWindowThatFillsAScreenIsFullscreen()
    {
        Assert.True(IsFullscreen(Laptop, Screens(Laptop, External)));
        Assert.True(IsFullscreen(External, Screens(Laptop, External)));
    }

    [Fact]
    public void testAWindowShortOfTheMenuBarIsNotFullscreen()
    {
        var windowed = new Bounds(0, 25, 1440, 860);
        Assert.False(IsFullscreen(windowed, Screens(Laptop)));

        var almost = new Bounds(0, 0, 1440, 860);
        Assert.False(IsFullscreen(almost, Screens(Laptop)));
    }

    [Fact]
    public void testAPointOfToleranceIsAllowed()
    {
        var offByOne = new Bounds(0.5, -0.5, 1440.5, 899.5);
        Assert.True(IsFullscreen(offByOne, Screens(Laptop)));

        var offByTwo = new Bounds(2, 0, 1440, 900);
        Assert.False(IsFullscreen(offByTwo, Screens(Laptop)));
    }

    [Fact]
    public void testNoScreensMeansNoFullscreen()
    {
        Assert.False(IsFullscreen(Laptop, []));
    }

    [Fact]
    public void testAnExcludedAppNeverSuppresses()
    {
        static FullscreenReading Read(string bundleId, HashSet<string> exceptions) =>
            Reading(bundleId, Own, exceptions, () => [Laptop], () => Screens(Laptop));

        Assert.True(Read("com.apple.QuickTimePlayerX", Set("com.figma.Desktop")).IsFullscreen);
        Assert.False(Read("com.apple.QuickTimePlayerX", Set("com.apple.QuickTimePlayerX")).IsFullscreen);
        Assert.True(
            Read("com.apple.QuickTimePlayerX", Set("com.apple.QuickTimePlayerX")).BundleId == "com.apple.QuickTimePlayerX",
            "an excepted app is still reported, so the exceptions list can show it");
    }

    [Fact]
    public void testMovezNeverSuppressesItself()
    {
        var reading = Reading(Own, Own, Set(), () => [Laptop], () => Screens(Laptop));
        Assert.False(reading.IsFullscreen, "the overlay fills the screen, and must not suppress its own break");
    }

    [Fact]
    public void testAnUnnamedAppIsJudgedByItsWindows()
    {
        var reading = Reading(null, Own, Set(), () => [External], () => Screens(Laptop, External));
        Assert.True(reading.IsFullscreen);
    }

    // The notch

    /// <summary>
    /// A native fullscreen window on a notched panel sits inside the safe area, 32 pt short of the
    /// frame at the top. Matched against the whole frame only, it never counted.
    /// </summary>
    [Fact]
    public void testAFullscreenWindowBelowTheNotchIsFullscreen()
    {
        var panel = new Screen(Notched, NotchInset);
        var belowNotch = new Bounds(0, 32, 1728, 1085);
        Assert.True(IsFullscreen(belowNotch, [panel]));
        Assert.True(
            IsFullscreen(Notched, [panel]),
            "a window drawn over the notch (the 'scale to fit below camera' setting off) still counts");
    }

    [Fact]
    public void testTheSafeAreaIsOnlyAllowedOnANotchedScreen()
    {
        var belowNotch = new Bounds(0, 32, 1728, 1085);
        Assert.False(IsFullscreen(belowNotch, Screens(Notched)), "a screen with no inset has no safe-area rect to match");
    }

    /// <summary>
    /// A zoomed window on the notched panel starts under the menu bar, which is taller than the
    /// camera housing, so it is still not mistaken for fullscreen.
    /// </summary>
    [Fact]
    public void testAZoomedWindowOnANotchedScreenIsNotFullscreen()
    {
        var panel = new Screen(Notched, NotchInset);
        var zoomed = new Bounds(0, 38, 1728, 1079);
        Assert.False(IsFullscreen(zoomed, [panel]));
    }

    [Fact]
    public void testTheNotchIsReadPerScreen()
    {
        var panel = new Screen(Notched, NotchInset);
        var monitor = new Screen(new Bounds(1728, 0, 2560, 1440));
        var belowNotch = new Bounds(0, 32, 1728, 1085);
        var shortExternal = new Bounds(1728, 32, 2560, 1408);
        var reading = Reading("com.apple.Keynote", Own, Set(), () => [belowNotch], () => [panel, monitor]);
        Assert.True(reading.IsFullscreen);
        Assert.False(IsFullscreen(shortExternal, [panel, monitor]));
    }

    // The shell's notification state (Windows only)

    [Theory]
    [InlineData(NotificationState.Busy, true)]
    [InlineData(NotificationState.RunningD3DFullScreen, true)]
    [InlineData(NotificationState.PresentationMode, true)]
    [InlineData(NotificationState.AcceptsNotifications, false)]
    [InlineData(NotificationState.QuietTime, false)]
    [InlineData(NotificationState.NotPresent, false)]
    [InlineData(NotificationState.App, false)]
    public void testTheShellsBusyStatesAreFullscreen(NotificationState state, bool fullscreen)
    {
        var reading = Reading("POWERPNT", "Movez", Set(), () => [], () => Screens(Laptop), () => state);
        Assert.Equal(fullscreen, reading.IsFullscreen);
        Assert.Equal("POWERPNT", reading.BundleId);
    }

    [Fact]
    public void testAnExceptionOutranksTheShellAndIgnoresCase()
    {
        var reading = Reading("POWERPNT", "Movez", Set("powerpnt"), () => [Laptop], () => Screens(Laptop), () => NotificationState.PresentationMode);
        Assert.False(reading.IsFullscreen);
        Assert.False(Reading("movez", "Movez", Set(), () => [Laptop], () => Screens(Laptop), () => NotificationState.Busy).IsFullscreen);
    }

    /// <summary>The windows are only read when the shell says no: they are the expensive half.</summary>
    [Fact]
    public void testTheWindowsAreReadOnlyWhenTheShellSaysNo()
    {
        var reads = 0;
        IReadOnlyList<Bounds> Windows()
        {
            reads += 1;
            return [Laptop];
        }
        Assert.True(Reading("vlc", "Movez", Set(), Windows, () => Screens(Laptop), () => NotificationState.Busy).IsFullscreen);
        Assert.Equal(0, reads);
        Assert.True(Reading("vlc", "Movez", Set(), Windows, () => Screens(Laptop), () => NotificationState.AcceptsNotifications).IsFullscreen);
        Assert.Equal(1, reads);
    }

    [Fact]
    public void testTheMonitorReportsNoneWithNoForegroundApp()
    {
        var monitor = new FullscreenMonitor("Movez", () => null, () => NotificationState.Busy, () => [Laptop], () => Screens(Laptop));
        Assert.Equal(FullscreenReading.None, monitor.Reading(Set()));
    }
}
