using Movez.Core.App;

namespace Movez.Core.Tests.App;

/// <summary>
/// The command-line switches the build is exercised through, and the library the core embeds.
/// Swift's font and chime checks are in the app's tests (<c>Movez.App.Tests.App.SmokeTests</c>),
/// since the fonts and the chimes are embedded in the app rather than the core.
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

    [Fact]
    public void testMovementLibraryIsBundled()
    {
        var size = MovezResources.ReadBytes(MovezResources.MovementLibrary).Length;
        Assert.True(size > 50_000, $"movement-library-v4.json is only {size} bytes");
    }

    /// <summary>
    /// The scripted smoke session's two halves are one-job runs too, and the session's first half
    /// keeps its data folder.
    /// </summary>
    [Fact]
    public void testSmokeSessionArgumentParsing()
    {
        var session = new LaunchArguments(["movez", "--smoke", "--data-dir", @"C:\scratch\smoke"]);
        Assert.True(session.Smoke);
        Assert.False(session.SmokeRelaunch);
        Assert.Equal(@"C:\scratch\smoke", session.DataDir);

        var relaunch = new LaunchArguments(["movez", "--smoke-relaunch", "--data-dir", @"C:\scratch\smoke", "--out", "smoke.log"]);
        Assert.True(relaunch.SmokeRelaunch);
        Assert.True(relaunch.IsHeadless);
        Assert.Equal("smoke.log", relaunch.Out);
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
