"""Opaque finishes for the turret. Append these tiles after the existing cabin swatches."""

from math import exp, hypot
from random import Random

TURRET_TILES = ("turret_plate", "optic_lens", "turret_fittings", "turret_iron")


def turret_tiles(atlas, first):
    from PIL import Image

    grain = Random(6741)
    for index, name in enumerate(TURRET_TILES, first):
        image = Image.new("RGB", (128, 128))
        pixels = image.load()
        for y in range(128):
            for x in range(128):
                if name == "turret_plate":
                    # The UVs span the entire pressing, including its cutout.
                    rim = min(x - 5, 122 - x, y - 5, 122 - y)
                    nick = grain.uniform(3, 12) if 0 <= rim < 2 and grain.random() < 0.22 else 0
                    tone = grain.gauss(0, 3.2) + nick + (127 - y) * 0.026
                    color = (66 + tone, 73 + tone, 76 + tone)
                elif name == "turret_fittings":
                    tone = grain.gauss(0, 2.6) + 2.7 * (1 - y / 127)
                    color = (98 + tone, 88 + tone, 64 + tone)
                elif name == "turret_iron":
                    tone = grain.gauss(0, 2.1)
                    color = (29 + tone, 35 + tone, 39 + tone)
                else:
                    u, v = (x - 64) / 58, (y - 62) / 58
                    radius = hypot(u, v)
                    sky = exp(-((u + 0.27) ** 2 / 0.44 + (v + 0.36) ** 2 / 0.19))
                    glint = exp(-((u + 0.34) ** 2 / 0.074 + (v + 0.52) ** 2 / 0.008))
                    edge = max(0, min(1, (1 - radius) * 4))
                    color = (
                        12 + 17 * edge + 43 * sky + 28 * glint,
                        19 + 25 * edge + 59 * sky + 32 * glint,
                        24 + 33 * edge + 65 * sky + 34 * glint,
                    )
                pixels[x, y] = tuple(round(max(0, min(255, c))) for c in color)
        atlas.paste(image, (1536 + 128 * (index % 4), atlas.height - 128 * (index // 4 + 1)))
