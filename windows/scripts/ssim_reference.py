#!/usr/bin/env python3
"""Record scikit-image's SSIM for known picture pairs, so the C# comparer can be held to it (S5).

    python -I windows/scripts/ssim_reference.py            # rewrite the pairs and their scores
    python -I windows/scripts/ssim_reference.py --check    # exit 3 if the committed files differ
    python -I windows/scripts/ssim_reference.py --pair a.png b.png   # score one pair of any size

Needs numpy and scikit-image 0.26 (`pip install scikit-image`); they have no wheels for every Python,
so a 3.12 virtual environment is the reliable place to run it.

S5 defines the screen comparison exactly: greyscale by BT.601 luma (0.299 R + 0.587 G + 0.114 B,
alpha ignored), an 11x11 Gaussian window with sigma 1.5, K1 = 0.01, K2 = 0.03, L = 255, the mean of
the SSIM map over the region where the window fits entirely inside the picture, and no downsampling.
That is scikit-image's structural_similarity with gaussian_weights=True, sigma=1.5,
use_sample_covariance=False and data_range=255, which this script calls. Movez.Core/Imaging/Ssim.cs
implements the same thing without any library, and SsimTests checks it against the numbers written
here to within 1e-4.

The pairs are drawn from a fixed seed, so they are the same on every run. They are written with a
PNG writer of this script's own that cycles through all five row filters (None, Sub, Up, Average,
Paeth), in RGB and in RGBA, so the same files also prove the C# decoder: each picture's SHA-256 of
its decoded RGBA bytes is recorded beside the scores.

Writes windows/tests/Movez.Core.Tests/Imaging/Fixtures/ssim-pairs/*.png and ssim-reference.json
in that folder.
"""
import hashlib
import json
import os
import struct
import sys
import zlib

import numpy as np
from skimage.metrics import structural_similarity

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FIXTURES = os.path.join(ROOT, "windows", "tests", "Movez.Core.Tests", "Imaging", "Fixtures")
PAIRS = os.path.join(FIXTURES, "ssim-pairs")
REFERENCE = os.path.join(FIXTURES, "ssim-reference.json")
SEED = 20261214
WIDTH, HEIGHT = 96, 64


# ---------------------------------------------------------------- the metric


def luma(rgba):
    """BT.601 luma in doubles, the alpha channel ignored, exactly as Ssim.Luma computes it."""
    rgb = rgba[..., :3].astype(np.float64)
    return 0.299 * rgb[..., 0] + 0.587 * rgb[..., 1] + 0.114 * rgb[..., 2]


def ssim(a, b):
    return float(structural_similarity(luma(a), luma(b), gaussian_weights=True, sigma=1.5,
                                       use_sample_covariance=False, data_range=255))


# ---------------------------------------------------------------- PNG


def png_bytes(rgba, alpha):
    """A non-interlaced 8-bit PNG whose row filters cycle None, Sub, Up, Average, Paeth."""
    height, width, _ = rgba.shape
    channels = 4 if alpha else 3
    pixels = rgba[..., :channels].astype(np.int32)
    raw = bytearray()
    previous = np.zeros((width * channels,), dtype=np.int32)
    for y in range(height):
        row = pixels[y].reshape(-1)
        left = np.concatenate([np.zeros(channels, dtype=np.int32), row[:-channels]])
        up_left = np.concatenate([np.zeros(channels, dtype=np.int32), previous[:-channels]])
        kind = y % 5
        if kind == 0:
            filtered = row
        elif kind == 1:
            filtered = row - left
        elif kind == 2:
            filtered = row - previous
        elif kind == 3:
            filtered = row - (left + previous) // 2
        else:
            p = left + previous - up_left
            pa, pb, pc = np.abs(p - left), np.abs(p - previous), np.abs(p - up_left)
            predictor = np.where((pa <= pb) & (pa <= pc), left, np.where(pb <= pc, previous, up_left))
            filtered = row - predictor
        raw.append(kind)
        raw.extend((filtered & 0xFF).astype(np.uint8).tobytes())
        previous = row

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    header = struct.pack(">IIBBBBB", width, height, 8, 6 if alpha else 2, 0, 0, 0)
    # Two IDAT chunks, so the decoder has to join them before inflating.
    data = zlib.compress(bytes(raw), 9)
    half = len(data) // 2
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", data[:half])
            + chunk(b"IDAT", data[half:]) + chunk(b"IEND", b""))


def decoded_hash(rgba, alpha):
    """SHA-256 of the RGBA bytes a decoder must produce; an RGB file decodes with alpha 255."""
    full = rgba.copy()
    if not alpha:
        full[..., 3] = 255
    return hashlib.sha256(full.astype(np.uint8).tobytes()).hexdigest()


# ---------------------------------------------------------------- the pairs


