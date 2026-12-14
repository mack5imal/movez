using Movez.Core.App;

namespace Movez.Core.Tests.App;

/// <summary>
/// The command-line switches the build is exercised through. Swift's other smoke tests check the
/// app bundle's fonts, chimes and library; on Windows those are the resource tests.
/// </summary>
public sealed class SmokeTests
{
    [Fact]
    public void testLaunchArgumentParsing()
    {
        var arguments = new LaunchArguments(["movez", "--snapshot", "gallery", "--out", "/tmp/a.png"]);
        Assert.Equal("gallery", arguments.Snapshot);
        Assert.Equal("/tmp/a.png", arguments.Out);
        Assert.False(arguments.Smoke);
        Assert.True(arguments.IsHeadless);
        Assert.True(new LaunchArguments(["movez", "--smoke"]).Smoke);
        Assert.False(new LaunchArguments(["movez"]).IsHeadless);
    }

    /// <summary>
    /// The two switches only Windows has: <c>--data-dir</c>, in either spelling, moves the data
    /// files without making the run head-less, and <c>--ci-probe</c> is a one-job run like the others.
    /// </summary>
    [Fact]
    public void testWindowsLaunchArgumentParsing()
    {
        var separate = new LaunchArguments(["movez", "--data-dir", @"C:\scratch\movez"]);
        Assert.Equal(@"C:\scratch\movez", separate.DataDir);
        Assert.False(separate.IsHeadless);
        Assert.False(separate.CiProbe);

        var joined = new LaunchArguments(["movez", @"--data-dir=C:\scratch\movez"]);
        Assert.Equal(@"C:\scratch\movez", joined.DataDir);
        Assert.False(joined.IsHeadless);

        Assert.Null(new LaunchArguments(["movez"]).DataDir);

        var probe = new LaunchArguments(["movez", "--ci-probe"]);
        Assert.True(probe.CiProbe);
        Assert.True(probe.IsHeadless);
        Assert.Null(probe.DataDir);

        var fontCheck = new LaunchArguments(["movez", "--font-check"]);
        Assert.True(fontCheck.FontCheck);
        Assert.True(fontCheck.IsHeadless);
    }
}
