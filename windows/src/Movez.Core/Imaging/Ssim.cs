namespace Movez.Core.Imaging;

/// <summary>
/// The structural similarity S5 judges every Windows surface by against its Mac twin, defined
/// exactly so the number cannot drift between implementations: greyscale by BT.601 luma, an 11×11
/// Gaussian window with σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255, and the mean of the SSIM map over
/// the region where the window fits inside the picture, with no downsampling. That is scikit-image's
/// <c>structural_similarity(gaussian_weights=True, sigma=1.5, use_sample_covariance=False,
/// data_range=255)</c>; <c>windows/scripts/ssim_reference.py</c> records its scores for known pairs
/// and SsimTests holds this implementation to them.
/// </summary>
public static class Ssim
{
    /// <summary>
    /// S5's bar: a surface passes at this score or above. It is defined here once, and the run never
    /// lowers it to make a surface pass; a surface below it is listed as a known defect instead.
    /// </summary>
    public const double PassBar = 0.95;

    public const double Sigma = 1.5;
    public const int WindowRadius = 5;
    public const int WindowSize = (2 * WindowRadius) + 1;
    public const double K1 = 0.01;
    public const double K2 = 0.03;
    public const double DynamicRange = 255;

    private static readonly double C1 = (K1 * DynamicRange) * (K1 * DynamicRange);
    private static readonly double C2 = (K2 * DynamicRange) * (K2 * DynamicRange);

    /// <summary>The 11 taps of the normalised Gaussian, built as SciPy builds gaussian_filter's.</summary>
    private static readonly double[] Weights = BuildWeights();

    /// <summary>
    /// The SSIM map, one value per position where the window fits ((W − 10) × (H − 10), row by row),
    /// and its mean, which is the score.
    /// </summary>
    public sealed record Result(double Mean, int MapWidth, int MapHeight, float[] Map);

    /// <summary>
    /// BT.601 luma of every pixel, in doubles and unrounded. Alpha is ignored: both apps' snapshots
    /// are opaque, and a surface that came out see-through on Windows should be judged by the colour
    /// it stored, not forgiven by compositing.
    /// </summary>
    public static double[] Luma(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var pixels = image.Pixels;
        var luma = new double[(long)image.Width * image.Height];
        for (long i = 0, p = 0; i < luma.LongLength; i++, p += 4)
        {
            luma[i] = (0.299 * pixels[p]) + (0.587 * pixels[p + 1]) + (0.114 * pixels[p + 2]);
        }
        return luma;
    }

    /// <summary>The score alone.</summary>
    public static double Score(RgbaImage a, RgbaImage b) => Compute(a, b).Mean;

    /// <summary>The SSIM map and its mean for two pictures of the same size, each at least 11×11.</summary>
    public static Result Compute(RgbaImage a, RgbaImage b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Width != b.Width || a.Height != b.Height)
        {
            throw new ArgumentException($"sizes differ: {a.Width}x{a.Height} and {b.Width}x{b.Height}");
        }
        if (a.Width < WindowSize || a.Height < WindowSize)
        {
            throw new ArgumentException($"a {a.Width}x{a.Height} picture is smaller than the {WindowSize}x{WindowSize} window");
        }

        var width = a.Width;
        var height = a.Height;
        var x = Luma(a);
        var y = Luma(b);
        var mapWidth = width - (2 * WindowRadius);
        var mapHeight = height - (2 * WindowRadius);
        var map = new float[(long)mapWidth * mapHeight];

        // The filter is separable, so each source row is filtered across once into a ring of the 11
        // rows the current output row needs, then the ring is filtered down. Five moments are
        // filtered: x, y, x², y² and xy. Keeping only 11 rows makes a 2800×5800 surface cheap.
        const int moments = 5;
        var ring = new double[WindowSize][][];
        for (var r = 0; r < WindowSize; r++)
        {
            ring[r] = new double[moments][];
            for (var m = 0; m < moments; m++)
            {
                ring[r][m] = new double[mapWidth];
            }
        }

        var total = 0.0;
        for (var row = 0; row < height; row++)
        {
            FilterRow(x, y, row * width, ring[row % WindowSize]);
            var top = row - (2 * WindowRadius);
            if (top < 0)
            {
                continue;
            }
            for (var col = 0; col < mapWidth; col++)
            {
                double ux = 0, uy = 0, uxx = 0, uyy = 0, uxy = 0;
                for (var k = 0; k < WindowSize; k++)
                {
                    var w = Weights[k];
                    var source = ring[(top + k) % WindowSize];
                    ux += w * source[0][col];
                    uy += w * source[1][col];
                    uxx += w * source[2][col];
                    uyy += w * source[3][col];
                    uxy += w * source[4][col];
                }
                var vx = uxx - (ux * ux);
                var vy = uyy - (uy * uy);
                var vxy = uxy - (ux * uy);
                var s = ((2 * ux * uy) + C1) * ((2 * vxy) + C2)
                    / (((ux * ux) + (uy * uy) + C1) * (vx + vy + C2));
                map[((long)top * mapWidth) + col] = (float)s;
                total += s;
            }
        }
        return new Result(total / ((double)mapWidth * mapHeight), mapWidth, mapHeight, map);
    }

    /// <summary>
    /// The mean absolute difference of the R, G and B bytes over every pixel, a colour check beside
    /// SSIM, which sees only luma. Pictures must be the same size.
    /// </summary>
    public static double MeanAbsoluteRgbDifference(RgbaImage a, RgbaImage b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Width != b.Width || a.Height != b.Height)
        {
            throw new ArgumentException($"sizes differ: {a.Width}x{a.Height} and {b.Width}x{b.Height}");
        }
        long sum = 0;
        var p = a.Pixels;
        var q = b.Pixels;
        for (long i = 0; i < p.LongLength; i += 4)
        {
            sum += Math.Abs(p[i] - q[i]) + Math.Abs(p[i + 1] - q[i + 1]) + Math.Abs(p[i + 2] - q[i + 2]);
        }
        return sum / (3.0 * a.Width * a.Height);
    }

    private static void FilterRow(double[] x, double[] y, int start, double[][] into)
    {
        var mapWidth = into[0].Length;
        for (var col = 0; col < mapWidth; col++)
        {
            double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
            for (var k = 0; k < WindowSize; k++)
            {
                var w = Weights[k];
                var vx = x[start + col + k];
                var vy = y[start + col + k];
                sx += w * vx;
                sy += w * vy;
                sxx += w * vx * vx;
                syy += w * vy * vy;
                sxy += w * vx * vy;
            }
            into[0][col] = sx;
            into[1][col] = sy;
            into[2][col] = sxx;
            into[3][col] = syy;
            into[4][col] = sxy;
        }
    }

    private static double[] BuildWeights()
    {
        var weights = new double[WindowSize];
        var sum = 0.0;
        for (var i = 0; i < WindowSize; i++)
        {
            var d = i - WindowRadius;
            weights[i] = Math.Exp(-0.5 / (Sigma * Sigma) * d * d);
            sum += weights[i];
        }
        for (var i = 0; i < WindowSize; i++)
        {
            weights[i] /= sum;
        }
        return weights;
    }
}
