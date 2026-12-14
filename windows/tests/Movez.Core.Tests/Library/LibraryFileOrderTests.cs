using System.Text.Json;
using Movez.Core.App;
using Movez.Core.Library;

namespace Movez.Core.Tests.Library;

/// <summary>
/// Every builder walks the library in file order, so a loader that reordered, dropped or added a
/// movement would change the picks for every seed. This reads the ids straight from the JSON files,
/// with no loader in between, and holds both loaded libraries to them.
/// </summary>
public class LibraryFileOrderTests
{
    private static List<string> IdsInFile(string resource)
    {
        using var document = JsonDocument.Parse(MovezResources.ReadBytes(resource));
        return document.RootElement.GetProperty("movements").EnumerateArray()
            .Select(movement => movement.GetProperty("id").GetString()!)
            .ToList();
    }

    [Fact]
    public void TheMovementLibraryLoadsEveryIdInFileOrder()
    {
        var expected = IdsInFile(MovezResources.MovementLibrary);
        Assert.Equal(174, expected.Count);
        Assert.Equal(expected, TestLibraries.BundledMovement.Movements.Select(movement => movement.Id));
    }

    [Fact]
    public void TheStrengthLibraryLoadsEveryIdInFileOrder()
    {
        var expected = IdsInFile(MovezResources.StrengthLibrary);
        Assert.Equal(151, expected.Count);
        Assert.Equal(expected, TestLibraries.BundledStrength.Movements.Select(movement => movement.Id));
    }

    [Fact]
    public void TheResourceNamesAreTheLoadersNames()
    {
        Assert.Equal($"{LibraryLoader.ResourceName}.{LibraryLoader.ResourceExtension}", MovezResources.MovementLibrary);
        Assert.Equal($"{StrengthLibraryLoader.ResourceName}.{StrengthLibraryLoader.ResourceExtension}", MovezResources.StrengthLibrary);
    }
}
