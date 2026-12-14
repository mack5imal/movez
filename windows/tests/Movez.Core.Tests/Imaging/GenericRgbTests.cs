using Movez.Core.Imaging;

namespace Movez.Core.Tests.Imaging;

/// <summary>
/// The sRGB to Generic RGB conversion the Windows snapshots paint with. The expected bytes are what
/// the Mac's own gallery snapshot stores for the same token colours (read from its swatches), so a
/// token painted on Windows lands on the Mac's byte, give or take the one-step rounding difference
/// between ColorSync's 16-bit pipeline and doubles.
/// </summary>
public class GenericRgbTests
{
    [Theory]
    [InlineData(127, 200, 183, 110, 190, 168)] // accent
    [InlineData(230, 241, 238, 224, 238, 234)] // text
    [InlineData(169, 195, 192, 153, 183, 179)] // text-2
    [InlineData(90, 122, 134, 73, 103, 115)] // text-3
    [InlineData(226, 164, 95, 218, 147, 77)] // warn
    [InlineData(18, 40, 58, 15, 30, 44)] // panel solid
    [InlineData(8, 22, 31, 9, 17, 23)] // ink
    public void testTokensLandOnTheMacSnapshotBytes(int r, int g, int b, int macR, int macG, int macB)
    {
        var (gr, gg, gb) = GenericRgb.FromSrgb(r / 255.0, g / 255.0, b / 255.0);

        Assert.InRange(Math.Round(gr * 255) - macR, -1, 1);
        Assert.InRange(Math.Round(gg * 255) - macG, -1, 1);
        Assert.InRange(Math.Round(gb * 255) - macB, -1, 1);
    }

    [Fact]
    public void testBlackAndWhiteAreFixed()
    {
        Assert.Equal((0.0, 0.0, 0.0), GenericRgb.FromSrgb(0, 0, 0));
        var (r, g, b) = GenericRgb.FromSrgb(1, 1, 1);
        Assert.Equal(1.0, r, 3);
        Assert.Equal(1.0, g, 3);
        Assert.Equal(1.0, b, 3);
    }
}
