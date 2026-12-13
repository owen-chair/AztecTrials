"""Build repeatable albedo and the vegetation-edge mask, using the same minimum-cut
texture wrap as the lava cave. The mask shares limestone alpha, so it costs no sampler.
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, map_coordinates

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "LavaCave"))
from bake_basalt import loop_edge

DEST = HERE.parents[1] / "AztecTrials/Assets/Models/azec/Canyon Escarpments"


def wrapped(name, size):
    pixels = np.asarray(Image.open(HERE / name).convert("RGB"), dtype=float)
    pixels = loop_edge(loop_edge(pixels, 0, 96), 1, 96)
    return Image.fromarray(np.uint8(pixels)).resize((size, size), Image.Resampling.LANCZOS)


def make():
    n = 1024
    rng = np.random.default_rng(2240)

    def field(sy, sx):
        a = gaussian_filter(rng.standard_normal((n, n)), (sy, sx), mode="wrap")
        return a / a.std()

    y, x = np.mgrid[:n, :n]
    warp = field(25, 37) * 8 + field(9, 12) * 2
    branches = map_coordinates(field(42, 7), [y, x + warp], mode="grid-wrap", order=1)
    fringe = 0.60 * branches + 0.40 * field(11, 9) + 0.20 * field(4, 3) + 0.13 * field(1, 1)
    alpha = np.uint8(np.clip(0.47 + 0.21 * fringe, 0, 1) * 255)
    rock = wrapped("Karst bedding.jpg", n).convert("RGBA")
    rock.putalpha(Image.fromarray(alpha))
    rock.save(DEST / "Weathered limestone.png", optimize=True)
    wrapped("Climbing leaves.jpg", 512).save(DEST / "Cliff creepers.png", optimize=True)


if __name__ == "__main__":
    make()
