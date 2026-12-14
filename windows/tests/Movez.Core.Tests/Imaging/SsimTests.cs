using System.Security.Cryptography;
using System.Text.Json;
using Movez.Core.Imaging;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Imaging;

/// <summary>
/// Holds the screen comparison to S5's definition. The reference scores come from scikit-image,
/// written by windows/scripts/ssim_reference.py into Fixtures/ssim-reference.json beside the picture
/// pairs it drew; this implementation must agree with each to within 1e-4. These tests have no
/// Swift twin: the Mac app has no comparer.
/// </summary>
public class SsimTests
{
    private const double Tolerance = 1e-4;

    private static string FixturesDirectory =>
        Path.Combine(RoutineTestSupport.RepoRoot, "windows", "tests", "Movez.Core.Tests", "Imaging", "Fixtures");

    public static TheoryData<string> PairNames()
    {
        var names = new TheoryData<string>();
        foreach (var pair in ReferencePairs())
        {
            names.Add(pair.GetProperty("name").GetString()!);
        }
        return names;
    }

    [Fact]
    public void testIdenticalImagesScoreOne()
    {
        var image = Png.Read(Path.Combine(FixturesDirectory, "ssim-pairs", "jitter-b.png"));
        var copy = new RgbaImage(image.Width, image.Height, (byte[])image.Pixels.Clone());

        var result = Ssim.Compute(image, copy);

        Assert.Equal(1.0, result.Mean, 12);
        Assert.Equal(image.Width - 10, result.MapWidth);
        Assert.Equal(image.Height - 10, result.MapHeight);
        Assert.All(result.Map, value => Assert.Equal(1f, value));
        Assert.Equal(0.0, Ssim.MeanAbsoluteRgbDifference(image, copy));
    }

    [Theory]
    [MemberData(nameof(PairNames))]
    public void testAgreesWithScikitImage(string name)
    {
        var pair = ReferencePairs().Single(p => p.GetProperty("name").GetString() == name);
        var a = Png.Read(Path.Combine(FixturesDirectory, "ssim-pairs", pair.GetProperty("a").GetString()!));
        var b = Png.Read(Path.Combine(FixturesDirectory, "ssim-pairs", pair.GetProperty("b").GetString()!));
        var expected = pair.GetProperty("ssim").GetDouble();

        var actual = Ssim.Score(a, b);

        Assert.True(Math.Abs(actual - expected) <= Tolerance, $"{name}: C# {actual:F6}, scikit-image {expected:F6}");
    }

    [Theory]
    [MemberData(nameof(PairNames))]
    public void testDecoderReadsEveryRowFilter(string name)
    {
        // The pairs were written with rows cycling through all five PNG filters, in RGB and RGBA,
        // split over two IDAT chunks; the hashes are of the RGBA bytes scikit-image read back.
        var pair = ReferencePairs().Single(p => p.GetProperty("name").GetString() == name);
        foreach (var side in new[] { "a", "b" })
        {
            var image = Png.Read(Path.Combine(FixturesDirectory, "ssim-pairs", pair.GetProperty(side).GetString()!));
            var hash = Convert.ToHexStringLower(SHA256.HashData(image.Pixels));
            Assert.Equal(pair.GetProperty(side + "RgbaSha256").GetString(), hash);
        }
    }

    [Fact]
    public void testEncoderRoundTrips()
    {
        var image = Png.Read(Path.Combine(FixturesDirectory, "ssim-pairs", "noise-b.png"));

        var again = Png.Decode(Png.Encode(image));

        Assert.Equal(image.Width, again.Width);
        Assert.Equal(image.Height, again.Height);
        Assert.Equal(image.Pixels, again.Pixels);
    }

    [Fact]
    public void testDifferentSizesAreRefused()
    {
        var a = new RgbaImage(20, 20, 255, 255, 255);
        var b = new RgbaImage(21, 20, 255, 255, 255);

        Assert.Throws<ArgumentException>(() => Ssim.Compute(a, b));
        Assert.Throws<ArgumentException>(() => Ssim.MeanAbsoluteRgbDifference(a, b));
    }

    [Fact]
    public void testMeanAbsoluteRgbDifferenceIgnoresAlpha()
    {
        var a = new RgbaImage(12, 12, 10, 20, 30, 255);
        var b = new RgbaImage(12, 12, 13, 26, 30, 0);

        Assert.Equal(3.0, Ssim.MeanAbsoluteRgbDifference(a, b), 12);
    }

    [Fact]
    public void testTheBarIsSFivesBar()
    {
        Assert.Equal(0.95, Ssim.PassBar);
    }

    private static List<JsonElement> ReferencePairs()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(FixturesDirectory, "ssim-reference.json")));
        return document.RootElement.GetProperty("pairs").EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
