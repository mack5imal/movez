namespace Movez.App.Tests.App;

/// <summary>
/// The app's entry point, checked on Windows CI. It only proves the exe's smoke path for now; the
/// surfaces bring their own tests as they are ported.
/// </summary>
public class ProgramTests
{
    [Fact]
    public void SmokeExitsCleanly()
    {
        Assert.Equal(0, Program.Main(["--smoke"]));
    }
}
