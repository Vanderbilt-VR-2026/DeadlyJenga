"""Bake the Sphinx Junction horizon strip atlas and the close-range sand detail tile.

Run from the repository root:  py -3 ArtDirection/SphinxJunction/bake_horizon_strips.py
Writes Assets/_DeadlyJenga/Presentation/Visuals/Resources/SphinxJunctionHorizonStrips.png (2048 x 1024 RGBA)
and SphinxJunctionSandDetail.png (512 x 512 RGB). Both tile horizontally; the detail tile also tiles vertically.
Colours are sampled by eye from CanyonSunset4K's horizon band so the strips sit inside the painted sky.

Atlas rows (256 px each, top to bottom in the image):
  0 near dunes, 1 mesas and buttes, 2 distant pyramids on dunes, 3 far hazy ridge.
"""
import math
import os
import numpy as np
from PIL import Image

W, ROW = 2048, 256
OUT = "Assets/_DeadlyJenga/Presentation/Visuals/Resources"
rng = np.random.default_rng(72)


def periodic(x, terms):
    """Sum of sines whose integer frequencies repeat exactly once across the tile."""
    return sum(a * np.sin(2 * math.pi * f * x + p) for f, a, p in terms)


def lerp(a, b, t):
    t = np.clip(t, 0, 1)[..., None]
    return np.asarray(a) * (1 - t) + np.asarray(b) * t


def row_canvas():
    return np.zeros((ROW, W, 4), np.float32)


def fill(canvas, top, color_fn):
    """Fill every column below its silhouette top (pixels from the row top) and anti-alias the edge."""
    y = np.arange(ROW)[:, None].astype(np.float32)
    alpha = np.clip(y - top[None, :] + .5, 0, 1)
    rgb = color_fn(y)
    canvas[..., :3] = rgb
    canvas[..., 3] = alpha
    return canvas


x = np.arange(W) / W
yy = np.arange(ROW)[:, None].astype(np.float32)

# Row 0: windward and leeward dunes, lit from the low western sun (left in the strip).
crest = periodic(x, [(5, 20, .3), (9, 11, 1.7), (14, 6, 2.2), (23, 2.5, .4)])
saw = np.sin(2 * math.pi * 7 * x + .5) + .35 * np.sin(4 * math.pi * 7 * x + 1.0)
dune = 150 - crest - 10 * saw
slope = np.convolve(np.pad(np.gradient(dune), 24, mode='wrap'), np.ones(49) / 49, 'same')[24:-24]
def dunes_color(y):
    lit = np.clip(.5 + slope[None, :] * 2.2, 0, 1)
    depth = np.clip((y - dune[None, :]) / 90, 0, 1)
    ripple = .012 * np.sin(y * .9 + 40 * np.sin(2 * math.pi * 3 * x[None, :]))
    c = lerp((.80, .42, .31), (.98, .64, .33), lit)
    c = lerp(c, (.93, .55, .30), depth * .6)
    return c + ripple[..., None]
r0 = fill(row_canvas(), dune, dunes_color)

# Row 1: flat-topped mesas with cliff faces, talus skirts and stratified ledges.
top1 = np.full(W, 250.0)
face = np.zeros(W)
for cx, half, height, seed in [(.07, .045, 150, 1), (.21, .02, 110, 2), (.36, .07, 175, 3), (.47, .012, 135, 4),
                                (.58, .05, 120, 5), (.73, .085, 160, 6), (.86, .018, 125, 7), (.94, .035, 95, 8)]:
    d = np.abs(((x - cx + .5) % 1) - .5)
    cap = height + 4 * np.sin(2 * math.pi * 31 * x + seed)
    talus = np.clip((d - half) / (half * .9 + .02), 0, 1)
    h = np.where(d < half, cap, cap * (1 - talus) ** 1.7 * .62)
    top = 236 - h
    better = top < top1
    face = np.where(better, np.sign(cx - x), face)
    top1 = np.minimum(top1, top)
