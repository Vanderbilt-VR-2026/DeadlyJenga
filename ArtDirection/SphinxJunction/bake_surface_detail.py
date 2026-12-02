"""Bake Sphinx Junction's repeating linear sandstone, timber and pigment relief.

Run with NumPy and Pillow. Pass the Unity destination PNG as the only argument.
The three channels are material data, not a colour image.
"""

import sys

import numpy as np
from PIL import Image


SIZE = 4096
RANDOM = np.random.default_rng(30291)


def noise(width, height):
    lattice = RANDOM.random((height, width), dtype=np.float32) - np.float32(.5)
    # Wrap the cubic filter beyond each edge before resampling.
    padded = np.pad(lattice, 2, mode="wrap")
    padded_image = Image.fromarray(padded)
    box = (2, 2, 2 + width, 2 + height)
    return np.asarray(padded_image.resize((SIZE, SIZE), Image.Resampling.BICUBIC, box=box))


def material(octaves):
    detail = np.full((SIZE, SIZE), .5, dtype=np.float32)
    for width, height, strength in octaves:
        detail += noise(width, height) * strength
    return detail


stone = material(((12, 20, .36), (38, 48, .32), (114, 126, .21), (360, 320, .11)))
# Stone pores are irregular with subdued deposits between them.
stone -= np.maximum(0, noise(154, 200) - .16) ** 2 * 1.6
wood = material(((6, 32, .28), (12, 144, .28), (47, 410, .29), (120, 780, .13)))
wood -= np.maximum(0, noise(25, 188) - .22) ** 2 * 1.8
pigment = material(((22, 24, .31), (67, 64, .29), (220, 170, .24), (560, 510, .11)))
texture = np.stack([np.rint(255 * np.clip(channel, 0, 1)).astype(np.uint8)
                    for channel in (stone, wood, pigment)], axis=-1)
Image.fromarray(texture).save(sys.argv[1], compress_level=6)