def card(rng):
    """A text-heavy card: a flat background, a rounded panel, and rows of glyph-like strokes."""
    image = np.empty((HEIGHT, WIDTH, 4), dtype=np.uint8)
    image[...] = (246, 243, 238, 255)
    ys, xs = np.mgrid[0:HEIGHT, 0:WIDTH]
    inside = (xs >= 6) & (xs < WIDTH - 6) & (ys >= 6) & (ys < HEIGHT - 6)
    corners = ((np.minimum(xs - 6, WIDTH - 7 - xs) < 6) & (np.minimum(ys - 6, HEIGHT - 7 - ys) < 6))
    image[inside & ~corners] = (255, 255, 255, 255)
    for line, top in enumerate(range(12, HEIGHT - 12, 10)):
        x = 12
        while x < WIDTH - 16:
            width = int(rng.integers(2, 6))
            ink = 40 + 30 * line
            image[top:top + 6, x:x + width, :3] = ink
            x += width + int(rng.integers(1, 4))
    return image


def blur(image):
    """A three-tap box blur, standing in for a different rasteriser's antialiasing."""
    out = image.astype(np.float64)
    out[1:-1, :, :3] = (out[:-2, :, :3] + out[1:-1, :, :3] + out[2:, :, :3]) / 3
    out[:, 1:-1, :3] = (out[:, :-2, :3] + out[:, 1:-1, :3] + out[:, 2:, :3]) / 3
    return np.rint(out).astype(np.uint8)


def pairs():
    rng = np.random.default_rng(SEED)
    base = card(rng)
    noise = rng.integers(0, 256, size=(HEIGHT, WIDTH, 4), dtype=np.uint8)
    noise[..., 3] = rng.integers(0, 256, size=(HEIGHT, WIDTH), dtype=np.uint8)
    shifted = np.roll(base, 1, axis=1)
    toned = base.copy()
    toned[..., :3] = np.rint(255 * (base[..., :3] / 255.0) ** 1.4).astype(np.uint8)
    jitter = base.astype(np.int32) + rng.integers(-6, 7, size=base.shape)
    jitter[..., 3] = 255
    jitter = np.clip(jitter, 0, 255).astype(np.uint8)
    see_through = base.copy()
    see_through[..., 3] = rng.integers(0, 256, size=(HEIGHT, WIDTH), dtype=np.uint8)
    # (name, first, second, first has alpha, second has alpha)
    return [
        ("identical", base, base.copy(), False, True),
        ("blurred", base, blur(base), False, False),
        ("shifted", base, shifted, True, False),
        ("toned", base, toned, False, True),
        ("jitter", base, jitter, True, True),
        ("alpha-ignored", base, see_through, False, True),
        ("noise", base, noise, False, True),
    ]


def build():
    """Returns {file name: PNG bytes} and the reference document."""
    files = {}
    entries = []
    for name, first, second, first_alpha, second_alpha in pairs():
        names = []
        for suffix, image, alpha in (("a", first, first_alpha), ("b", second, second_alpha)):
            file_name = f"{name}-{suffix}.png"
            files[file_name] = png_bytes(image, alpha)
            names.append((file_name, decoded_hash(image, alpha)))
        a = first.copy()
        b = second.copy()
        entries.append({
            "name": name,
            "a": names[0][0],
            "aRgbaSha256": names[0][1],
            "b": names[1][0],
            "bRgbaSha256": names[1][1],
            "ssim": round(ssim(a, b), 10),
        })
    document = {
        "comment": "Written by windows/scripts/ssim_reference.py with scikit-image "
                   "structural_similarity(gaussian_weights=True, sigma=1.5, "
                   "use_sample_covariance=False, data_range=255) on BT.601 luma.",
        "pairs": entries,
    }
    return files, json.dumps(document, indent=2, sort_keys=True) + "\n"


def read_png(path):
    """Reads any PNG through scikit-image's own reader, for --pair."""
    from skimage.io import imread
    image = imread(path)
    if image.ndim == 2:
        image = np.stack([image, image, image], axis=-1)
    if image.shape[2] == 3:
        image = np.concatenate([image, np.full(image.shape[:2] + (1,), 255, dtype=image.dtype)], axis=2)
    return image


def main(argv):
    if argv[:1] == ["--pair"] and len(argv) == 3:
        print(f"{ssim(read_png(argv[1]), read_png(argv[2])):.6f}")
        return 0
    check = argv == ["--check"]
    if argv and not check:
        print("\n".join(__doc__.strip().splitlines()[2:5]), file=sys.stderr)
        return 2
    files, document = build()
    if check:
        stale = [n for n, data in files.items()
                 if not os.path.exists(os.path.join(PAIRS, n)) or open(os.path.join(PAIRS, n), "rb").read() != data]
        if not os.path.exists(REFERENCE) or open(REFERENCE).read() != document:
            stale.append(os.path.basename(REFERENCE))
        for name in stale:
            print(f"differs: {name}")
        return 3 if stale else 0
    os.makedirs(PAIRS, exist_ok=True)
    for name, data in files.items():
        with open(os.path.join(PAIRS, name), "wb") as handle:
            handle.write(data)
    with open(REFERENCE, "w") as handle:
        handle.write(document)
    for entry in json.loads(document)["pairs"]:
        print(f"{entry['name']:<14} {entry['ssim']:.6f}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
