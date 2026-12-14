using System.Text.Json;
using Movez.Core.App;

namespace Movez.Core.Tests.App;

/// <summary>
/// Proves the shared resources reach Movez.Core from the repo root. Until the library loader is
/// ported this is the only thing standing between a broken EmbeddedResource path and a build that
/// silently ships without its movements.
/// </summary>
public class MovezResourcesTests
{
    [Fact]
    public void BothLibrariesAreEmbeddedWithMovements()
    {
        foreach (var name in new[] { MovezResources.MovementLibrary, MovezResources.StrengthLibrary })
        {
            using var document = JsonDocument.Parse(MovezResources.ReadBytes(name));
            var movements = document.RootElement.GetProperty("movements");
            Assert.True(movements.GetArrayLength() > 0, $"{name} has no movements");
        }
    }

    [Fact]
    public void TheHealthAndSafetyNoticeIsEmbedded()
    {
        Assert.Contains("#", MovezResources.ReadText(MovezResources.HealthAndSafety), StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingResourceFailsLoudly()
    {
        Assert.Throws<FileNotFoundException>(() => MovezResources.Open("not-a-resource.json"));
    }
}
