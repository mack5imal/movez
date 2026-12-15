using System.Windows.Media;
using Movez.App.Audio;
using Movez.App.DesignSystem;
using Movez.Core.Scheduler;

namespace Movez.App.Tests.App;

/// <summary>
/// The fonts and chimes the app carries: Swift's <c>SmokeTests</c>, for what the app embeds. The
/// argument parsing and the library are the core's, in <c>Movez.Core.Tests.App.SmokeTests</c>.
/// </summary>
public sealed class SmokeTests
{
    [Fact]
    public void testManropeRegisters() => Wpf.Run(() =>
    {
        Assert.NotEmpty(MovezFonts.Family.GetTypefaces());
        Assert.True(
            MovezFonts.Typeface(MovezFontWeightBold).TryGetGlyphTypeface(out var bold),
            "No Manrope face embedded in the app");
        Assert.True(
            bold.FamilyNames.Values.Any(family => family.Contains(MovezFonts.FamilyName, StringComparison.Ordinal)),
            $"Expected a Manrope face, resolved {string.Join(", ", bold.FamilyNames.Values)} instead");
        Assert.Equal(StyleSimulations.None, bold.StyleSimulations);
    });

    [Fact]
    public void testBundledChimesArePresent()
    {
        foreach (var name in new[] { "headsup", "transition", "completion" })
        {
            var chime = ChimeExtensions.AllCases.Single(each => each.ResourceName() == name);
            var bytes = WindowsChimes.Bytes(chime);
            Assert.True(bytes is not null, $"Missing Chimes/{name}.wav in the app");
            Assert.True(bytes.Length > 10_000, $"Chimes/{name}.wav is only {bytes.Length} bytes");
        }
        using var player = new WindowsChimes();
        Assert.Equal(ChimeExtensions.AllCases.Count, player.LoadedChimes);
    }

    private const Movez.Core.UI.DesignSystem.MovezFontWeight MovezFontWeightBold = Movez.Core.UI.DesignSystem.MovezFontWeight.Bold;
}
