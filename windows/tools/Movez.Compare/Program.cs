using System.Globalization;
using System.Text.Json;
using Movez.Core.Imaging;

namespace Movez.Compare;

/// <summary>
/// S5's screen comparison: every surface the Mac rendered, paired by name with the Windows render of
/// the same surface, judged by size and by SSIM against <see cref="Ssim.PassBar"/>.
///
///     Movez.Compare --mac &lt;dir&gt; --win &lt;dir&gt; --out &lt;dir&gt;
///
/// The Mac folder's PNGs are the list: a surface the Windows renderer did not produce is a failure
/// (missing), never silently left out, and pairing is by file name, never by position. For each pair
/// it records the sizes, the SSIM (four decimals, cut rather than rounded so a score just under the
/// bar never prints as the bar), the mean absolute RGB difference, and a heatmap of the SSIM map.
/// It writes report.json, heatmaps/&lt;surface&gt;.png and sheet.png (Mac, Windows and heatmap side by
/// side for every surface, labelled), prints one line a surface and then
/// <c>compare: &lt;pass&gt;/&lt;surfaces&gt; pass, &lt;missing&gt; missing</c>. It exits 0 only when every
/// surface is present, the same size as its Mac twin and at or above the bar; 1 otherwise; 2 when
/// the arguments or the Mac folder are unusable.
/// </summary>
internal static class Program
{
    private const int ThumbWidth = 360;
    private const int Gap = 12;
    private const int LabelHeight = 22;

