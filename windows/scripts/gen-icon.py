#!/usr/bin/env python3
"""Draws Movez.ico: Movement mode's sine-wave glyph in the accent colour on an ink disc.

The Mac app's icon is not reused, so nothing under windows/ is a copy of a Mac asset. The glyph is
the same two cubic curves as `ModeGlyph.movement` on its 20-unit grid, stroked at the badge weight,
so the tray and taskbar read as the same app. It uses only the standard library, rasterising by
supersampled distance-to-polyline, and writes PNG-compressed frames (supported by every Windows
version the port targets).

Usage: python3 -I windows/scripts/gen-icon.py <out.ico>
"""
import struct
import sys
import zlib

INK = (0x08, 0x16, 0x1F)
ACCENT = (0x7F, 0xC8, 0xB7)
SIZES = (16, 24, 32, 48, 64, 256)
GRID = 20.0
# The badge's 1.8 on the 20-unit grid reads too thin at 16 px, so the icon strokes a little heavier.
STROKE = 2.4


def cubic(p0, p1, p2, p3, steps=48):
    points = []
    for i in range(steps + 1):
        t = i / steps
        u = 1 - t
        x = u ** 3 * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t ** 3 * p3[0]
        y = u ** 3 * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t ** 3 * p3[1]
        points.append((x, y))
    return points


WAVE = cubic((2, 10), (4.5, 4), (7.5, 4), (10, 10)) + cubic((10, 10), (12.5, 16), (15.5, 16), (18, 10))[1:]


def segment_distance(px, py, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    length = dx * dx + dy * dy
    t = 0.0 if length == 0 else max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy) / length))
    cx, cy = ax + t * dx - px, ay + t * dy - py
    return (cx * cx + cy * cy) ** 0.5


def coverage(gx, gy):
    """Returns (disc, stroke) coverage at a grid point, each 0 or 1."""
    disc = 1 if (gx - 10) ** 2 + (gy - 10) ** 2 <= 10 * 10 else 0
    # Map the disc's grid onto the glyph's grid, inset by 3 units, so the wave clears the edge.
    wx, wy = (gx - 3) * GRID / 14, (gy - 3) * GRID / 14
    best = min(
        segment_distance(wx, wy, *WAVE[i], *WAVE[i + 1]) for i in range(len(WAVE) - 1)
    )
    stroke = 1 if best <= STROKE / 2 else 0
    return disc, stroke


def render(size, samples=4):
    rows = []
    for y in range(size):
        row = bytearray([0])
        for x in range(size):
            disc_total = stroke_total = 0
            for sy in range(samples):
                for sx in range(samples):
                    gx = (x + (sx + 0.5) / samples) * GRID / size
                    gy = (y + (sy + 0.5) / samples) * GRID / size
                    disc, stroke = coverage(gx, gy)
                    disc_total += disc
                    stroke_total += stroke * disc
            n = samples * samples
            alpha = disc_total / n
            mix = 0.0 if disc_total == 0 else stroke_total / disc_total
            rgb = [round(INK[c] * (1 - mix) + ACCENT[c] * mix) for c in range(3)]
            row += bytes(rgb + [round(alpha * 255)])
        rows.append(bytes(row))
    return png(size, b"".join(rows))


def png(size, raw):
    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    header = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")


def main():
    if len(sys.argv) != 2:
        sys.stderr.write("usage: gen-icon.py <out.ico>\n")
        return 2
    frames = [render(size) for size in SIZES]
    out = bytearray(struct.pack("<HHH", 0, 1, len(frames)))
    offset = 6 + 16 * len(frames)
    for size, frame in zip(SIZES, frames):
        dim = 0 if size >= 256 else size
        out += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(frame), offset)
        offset += len(frame)
    for frame in frames:
        out += frame
    with open(sys.argv[1], "wb") as handle:
        handle.write(out)
    return 0


if __name__ == "__main__":
    sys.exit(main())
