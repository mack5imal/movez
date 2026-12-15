using System.IO;
using System.Reflection;
using Movez.App.Debug;
using Movez.App.DesignSystem;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Tests.Debug;

/// <summary>
/// The offscreen renderer: the Mac's surface list in the Mac's order, pictures at the Mac's pixel
/// size, and a view for every surface.
/// </summary>
public sealed class SnapshotRendererTests
{
    [Fact]
    public void testListPrintsEverySurfaceInTheMacsOrder()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, SnapshotRenderer.RunCli("list", null, output, error));
        var names = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(66, names.Length);
        Assert.Equal("gallery", names[0]);
        Assert.Equal("notice-read", names[^1]);
    }

    [Fact]
    public void testTheGalleryRendersAtTheMacsPixelSize() => Wpf.Run(() =>
    {
        var bitmap = SnapshotRenderer.Render(SnapshotSurface.Gallery);
        Assert.NotNull(bitmap);
        Assert.Equal(2800, bitmap.PixelWidth);
        Assert.Equal(5800, bitmap.PixelHeight);
        Assert.Equal(192, bitmap.DpiX);
    });

    /// <summary>
    /// Every surface has its WPF view now, so none is skipped; an unknown name still fails with the
    /// Mac's exit code.
    /// </summary>
    [Fact]
    public void testEverySurfaceHasAViewAndAnUnknownOneFails() => Wpf.Run(() =>
    {
        foreach (var surface in SnapshotSurfaceExtensions.AllCases)
        {
            Assert.True(SnapshotRenderer.FixtureView(surface) is not null, $"{surface.RawValue()} has no view");
        }
        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(2, SnapshotRenderer.RunCli("no-such-surface", null, output, error));
        Assert.Contains("Unknown surface", error.ToString(), StringComparison.Ordinal);
    });

    /// <summary>Every token the core declares is a resource under its Swift name, for XAML to bind to.</summary>
    [Fact]
    public void testEveryTokenIsAResourceUnderItsSwiftName() => Wpf.Run(() =>
    {
        var resources = TokenBrushes.Resources;
        foreach (var field in typeof(Tokens).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => !field.Name.EndsWith("Alpha", StringComparison.Ordinal)))
        {
            Assert.True(resources.Contains(TokenBrushes.SwiftName(field.Name)), field.Name);
        }
        foreach (var nested in typeof(Tokens).GetNestedTypes(BindingFlags.Public))
        {
            foreach (var field in nested.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                Assert.True(resources.Contains($"{nested.Name}.{TokenBrushes.SwiftName(field.Name)}"), $"{nested.Name}.{field.Name}");
            }
        }
    });
}
