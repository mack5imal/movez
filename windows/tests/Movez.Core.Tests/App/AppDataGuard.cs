using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Movez.Core.App;

namespace Movez.Core.Tests.App;

/// <summary>
/// Installed before any test runs: from then on, resolving the user's real application data
/// folder throws, so a test that forgets to pass a temporary folder fails on the spot instead of
/// writing into the real <c>%APPDATA%\Movez</c>, as the Mac tests never touch the real
/// Application Support.
/// </summary>
internal static class AppDataGuard
{
    public const string Refusal = "A test resolved the real application data folder";

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries",
        Justification = "The test assembly is not a library: the guard must be in place before the first test runs.")]
    internal static void Install() =>
        MovezPaths.RealApplicationDataGuard = root =>
            throw new InvalidOperationException($"{Refusal} ({root}). Tests must pass a temporary folder.");
}

/// <summary>The guard itself: the real folder is refused, and a temporary one is not.</summary>
public class AppDataGuardTests
{
    [Fact]
    public void testNoTestCanResolveTheRealAppDataFolder()
    {
        var error = Assert.Throws<InvalidOperationException>(() => MovezPaths.ApplicationSupportDirectory());
        Assert.StartsWith(AppDataGuard.Refusal, error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => MovezPaths.DataDirectory());
        Assert.Throws<InvalidOperationException>(() => Launch.OpenStores());
    }

    [Fact]
    public void testATemporaryFolderIsAllowed()
    {
        var root = Path.Combine(Path.GetTempPath(), $"movez-guard-{Guid.NewGuid():N}");
        try
        {
            Assert.Equal(Path.Combine(root, MovezPaths.FolderName), MovezPaths.ApplicationSupportDirectory(root));
            var dataDir = Path.Combine(root, "elsewhere");
            Assert.Equal(dataDir, MovezPaths.DataDirectory(dataDir));
            Assert.True(Directory.Exists(dataDir));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void testTheDataDirArgumentIsRead()
    {
        Assert.Equal("C:\\scratch", MovezPaths.DataDirArgument(["--smoke", "--data-dir", "C:\\scratch"]));
        Assert.Equal("D:\\x", MovezPaths.DataDirArgument(["--data-dir=D:\\x"]));
        Assert.Null(MovezPaths.DataDirArgument(["--smoke"]));
        Assert.Null(MovezPaths.DataDirArgument(["--data-dir"]));
    }
}
