using System.IO;

namespace Movez.App.Tests.App;

/// <summary>
/// One Movez per data folder (DECISIONS 118): a second claim on a folder fails and wakes the
/// first, and a claim on another folder is its own. Every folder here is a scratch one, so the
/// real app's name is never claimed.
/// </summary>
public sealed class SingleInstanceTests
{
    [Fact]
    public void testASecondClaimOnTheSameFolderFailsAndAsksTheFirstToOpen()
    {
        var folder = Path.Combine(Path.GetTempPath(), "movez-single-" + Guid.NewGuid().ToString("N"));
        using var first = SingleInstance.Acquire(folder);
        Assert.NotNull(first);
        using var asked = new ManualResetEventSlim();
        first.Listen(asked.Set);

        Assert.Null(SingleInstance.Acquire(folder));
        Assert.True(asked.Wait(TimeSpan.FromSeconds(5)), "the first instance was never asked to open its flyout");

        using var other = SingleInstance.Acquire(folder + "-other");
        Assert.NotNull(other);
    }

    [Fact]
    public void testTheNameFollowsTheFolderNotItsSpelling()
    {
        var folder = Path.Combine(Path.GetTempPath(), "movez-name");
        Assert.Equal(SingleInstance.MutexName(folder), SingleInstance.MutexName(folder.ToUpperInvariant() + Path.DirectorySeparatorChar));
        Assert.NotEqual(SingleInstance.MutexName(folder), SingleInstance.MutexName(null));
        Assert.Equal(@"Local\Movez.default", SingleInstance.MutexName(null));
        Assert.StartsWith(@"Local\Movez.", SingleInstance.EventName(folder), StringComparison.Ordinal);
    }
}
