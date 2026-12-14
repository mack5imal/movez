using System.Buffers.Binary;
using System.IO.Compression;

namespace Movez.Core.Imaging;

/// <summary>
/// Reads and writes the PNGs the screen comparison deals in, with nothing but ZLibStream. Both
/// apps' snapshot renderers write 8-bit, non-interlaced RGB or RGBA, so the decoder takes exactly
/// that (plus 8-bit grey, which costs nothing) and refuses anything else rather than misreading it.
/// WPF's own decoder exists only on Windows, and the comparison has to be tested on the Mac.
/// </summary>
public static class Png
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] CrcTable = BuildCrcTable();

    public static RgbaImage Read(string path) => Decode(File.ReadAllBytes(path));

    public static void Write(string path, RgbaImage image) => File.WriteAllBytes(path, Encode(image));

    /// <summary>Decodes an 8-bit, non-interlaced grey, grey+alpha, RGB or RGBA PNG to RGBA.</summary>
    public static RgbaImage Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < Signature.Length || !data.AsSpan(0, Signature.Length).SequenceEqual(Signature))
        {
            throw new InvalidDataException("not a PNG: the signature is wrong");
        }

        int width = 0, height = 0, channels = 0;
        var sawHeader = false;
        using var compressed = new MemoryStream();
        var offset = Signature.Length;
        while (offset + 12 <= data.Length)
        {
            var length = checked((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset)));
            var type = System.Text.Encoding.ASCII.GetString(data, offset + 4, 4);
            var body = data.AsSpan(offset + 8, length);
            offset += 12 + length;
            switch (type)
            {
                case "IHDR":
                    width = checked((int)BinaryPrimitives.ReadUInt32BigEndian(body));
                    height = checked((int)BinaryPrimitives.ReadUInt32BigEndian(body[4..]));
                    var depth = body[8];
                    var colour = body[9];
                    var interlace = body[12];
                    channels = colour switch
                    {
                        0 => 1,
                        2 => 3,
                        4 => 2,
                        6 => 4,
                        _ => throw new InvalidDataException($"PNG colour type {colour} is not supported"),
                    };
                    if (depth != 8)
                    {
                        throw new InvalidDataException($"PNG bit depth {depth} is not supported");
                    }
                    if (interlace != 0)
                    {
                        throw new InvalidDataException("an interlaced PNG is not supported");
                    }
                    sawHeader = true;
                    break;
                case "IDAT":
                    compressed.Write(body);
                    break;
                case "IEND":
                    offset = data.Length;
                    break;
                default:
                    break;
            }
        }
        if (!sawHeader)
        {
            throw new InvalidDataException("PNG has no IHDR");
        }

        var stride = width * channels;
        var raw = new byte[(long)(stride + 1) * height];
        compressed.Position = 0;
        using (var inflater = new ZLibStream(compressed, CompressionMode.Decompress))
        {
            inflater.ReadExactly(raw);
        }

        var rgba = new byte[(long)width * height * 4];
        var previous = new byte[stride];
        var current = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var start = y * (stride + 1);
            Unfilter(raw[start], raw.AsSpan(start + 1, stride), previous, current, channels);
            Expand(current, rgba.AsSpan(y * width * 4, width * 4), channels);
            (previous, current) = (current, previous);
        }
        return new RgbaImage(width, height, rgba);
    }

    /// <summary>Encodes RGBA as an 8-bit RGBA PNG with every row unfiltered.</summary>
    public static byte[] Encode(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var stride = image.Width * 4;
        using var raw = new MemoryStream();
        using (var deflater = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < image.Height; y++)
            {
                deflater.WriteByte(0);
                deflater.Write(image.Pixels, y * stride, stride);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)image.Height);
        header[8] = 8;
        header[9] = 6;

        using var output = new MemoryStream();
        output.Write(Signature);
        WriteChunk(output, "IHDR", header);
        WriteChunk(output, "IDAT", raw.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    /// <summary>Undoes one row's filter (PNG spec §9.2) into <paramref name="current"/>.</summary>
    private static void Unfilter(byte filter, ReadOnlySpan<byte> row, byte[] previous, byte[] current, int bpp)
    {
        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= bpp ? current[i - bpp] : 0;
            int up = previous[i];
            int upLeft = i >= bpp ? previous[i - bpp] : 0;
            var predictor = filter switch
            {
                0 => 0,
                1 => left,
                2 => up,
                3 => (left + up) >> 1,
                4 => Paeth(left, up, upLeft),
                _ => throw new InvalidDataException($"PNG row filter {filter} is not defined"),
            };
            current[i] = unchecked((byte)(row[i] + predictor));
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc)
        {
            return a;
        }
        return pb <= pc ? b : c;
    }

    private static void Expand(byte[] row, Span<byte> rgba, int channels)
    {
        var width = rgba.Length / 4;
        for (var x = 0; x < width; x++)
        {
            var o = x * 4;
            var s = x * channels;
            switch (channels)
            {
                case 1:
                    rgba[o] = rgba[o + 1] = rgba[o + 2] = row[s];
                    rgba[o + 3] = 255;
                    break;
                case 2:
                    rgba[o] = rgba[o + 1] = rgba[o + 2] = row[s];
                    rgba[o + 3] = row[s + 1];
                    break;
                case 3:
                    rgba[o] = row[s];
                    rgba[o + 1] = row[s + 1];
                    rgba[o + 2] = row[s + 2];
                    rgba[o + 3] = 255;
                    break;
                default:
                    rgba[o] = row[s];
                    rgba[o + 1] = row[s + 1];
                    rgba[o + 2] = row[s + 2];
                    rgba[o + 3] = row[s + 3];
                    break;
            }
        }
    }

    private static void WriteChunk(Stream output, string type, byte[] body)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word, (uint)body.Length);
        output.Write(word);
        var tag = System.Text.Encoding.ASCII.GetBytes(type);
        output.Write(tag);
        output.Write(body);
        var crc = Crc(Crc(0xFFFFFFFFu, tag), body) ^ 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(word, crc);
        output.Write(word);
    }

    private static uint Crc(uint crc, byte[] bytes)
    {
        foreach (var b in bytes)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }
}
