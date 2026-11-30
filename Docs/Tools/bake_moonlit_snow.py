"""Bake the seamless Moonlit Sugar snow color tile (standard-library only)."""
import math
from pathlib import Path
import random
import struct
import sys
import zlib


SIZE = 512
rng = random.Random(8993)


def grid(size):
    return [[rng.uniform(-1, 1) for _ in range(size)] for _ in range(size)]


def sample(values, u, v):
    size = len(values)
    x, y = u * size, v * size
    i, j = math.floor(x), math.floor(y)
    a, b = x - i, y - j
    a, b = a * a * (3 - 2 * a), b * b * (3 - 2 * b)
    lo = values[j % size]
    hi = values[(j + 1) % size]
    return (lo[i % size] * (1 - a) + lo[(i + 1) % size] * a) * (1 - b) + (
        hi[i % size] * (1 - a) + hi[(i + 1) % size] * a
    ) * b


def chunk(name, value):
    return (struct.pack(">I", len(value)) + name + value +
            struct.pack(">I", zlib.crc32(name + value)))


def bake(path):
    broad = grid(5)
    drifts = grid(13)
    grains = grid(71)
    pixels = bytearray()
    for y in range(SIZE):
        pixels.append(0)
        for x in range(SIZE):
            u, v = x / SIZE, y / SIZE
            drift = sample(drifts, u, v)
            shade = sample(broad, u, v) * 30 + drift * 16
            ridge = (sample(drifts, u + .012, v - .011) - drift) * 19
            grain = sample(grains, u, v) * 12 + rng.uniform(-5, 5)
            flake = 22 if rng.random() < .014 and drift > -.22 else 0
            luminance = 225 + shade + ridge + grain + flake
            for tint in (-9, -3, 4):
                pixels.append(max(0, min(255, round(luminance + tint))))
    hdr = struct.pack(">IIBBBBB", SIZE, SIZE, 8, 2, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", hdr) +
                     chunk(b"IDAT", zlib.compress(pixels, 9)) + chunk(b"IEND", b""))


if __name__ == "__main__":
    bake(Path(sys.argv[1]))
