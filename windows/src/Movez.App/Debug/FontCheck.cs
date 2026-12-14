using System.Globalization;
using System.IO;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Debug;

/// <summary>
/// <c>Movez.exe --font-check</c>: resolves every text style's face the way the renderer will and
/// says, one line a style, whether it is a real Manrope at the requested weight with nothing
/// faked. The fonts are pack resources inside the exe, and a broken reference falls back to
/// another font without any error, so this runs from the published single-file exe in CI, where
/// a unit test in the test host could not see that failure.
/// </summary>
public static class FontCheck
{
    /// <summary>One line per style and a closing count. True when every style matched.</summary>
    public static bool Run(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var failures = 0;
        foreach (var (name, style) in MovezType.All)
        {
            var resolution = MovezFonts.Resolve(style.Weight);
            var ok = resolution.Matches(style.Weight);
            if (!ok)
            {
                failures++;
            }
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name} size {style.Size} weight {(int)style.Weight}: family {(resolution.Found ? resolution.FamilyNames : "none")}, weight {resolution.ResolvedWeight}, simulations {resolution.Simulations}, {(ok ? "ok" : "mismatch")}"));
        }
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"font-check: {MovezType.All.Count} styles, {failures} mismatched"));
        output.Flush();
        return failures == 0;
    }
}
