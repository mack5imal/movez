using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.Tests.UI;

/// <summary>
/// The type scale's numbers and the snapshot sizes, which need no font. The tests that resolve a
/// face or measure one are the app's <c>FontsTests</c>, run on Windows.
/// </summary>
public sealed class FontsTests
{
    [Fact]
    public void testTheDisplayStylesMatchTheHandoffSizes()
    {
        Assert.Equal(80, MovezType.OverlayName.Size);
        Assert.Equal(56, MovezType.OverlayNameSide.Size);
        Assert.Equal(28, MovezType.Instruction.Size);
        Assert.Equal(84, MovezType.DiscNumerals.Size);
        Assert.Equal(16, MovezType.DiscLabel.Size);
        Assert.Equal(20, MovezType.PanelTitle.Size);
        Assert.Equal(13, MovezType.PanelBody.Size);
        Assert.Equal(17, MovezType.PanelDisc.Size);
        Assert.Equal(13, MovezType.MenuRow.Size);
        Assert.Equal(14, MovezType.MenuTitle.Size);
        Assert.Equal(11, MovezType.SectionLabel.Size);
        Assert.Equal(84, MovezType.EndTitle.Size);
        Assert.True(MovezType.EyebrowOverlay.Uppercase);
        Assert.True(MovezType.SectionLabel.Uppercase);
    }

    [Fact]
    public void testEverySnapshotSurfaceHasASize()
    {
        foreach (var surface in SnapshotSurfaceExtensions.AllCases)
        {
            Assert.True(surface.Size().Width > 0, surface.RawValue());
            Assert.True(surface.Size().Height > 0, surface.RawValue());
        }
        Assert.Contains("gallery", SnapshotSurfaceExtensions.AllCases.Select(surface => surface.RawValue()));
    }

    /// <summary>The scale is the Mac's: 42 styles, named as Swift names them, in Swift's order.</summary>
    [Fact]
    public void testTheTypeScaleListsEveryStyleOnceInSwiftsOrder()
    {
        Assert.Equal(42, MovezType.All.Count);
        Assert.Equal(42, MovezType.All.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("eyebrowOverlay", MovezType.All[0].Name);
        Assert.Equal("settingsSub", MovezType.All[^1].Name);
        // The handoff writes tracking in em; the drawing needs points.
        Assert.Equal(1.8, MovezType.EyebrowOverlay.Tracking, 3);
        Assert.Equal(-2.8, MovezType.OverlayName.Tracking, 3);
        Assert.Equal(-3.36, MovezType.DiscNumerals.Tracking, 3);
    }
}
