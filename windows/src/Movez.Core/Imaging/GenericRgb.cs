namespace Movez.Core.Imaging;

/// <summary>
/// Apple's Generic RGB colour space, the one the Mac's snapshots are stored in. Swift's
/// SnapshotRenderer draws into an <c>NSBitmapImageRep</c> with <c>.calibratedRGB</c>, so every
/// sRGB token arrives in the PNG converted to Generic RGB (a gamma of 1.8 and its own primaries) and
/// every translucent colour is blended in that space. The Windows snapshots paint with colours
/// converted here first, so the same bytes come out and the comparison judges layout and type, not
/// two encodings of one colour (DECISIONS 101).
/// </summary>
/// <remarks>
/// The numbers are the profile's own, read from the <c>iCCP</c> chunk of the Mac snapshots:
/// the D50-adapted primaries and a single gamma curve of 0x01CD / 256. The sRGB primaries are
/// sRGB's, adapted to D50 by the Bradford transform as every ICC matrix profile has them, so the
/// conversion is the matrix/TRC transform ColorSync applies between two matrix profiles.
/// </remarks>
public static class GenericRgb
{
    /// <summary>The profile's tone curve, 461 / 256.</summary>
    public const double Gamma = 0x01CD / 256.0;

    private static readonly double[,] GenericToXyz =
    {
        { 0.4542999267578125, 0.3533477783203125, 0.156646728515625 },
        { 0.241912841796875, 0.6736297607421875, 0.0844573974609375 },
        { 0.014892578125, 0.09063720703125, 0.719573974609375 },
    };

    private static readonly double[,] SrgbToXyz =
    {
        { 0.4360747, 0.3850649, 0.1430804 },
        { 0.2225045, 0.7168786, 0.0606169 },
        { 0.0139322, 0.0971045, 0.7141733 },
    };

    /// <summary>Linear sRGB to linear Generic RGB: the inverse of Generic's matrix after sRGB's.</summary>
    private static readonly double[,] SrgbToGeneric = Multiply(Invert(GenericToXyz), SrgbToXyz);

    /// <summary>
    /// Converts an sRGB colour (channels 0–1) to Generic RGB (channels 0–1). Colours outside
    /// Generic RGB's gamut are clipped to it, as a colorimetric conversion does.
    /// </summary>
    public static (double Red, double Green, double Blue) FromSrgb(double red, double green, double blue)
    {
        var r = Linear(red);
        var g = Linear(green);
        var b = Linear(blue);
        return (
            Encode((SrgbToGeneric[0, 0] * r) + (SrgbToGeneric[0, 1] * g) + (SrgbToGeneric[0, 2] * b)),
            Encode((SrgbToGeneric[1, 0] * r) + (SrgbToGeneric[1, 1] * g) + (SrgbToGeneric[1, 2] * b)),
            Encode((SrgbToGeneric[2, 0] * r) + (SrgbToGeneric[2, 1] * g) + (SrgbToGeneric[2, 2] * b)));
    }

    private static double Linear(double value)
    {
        var v = Math.Clamp(value, 0, 1);
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static double Encode(double linear) => Math.Pow(Math.Clamp(linear, 0, 1), 1 / Gamma);

    private static double[,] Multiply(double[,] a, double[,] b)
    {
        var result = new double[3, 3];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                result[i, j] = (a[i, 0] * b[0, j]) + (a[i, 1] * b[1, j]) + (a[i, 2] * b[2, j]);
            }
        }
        return result;
    }

    private static double[,] Invert(double[,] m)
    {
        var det = (m[0, 0] * ((m[1, 1] * m[2, 2]) - (m[1, 2] * m[2, 1])))
            - (m[0, 1] * ((m[1, 0] * m[2, 2]) - (m[1, 2] * m[2, 0])))
            + (m[0, 2] * ((m[1, 0] * m[2, 1]) - (m[1, 1] * m[2, 0])));
        return new double[,]
        {
            {
                ((m[1, 1] * m[2, 2]) - (m[1, 2] * m[2, 1])) / det,
                ((m[0, 2] * m[2, 1]) - (m[0, 1] * m[2, 2])) / det,
                ((m[0, 1] * m[1, 2]) - (m[0, 2] * m[1, 1])) / det,
            },
            {
                ((m[1, 2] * m[2, 0]) - (m[1, 0] * m[2, 2])) / det,
                ((m[0, 0] * m[2, 2]) - (m[0, 2] * m[2, 0])) / det,
                ((m[0, 2] * m[1, 0]) - (m[0, 0] * m[1, 2])) / det,
            },
            {
                ((m[1, 0] * m[2, 1]) - (m[1, 1] * m[2, 0])) / det,
                ((m[0, 1] * m[2, 0]) - (m[0, 0] * m[2, 1])) / det,
                ((m[0, 0] * m[1, 1]) - (m[0, 1] * m[1, 0])) / det,
            },
        };
    }
}