top1 = np.minimum(top1, 236 - 22 - periodic(x, [(11, 6, .2), (19, 3, 1.1)]))
def mesa_color(y):
    lit = np.clip(.45 - .35 * face[None, :], 0, 1)
    strata = .02 * np.sin(y * .35 + 3 * np.sin(2 * math.pi * 6 * x[None, :])) + .012 * np.sin(y * 1.3)
    c = lerp((.55, .30, .38), (.90, .56, .38), lit)
    base = np.clip((y - 200) / 36, 0, 1)
    c = lerp(c, (.86, .50, .34), base * .7)
    return c + strata[..., None]
r1 = fill(row_canvas(), top1, mesa_color)

# Row 2: three limestone pyramids per tile on a low dune line, west faces in sunlight.
top2 = 236 - 16 - periodic(x, [(6, 6, .9), (13, 3, .1)])
lit2 = np.full(W, .55)
for cx, half, height in [(.16, .07, 150), (.27, .035, 78), (.62, .09, 190), (.84, .045, 100)]:
    d = ((x - cx + .5) % 1) - .5
    h = height * np.clip(1 - np.abs(d) / half, 0, 1)
    top = 236 - h
    better = top < top2
    lit2 = np.where(better, np.where(d < 0, .95, .18), lit2)
    top2 = np.minimum(top2, top)
def pyramid_color(y):
    stone = lerp((.66, .42, .44), (.99, .76, .49), lit2[None, :].repeat(ROW, 0))
    courses = .025 * (np.sin(y * 2.4) > .6)
    sand = np.clip((y - 214) / 18, 0, 1)
    c = lerp(stone, (.93, .58, .34), sand)
    return c - courses[..., None]
r2 = fill(row_canvas(), top2, pyramid_color)

# Row 3: the far ridge line, already deep in haze.
top3 = 236 - 40 - periodic(x, [(4, 18, 1.2), (7, 12, .4), (17, 6, 2.6), (29, 3, .9)])
top3 = np.minimum(top3, 236 - 8)
def ridge_color(y):
    t = np.clip((y - top3[None, :]) / 60, 0, 1)
    return lerp((.84, .52, .55), (.92, .60, .50), t)
r3 = fill(row_canvas(), top3, ridge_color)

atlas = np.concatenate([r0, r1, r2, r3], axis=0)
atlas[..., :3] = np.clip(atlas[..., :3], 0, 1)
# Transparent texels keep the edge colour so mip filtering does not pull in black.
for r in range(4):
    block = atlas[r * ROW:(r + 1) * ROW]
    first = np.argmax(block[..., 3] > .5, axis=0)
    for c in range(W):
        block[:first[c], c, :3] = block[first[c], c, :3]
os.makedirs(OUT, exist_ok=True)
Image.fromarray((atlas * 255 + .5).astype(np.uint8), "RGBA").save(os.path.join(OUT, "SphinxJunctionHorizonStrips.png"))

# Close-range sand detail: R/G carry a height-derived normal offset, B carries brightness.
N = 512
u = np.arange(N) / N
U, V = np.meshgrid(u, u)
height = np.zeros((N, N))
for _ in range(36):
    fx, fy = rng.integers(-24, 25, 2)
    if fx == 0 and fy == 0:
        continue
    amp = 1 / math.hypot(fx, fy) ** 1.15
    height += amp * np.sin(2 * math.pi * (fx * U + fy * V) + rng.uniform(0, 6.28))
# wind ripples: wavy bands, about eleven per tile
height += .55 * np.sin(2 * math.pi * (11 * V + .6 * np.sin(2 * math.pi * (2 * U + V))))
grain = rng.random((N, N))
grain = (grain + np.roll(grain, 1, 0) + np.roll(grain, 1, 1) + np.roll(np.roll(grain, 1, 0), 1, 1)) / 4
height = (height - height.min()) / (height.max() - height.min())
height = .82 * height + .18 * grain
gx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 6
gy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 6
detail = np.stack([np.clip(.5 + gx, 0, 1), np.clip(.5 + gy, 0, 1), np.clip(.35 + .5 * height, 0, 1)], -1)
Image.fromarray((detail * 255 + .5).astype(np.uint8), "RGB").save(os.path.join(OUT, "SphinxJunctionSandDetail.png"))
print("wrote strips and sand detail")
