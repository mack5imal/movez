using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.Tests.Debug;

/// <summary>The gallery is the reference page, so its samples have to be strips and discs a real surface draws (UI-11).</summary>
public sealed class GalleryTests
{
    [Fact]
    public void testTheStripSamplesHaveTheLengthsTheirLabelsSayAndUniqueIds()
    {
        var samples = GalleryView.StripSamples;
        Assert.Equal([3, 4, 5, 5], samples.Select(sample => sample.Items.Count));
        foreach (var sample in samples)
        {
            Assert.True(sample.Items.Select(item => item.Id).Distinct().Count() == sample.Items.Count, $"{sample.Label}: duplicate ids");
            Assert.True(sample.Label.StartsWith($"{sample.Items.Count} columns", StringComparison.Ordinal) || sample.AllAccent, sample.Label);
        }
    }

    [Fact]
    public void testTheSideSampleHalfFillsAPerSideBlock()
    {
        var sample = GalleryView.StripSamples.First(sample => sample.Label.Contains("/side", StringComparison.Ordinal));
        var current = sample.Items.First(item => item.State == StripItemState.Current);
        Assert.True(current.Name.Contains("/side", StringComparison.Ordinal), current.Name);
        Assert.Equal(0, current.SideIndex);
    }

    /// <summary>The small discs carry the numeral style their surface passes, not the scaled default.</summary>
    [Fact]
    public void testTheSmallDiscSamplesUseTheirSurfacesNumeralStyles()
    {
        Assert.Equal(MovezType.PanelDisc, GalleryView.PanelDiscSample.NumeralStyle);
        Assert.Equal(MovezType.MenuDisc, GalleryView.MenuDiscSample.NumeralStyle);
    }
}