    private static int Main(string[] args)
    {
        string? mac = null, win = null, output = null;
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--mac": mac = args[i + 1]; break;
                case "--win": win = args[i + 1]; break;
                case "--out": output = args[i + 1]; break;
                default: return Usage($"unknown argument {args[i]}");
            }
        }
        if (args.Length % 2 != 0 || mac is null || win is null || output is null)
        {
            return Usage("--mac, --win and --out are all required");
        }
        if (!Directory.Exists(mac))
        {
            return Usage($"no Mac snapshot folder at {mac}");
        }

        var names = Directory.GetFiles(mac, "*.png")
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .Order(StringComparer.Ordinal)
            .ToList();
        if (names.Count == 0)
        {
            return Usage($"the Mac snapshot folder {mac} has no PNGs");
        }

        var heatmaps = Path.Combine(output, "heatmaps");
        Directory.CreateDirectory(heatmaps);
        var results = new List<SurfaceResult>();
        foreach (var name in names)
        {
            var result = CompareOne(name, mac, win, heatmaps);
            results.Add(result);
            Console.WriteLine(result.Line());
        }

        var extras = Directory.Exists(win)
            ? Directory.GetFiles(win, "*.png").Select(p => Path.GetFileNameWithoutExtension(p))
                .Where(n => !names.Contains(n, StringComparer.Ordinal)).Order(StringComparer.Ordinal).ToList()
            : [];
        foreach (var extra in extras)
        {
            Console.WriteLine($"  {extra}: rendered on Windows only, not compared");
        }

        var passed = results.Count(r => r.Status == Status.Pass);
        var missing = results.Count(r => r.Status == Status.Missing);
        WriteReport(Path.Combine(output, "report.json"), results, extras, passed, missing);
        Png.Write(Path.Combine(output, "sheet.png"), Sheet(results, mac, win, heatmaps));
        Console.WriteLine($"compare: {passed}/{names.Count} pass, {missing} missing");
        return passed == names.Count ? 0 : 1;
    }

    private static int Usage(string problem)
    {
        Console.Error.WriteLine($"compare: {problem}");
        Console.Error.WriteLine("usage: Movez.Compare --mac <dir> --win <dir> --out <dir>");
        return 2;
    }

    private static SurfaceResult CompareOne(string name, string macDirectory, string winDirectory, string heatmaps)
    {
        var mac = Png.Read(Path.Combine(macDirectory, name + ".png"));
        var winPath = Path.Combine(winDirectory, name + ".png");
        if (!File.Exists(winPath))
        {
            return new SurfaceResult(name, Status.Missing, mac.Width, mac.Height, null, null, null, null, null);
        }
        var win = Png.Read(winPath);
        if (win.Width != mac.Width || win.Height != mac.Height)
        {
            return new SurfaceResult(name, Status.SizeMismatch, mac.Width, mac.Height, win.Width, win.Height, null, null, null);
        }
        var ssim = Ssim.Compute(mac, win);
        var difference = Ssim.MeanAbsoluteRgbDifference(mac, win);
        var heatmap = Path.Combine("heatmaps", name + ".png");
        Png.Write(Path.Combine(heatmaps, name + ".png"), Heatmap(mac, ssim));
        var status = ssim.Mean >= Ssim.PassBar ? Status.Pass : Status.Fail;
        return new SurfaceResult(name, status, mac.Width, mac.Height, win.Width, win.Height, ssim.Mean, difference, heatmap);
    }

    /// <summary>
    /// The SSIM map over a faded copy of the Mac picture: white-grey where the two agree, deepening
    /// to red where they do not (fully red at 0.5 and below). The 5-pixel border the window cannot
    /// reach stays the faded picture, so the heatmap lines up with both renders.
    /// </summary>
    private static RgbaImage Heatmap(RgbaImage mac, Ssim.Result ssim)
    {
        var luma = Ssim.Luma(mac);
        var image = new RgbaImage(mac.Width, mac.Height, 255, 255, 255);
        for (var y = 0; y < mac.Height; y++)
        {
            for (var x = 0; x < mac.Width; x++)
            {
                var faded = 190 + (luma[((long)y * mac.Width) + x] * 65 / 255);
                var mx = x - Ssim.WindowRadius;
                var my = y - Ssim.WindowRadius;
                var t = 0.0;
                if (mx >= 0 && my >= 0 && mx < ssim.MapWidth && my < ssim.MapHeight)
                {
                    t = Math.Clamp((1 - ssim.Map[((long)my * ssim.MapWidth) + mx]) / 0.5, 0, 1);
                }
                image.SetPixel(x, y, Mix(faded, 220, t), Mix(faded, 0, t), Mix(faded, 0, t));
            }
        }
        return image;
    }

    private static byte Mix(double from, double to, double t) => (byte)Math.Round(from + ((to - from) * t));

    /// <summary>Every surface in one picture: a label row, then Mac, Windows and heatmap scaled down.</summary>
    private static RgbaImage Sheet(List<SurfaceResult> results, string macDirectory, string winDirectory, string heatmaps)
    {
        var width = (3 * ThumbWidth) + (4 * Gap);
        var rows = results.Select(r => Gap + LabelHeight + ThumbHeight(r.MacWidth, r.MacHeight)).ToList();
        var sheet = new RgbaImage(width, rows.Sum() + Gap, 236, 236, 236);
        var top = 0;
        for (var i = 0; i < results.Count; i++)
        {
            var r = results[i];
            var y = top + Gap;
            var colour = r.Status == Status.Pass ? ((byte)20, (byte)120, (byte)40) : ((byte)190, (byte)20, (byte)20);
            PixelFont.Draw(sheet, r.Label(), Gap, y + 2, 2, colour);
            y += LabelHeight;
            var height = ThumbHeight(r.MacWidth, r.MacHeight);
            Paste(sheet, Png.Read(Path.Combine(macDirectory, r.Name + ".png")), Gap, y, ThumbWidth, height);
            var winPath = Path.Combine(winDirectory, r.Name + ".png");
            if (File.Exists(winPath))
            {
                var win = Png.Read(winPath);
                Paste(sheet, win, (2 * Gap) + ThumbWidth, y, ThumbWidth, ThumbHeight(win.Width, win.Height));
            }
            else
            {
                PixelFont.Draw(sheet, "MISSING", (2 * Gap) + ThumbWidth + 8, y + 8, 3, (190, 20, 20));
            }
            if (r.Heatmap is not null)
            {
                Paste(sheet, Png.Read(Path.Combine(heatmaps, r.Name + ".png")), (3 * Gap) + (2 * ThumbWidth), y, ThumbWidth, height);
            }
            top += rows[i];
        }
        return sheet;
    }

    private static int ThumbHeight(int width, int height) => Math.Max(1, (int)Math.Round((double)height * ThumbWidth / width));

    /// <summary>Box-averages <paramref name="source"/> into a w×h area of the sheet at (x, y), clipped.</summary>
    private static void Paste(RgbaImage sheet, RgbaImage source, int x, int y, int w, int h)
    {
        for (var dy = 0; dy < h && y + dy < sheet.Height; dy++)
        {
            var sy0 = (int)((long)dy * source.Height / h);
            var sy1 = Math.Max(sy0 + 1, (int)((long)(dy + 1) * source.Height / h));
            for (var dx = 0; dx < w && x + dx < sheet.Width; dx++)
            {
                var sx0 = (int)((long)dx * source.Width / w);
                var sx1 = Math.Max(sx0 + 1, (int)((long)(dx + 1) * source.Width / w));
                long r = 0, g = 0, b = 0, n = 0;
                for (var sy = sy0; sy < sy1; sy++)
                {
                    for (var sx = sx0; sx < sx1; sx++)
                    {
                        var p = (((long)sy * source.Width) + sx) * 4;
                        r += source.Pixels[p];
                        g += source.Pixels[p + 1];
                        b += source.Pixels[p + 2];
                        n++;
                    }
                }
                sheet.SetPixel(x + dx, y + dy, (byte)(r / n), (byte)(g / n), (byte)(b / n));
            }
        }
    }

    private static void WriteReport(string path, List<SurfaceResult> results, List<string> extras, int passed, int missing)
    {
        using var stream = File.Create(path);
        using var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        json.WriteStartObject();
        json.WriteNumber("bar", Ssim.PassBar);
        json.WriteString("metric", "SSIM on BT.601 luma, 11x11 Gaussian window, sigma 1.5, K1 0.01, K2 0.03, L 255, mean over the valid map");
        json.WriteNumber("surfaces", results.Count);
        json.WriteNumber("pass", passed);
        json.WriteNumber("missing", missing);
        json.WriteStartArray("results");
        foreach (var r in results)
        {
            json.WriteStartObject();
            json.WriteString("name", r.Name);
            json.WriteString("status", r.StatusText);
            json.WriteString("macSize", $"{r.MacWidth}x{r.MacHeight}");
            if (r.WinWidth is { } ww && r.WinHeight is { } wh)
            {
                json.WriteString("winSize", $"{ww}x{wh}");
            }
            if (r.Ssim is { } s)
            {
                json.WriteNumber("ssim", SurfaceResult.FourDecimals(s));
                json.WriteNumber("ssimExact", s);
            }
            if (r.MeanAbsoluteRgb is { } d)
            {
                json.WriteNumber("meanAbsRgb", Math.Round(d, 4));
            }
            if (r.Heatmap is not null)
            {
                json.WriteString("heatmap", r.Heatmap.Replace('\\', '/'));
            }
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteStartArray("windowsOnly");
        foreach (var extra in extras)
        {
            json.WriteStringValue(extra);
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private enum Status
    {
        Pass,
        Fail,
        SizeMismatch,
        Missing,
    }

    private sealed record SurfaceResult(
        string Name,
        Status Status,
        int MacWidth,
        int MacHeight,
        int? WinWidth,
        int? WinHeight,
        double? Ssim,
        double? MeanAbsoluteRgb,
        string? Heatmap)
    {
        public string StatusText => Status switch
        {
            Status.Pass => "pass",
            Status.Fail => "fail",
            Status.SizeMismatch => "size-mismatch",
            _ => "missing",
        };

        /// <summary>Cut, not rounded, to four decimals, so 0.94996 reads 0.9499 and fails visibly.</summary>
        public static double FourDecimals(double value) => Math.Floor(value * 10_000) / 10_000;

        public string Label()
        {
            var detail = Status switch
            {
                Status.Missing => "MISSING",
                Status.SizeMismatch => $"SIZE {MacWidth}x{MacHeight} / {WinWidth}x{WinHeight}",
                _ => string.Create(CultureInfo.InvariantCulture, $"SSIM {FourDecimals(Ssim!.Value):F4}  RGB {MeanAbsoluteRgb!.Value:F2}"),
            };
            return $"{Name}  {StatusText}  {detail}";
        }

        public string Line()
        {
            var detail = Status switch
            {
                Status.Missing => "missing on Windows",
                Status.SizeMismatch => $"size {WinWidth}x{WinHeight}, Mac {MacWidth}x{MacHeight}",
                _ => string.Create(CultureInfo.InvariantCulture, $"ssim {FourDecimals(Ssim!.Value):F4}, mean |rgb| {MeanAbsoluteRgb!.Value:F2}, {MacWidth}x{MacHeight}"),
            };
            return $"  {Name}: {StatusText} ({detail})";
        }
    }
}
