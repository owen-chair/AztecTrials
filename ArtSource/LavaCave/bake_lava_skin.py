"""Pack the repeatable material inputs for the lava surface. Run with Python, NumPy and Pillow.

ImageGen prompt for Molten folds source.png

Create a square, seamless, top-down photographic material swatch of an actively
flowing pāhoehoe lava surface. Flow runs left to right. Long folded charcoal
basalt skins tear into fine jagged ribbons, curl in small eddies and overlap with
glowing amber-orange melt visible between them. Vary the widths of the ribbons
and include fine ropy relief on the cooling skin. Distribute heat and crust
across the full tile. Flat orthographic material scan, no shore, horizon, smoke,
bloom, shadows cast by outside objects, text, or polygonal crack network.
"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

from bake_basalt import ASSETS, loop_edge


def bake():
    with Image.open(Path(__file__).with_name("Molten folds source.png")) as image:
        folds = np.asarray(image.convert("RGB"), dtype=np.float32)
    folds = loop_edge(loop_edge(folds, 1, 80), 0, 80)
    tile = Image.fromarray(np.uint8(folds)).resize((1024, 1024), Image.Resampling.LANCZOS)
    red, green, blue = np.asarray(tile, dtype=np.float32).transpose(2, 0, 1) / 255
    # Keep incandescence independent of pale highlights on solid basalt.
    heat = np.clip(.71 * (red - blue - .035) + .36 * green, 0, 1)
    grain = np.clip((.72 * blue + .28 * green - .018) / .51, 0, 1)
    heat_image = Image.fromarray(np.uint8(255 * heat))
    # Wrap the blur across tile edges. These large folds break up the repeated swatch.
    tiled = Image.fromarray(np.tile(np.asarray(heat_image), (3, 3)))
    low = tiled.filter(ImageFilter.GaussianBlur(31)).crop((1024, 1024, 2048, 2048))
    broad = np.clip((np.asarray(low, dtype=float) / 255 - .13) * 1.85, 0, 1)
    with Image.open(ASSETS / "Materials/Environment/Lava005/Lava_005_MASK.jpg") as mask:
        quiet_cracks = 255 - np.asarray(mask.convert("L").resize(tile.size, Image.Resampling.LANCZOS))
    packed = np.stack((np.asarray(heat_image), grain * 255, quiet_cracks, broad * 255), axis=-1)
    Image.fromarray(np.uint8(packed)).save(ASSETS / "Textures/Lava/Folded basalt.png", optimize=True)


if __name__ == "__main__":
    bake()
