namespace Movez.Core.Imaging;

/// <summary>
/// A picture as straight (not premultiplied) 8-bit RGBA, row by row from the top left. It is what
/// the PNG decoder produces and what the screen comparison reads, kept free of any imaging library
/// so the comparison runs, and is tested, on the Mac as well as on Windows.
/// </summary>
public sealed class RgbaImage
{
    public RgbaImage(int width, int height, byte[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.LongLength != (long)width * height * 4)
        {
            throw new ArgumentException($"{width}x{height} RGBA needs {(long)width * height * 4} bytes, not {pixels.LongLength}", nameof(pixels));
        }
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>A picture of the given size filled with one colour.</summary>
    public RgbaImage(int width, int height, byte r, byte g, byte b, byte a = 255)
        : this(width, height, Filled(width, height, r, g, b, a))
    {
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Width × Height × 4 bytes, R, G, B, A per pixel.</summary>
    public byte[] Pixels { get; }

    public void SetPixel(int x, int y, byte r, byte g, byte b, byte a = 255)
    {
        var i = ((y * Width) + x) * 4;
        Pixels[i] = r;
        Pixels[i + 1] = g;
        Pixels[i + 2] = b;
        Pixels[i + 3] = a;
    }

    private static byte[] Filled(int width, int height, byte r, byte g, byte b, byte a)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var pixels = new byte[(long)width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = a;
        }
        return pixels;
    }
}
