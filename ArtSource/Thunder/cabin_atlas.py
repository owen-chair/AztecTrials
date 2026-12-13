"""Tiles for the Thunder cab's fixed trim. Append to the existing 2048² atlas."""

import math
import random


def grapple_print(atlas):
    """A padded face print and enamel swatch in the unused top-right atlas margin."""
    from pathlib import Path
    from PIL import Image, ImageDraw, ImageFont

    face = Image.new("RGB", (336, 400), (51, 49, 45))
    draw = ImageDraw.Draw(face)
    grain = random.Random(8604)
    for y in range(face.height):
        for x in range(face.width):
            v = grain.choice((-2, -1, 0, 0, 1, 2))
            face.putpixel((x, y), (51 + v, 49 + v, 45 + v))

    def legend(x, y, caption, size, color):
        try:
            font = ImageFont.truetype("arialbi.ttf", size)
        except OSError:
            bundled = Path("AztecTrials/Assets/TextMesh Pro/Fonts/LiberationSans.ttf")
            font = ImageFont.truetype(str(bundled), size)
        draw.text((8 + x, 8 + y), caption, font=font, fill=color, anchor="mm")

    ivory = (240, 229, 204)
    legend(160, 26, "GRAPPLE", 31, ivory)
    for y, caption in ((94, "ON"), (291, "OFF")):
        draw.line((204, y + 8, 219, y + 8), fill=ivory, width=3)
        legend(256, y, caption, 27, ivory)
    legend(201, 363, "SLIDE", 25, (241, 176, 79))
    atlas.paste(face, (1536, 4))
    enamel = Image.new("RGB", (128, 128))
    for y in range(enamel.height):
        sheen = max(0, min(1, (y - 8) / 112)) ** 26
        for x in range(enamel.width):
            roll = max(0, min(1, (x - 8) / 112))
            enamel.putpixel((x,y), (int(159 + 80*roll + 15*sheen),
                                    int(23 + 37*roll + 75*sheen),
                                    int(20 + 28*roll + 56*sheen)))
    atlas.paste(enamel, (1892, 4))


def sight_print(atlas):
    from PIL import Image, ImageDraw, ImageFont
    from pathlib import Path

    # The other prints occupy x<1872 or y<132. Keep a mip gutter around this legend.
    face = Image.new("RGB", (174, 58), (54, 52, 48))
    draw = ImageDraw.Draw(face)
    for y, text, size, color in ((18, "CROSSHAIR", 23, (240, 229, 204)),
                                 (40, "HOLD 2s", 16, (241, 176, 79))):
        try:
            font = ImageFont.truetype("arialbi.ttf", size)
        except OSError:
            font = ImageFont.truetype(str(Path("AztecTrials/Assets/TextMesh Pro/Fonts/LiberationSans.ttf")), size)
        draw.text((87, y), text, font=font, fill=color, anchor="mm")
    atlas.paste(face, (1872, 144))


CABIN_TILES = (
    ("cab_enamel", (95, 97, 69)),
    ("dash_pad", (65, 65, 63)),
    ("bucket_weave", (106, 106, 78)),
    ("bucket_vinyl", (59, 62, 60)),
    ("belt_web", (62, 67, 59)),
    ("mat_ribs", (50, 52, 48)),
    ("cargo_net", (63, 61, 49)),
    ("panel_lid", (92, 94, 68)),
    ("door_press", (92, 94, 67)),
    ("fastener", (98, 96, 78)),
    ("belt_tab", (139, 61, 49)),
    ("instrument_blank", (12, 15, 15)),
)


def cabin_tiles(image, first):
    from PIL import Image, ImageDraw

    rng = random.Random(0x9E3779)

    def tone(rgb, d):
        return tuple(max(0, min(255, round(c + d))) for c in rgb)

    for n, (name, base) in enumerate(CABIN_TILES, first):
        if name == "instrument_blank":
            # The unused corners inside the clipped LCD share its substrate.
            x = 1536 + 128 * (n % 4)
            y = image.height - 128 * (n // 4 + 1)
            image.paste(base, (x, y, x + 128, y + 128))
            continue
        tile = Image.new("RGB", (128, 128))
        for y in range(128):
            for x in range(128):
                v = rng.gauss(0, 3.1)
                f = (
                    math.sin(x * 0.114 + y * 0.048) + math.sin(x * 0.052 - y * 0.071)
                ) * 1.1
                if name in ("bucket_weave", "belt_web"):
                    v += (
                        ((x // 2 + y // 2) % 2 * 2 - 1) * 2.3
                        + (x % 3 == 0) * 2
                        - (y % 3 == 0) * 2.5
                    )
                if name in ("dash_pad", "bucket_vinyl"):
                    v += (1 if ((x + y * 3) % 7) < 2 else -1) * 2.7
                tile.putpixel((x, y), tone(base, v + f))
        q = ImageDraw.Draw(tile)
        if name == "mat_ribs":
            # Restrained moulded channels, moulding lip and grippy heel pad.
            q.rounded_rectangle((6, 7, 121, 121), 8, outline=tone(base, -14), width=2)
            q.rounded_rectangle((8, 9, 119, 119), 7, outline=tone(base, 10), width=1)
            for j in range(11):
                y = 17 + j * 9
                for x0, x1, sign in ((14, 60, 1), (68, 114, -1)):
                    pts = [
                        (x0, y),
                        (x0 + 4, y + sign * 2),
                        (x1 - 4, y + sign * 2),
                        (x1, y),
                    ]
                    q.line(pts, fill=tone(base, -13), width=2)
                    q.line([(x, y + 1) for x, y in pts], fill=tone(base, 10), width=1)
        if name == "cargo_net":
            for x in range(6, 129, 18):
                q.line((x + 2, 5, x + 2, 123), fill=tone(base, -19), width=4)
                q.line((x, 5, x, 123), fill=tone(base, 17), width=3)
            for y in range(8, 129, 24):
                q.line((4, y + 2, 124, y + 2), fill=tone(base, -21), width=4)
                q.line((4, y, 124, y), fill=tone(base, 14), width=4)
        if name in ("cab_enamel", "door_press", "panel_lid"):
            for j in range(77):
                x, y = rng.randrange(6, 122), rng.randrange(6, 122)
                strength = rng.randint(-10, 17)
                q.line(
                    (x, y, x + rng.randrange(1, 4), y + rng.choice((0, 0, 1))),
                    fill=tone(base, strength),
                )
            if name == "door_press":
                for y in (85, 100):
                    pts = [(9, y - 6), (18, y), (111, y)]
                    q.line(pts, fill=tone(base, -14), width=2)
                    q.line([(x, y + 2) for x, y in pts], fill=tone(base, 9), width=1)
        if name == "belt_web":
            for x in (10, 11, 116, 117):
                q.line((x, 5, x, 123), fill=tone(base, -12), width=1)
        if name == "fastener":
            q.ellipse((19, 19, 109, 109), fill=(43, 46, 43))
            q.ellipse((23, 22, 106, 105), fill=(115, 115, 100))
            q.ellipse((29, 29, 99, 99), fill=(81, 82, 74))
            q.line((50, 78, 78, 50), fill=(45, 48, 45), width=8)
        x = 1536 + 128 * (n % 4)
        y = image.height - 128 * (n // 4 + 1)
        image.paste(tile, (x, y))
