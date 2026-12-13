"""Pigment, venation and twig sprays for the shared tree atlas (Pillow + NumPy)."""

import math
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SIZE = 1024
BARK = (0, 0, 512, 512)
SPRIGS = [(512 + 256 * (i % 2), 256 * (i // 2), 256, 256) for i in range(4)]
CLUSTERS = [(256 * (i % 4), 512 + 256 * (i // 4), 256, 256) for i in range(8)]


def texture_uv(box, u, v):
    x, y, w, h = box
    return ((x + 2 + u * (w - 4)) / SIZE, 1 - (y + h - 2 - v * (h - 4)) / SIZE)


def bleed(im, steps=4):
    """Extend neighbouring pigment through transparent texels without enlarging the mask."""
    src = np.array(im.convert("RGBA"))
    rgb = src[:, :, :3].copy()
    known = src[:, :, 3] > 0
    for _ in range(steps):
        padded = np.pad(known, 1)
        samples = np.pad(rgb.astype(np.uint16), ((1, 1), (1, 1), (0, 0)))
        h, w = known.shape
        count = np.zeros((h, w), np.uint16)
        total = np.zeros((h, w, 3), np.uint16)
        for dy, dx in ((1, 0), (1, 2), (0, 1), (2, 1)):
            mask = padded[dy : dy + h, dx : dx + w]
            count += mask
            total += samples[dy : dy + h, dx : dx + w] * mask[:, :, None]
        new = ~known & (count > 0)
        rgb[new] = total[new] // count[new, None]
        known |= new
    src[:, :, :3] = rgb
    return Image.fromarray(src)


def blade_pigments(path):
    """Sample venation from three of the original painted leaves, removing broad shading."""
    src = np.asarray(Image.open(path).convert("RGB"), dtype=float)
    t, v = np.mgrid[0:160, 0:80]
    t = 0.09 + 0.82 * t / 159
    v = (v / 79 * 2 - 1) * np.sin(np.pi * t) ** 0.75
    samples = []
    for start, end, width in (
        ((202, 832), (219, 965), 21),
        ((249, 650), (278, 817), 30),
        ((334, 309), (368, 461), 24),
    ):
        axis = np.subtract(end, start)
        side = np.array([-axis[1], axis[0]]) / np.linalg.norm(axis)
        xy = np.asarray(start) + t[:, :, None] * axis + v[:, :, None] * side * width
        colors = src[np.rint(xy[:, :, 1]).astype(int), np.rint(xy[:, :, 0]).astype(int)]
        green = colors[:, :, 1]
        smooth = np.asarray(
            Image.fromarray(green.astype(np.uint8)).filter(ImageFilter.GaussianBlur(7)),
            dtype=float,
        )
        samples.append(np.clip((green + 9) / (smooth + 9), 0.71, 1.32))
    return samples


def leaf(surface, start, end, width, color, bend, phase, pigment):
    start, end = np.asarray(start), np.asarray(end)
    along = end - start
    length = np.linalg.norm(along)
    if length < 1:
        return
    tangent = along / length
    side = np.array([-tangent[1], tangent[0]])
    lo = np.maximum(0, np.floor(np.minimum(start, end) - width * 1.8 - 2).astype(int))
    hi = np.minimum(
        [surface.shape[1], surface.shape[0]],
        np.ceil(np.maximum(start, end) + width * 1.8 + 2).astype(int),
    )
    if np.any(hi <= lo):
        return
    y, x = np.mgrid[lo[1] : hi[1], lo[0] : hi[0]]
    px, py = x - start[0], y - start[1]
    t = np.clip((px * tangent[0] + py * tangent[1]) / length, 0, 1)
    arc = np.sin(t * np.pi)
    lateral = (px * side[0] + py * side[1]) / width - bend * arc
    outline = (
        arc**0.84
        * (1.22 - 0.35 * t)
        * (1 + 0.039 * np.sin(25 * t + phase) + 0.014 * np.sin(47 * t))
    )
    inside = np.abs(lateral) < outline
    fold = 0.94 + 0.055 * (1 - np.abs(lateral)) + 0.07 * t
    rib = np.maximum(0, 1 - np.abs(lateral) * width / 1.12)
    across = np.clip(lateral / np.maximum(0.04, outline), -1, 1)
    distance = np.abs(np.mod((t - 0.21 * np.abs(across) ** 1.23) * 7 + 0.5, 1) - 0.5)
    veins = np.maximum(0, 1 - distance * 11) * (1 - np.minimum(1, np.abs(across)))
    freckle = 0.019 * np.sin(x * 1.7 + y * 0.32 + phase) * np.sin(y * 0.84 - x * 0.15)
    detail = pigment[
        np.rint(t * 159).astype(int), np.rint((across + 1) * 39.5).astype(int)
    ]
    blade = (
        np.asarray(color)[None, None, :]
        * ((fold + freckle + 0.115 * veins) * detail)[:, :, None]
    )
    blade += rib[:, :, None] * np.array([23, 21, 6])
    out = surface[lo[1] : hi[1], lo[0] : hi[0]]
    out[inside, :3] = np.clip(blade[inside], 0, 255).astype(np.uint8)
    out[inside, 3] = 255


def shoot(index, pigments):
    # A compound spray extends up from its attachment. Alternating lateral shoots overlap
    # at their bases and open out at their tips, so sky shows through the outer contour.
    size = 576
    rng = random.Random(314 + 31 * index)
    im = Image.new("RGBA", (size, size))
    pen = ImageDraw.Draw(im)
    palettes = [(66, 93, 43), (84, 109, 46), (74, 105, 56), (103, 121, 53)]
    base = np.array(palettes[index])
    leaves = []

    def pos(x, y):
        return np.array([size * (0.5 + x * 0.46), size * (0.97 - y * 0.94)])

    def joint(t):
        return np.array([0.10 * math.sin(t * 3.4 + index) * t + 0.08 * t, t])

    def stem(points, w, ink):
        pen.line([tuple(pos(*p)) for p in points], fill=ink, width=w, joint="curve")

    stem([joint(t / 20) for t in range(21)], 4, (105, 100, 64, 255))

    def bud(origin, vec, length, aspect, tone):
        sv = pos(*origin)
        ev = pos(*(origin + vec * length))
        col = base * rng.uniform(0.76, 1.23) + tone * np.array([28, 23, 3])
        leaves.append(
            (
                sv,
                ev,
                np.linalg.norm(ev - sv) * aspect,
                col,
                rng.uniform(-0.32, 0.32),
                rng.random() * 6,
                pigments[rng.randrange(len(pigments))],
            )
        )

    def twig_point(t, root, side_span, rise):
        return root + np.array(
            [side_span * t, rise * (t + 0.38 * math.sin(t * math.pi))]
        )

    for row in range(6):
        for sign in (-1, 1):
            h = 0.07 + row * 0.135 + rng.uniform(-0.028, 0.03)
            root = joint(h)
            reach = (0.71 - 0.28 * row / 4) * rng.uniform(0.85, 1.06)
            rise = rng.uniform(0.12, 0.22) * (1 - 0.12 * row / 4)

            side_span = sign * reach
            stem(
                [twig_point(t / 7, root, side_span, rise) for t in range(8)],
                3,
                (108, 103, 63, 255),
            )
            for k in range(7):
                t = 0.12 + k * 0.123
                ksign = (-1) ** (k + row + (sign == 1))
                angle = (0.77 if ksign > 0 else -0.56) + rng.uniform(-0.17, 0.18)
                vec = np.array([sign * math.cos(angle), math.sin(angle)])
                length = rng.uniform(0.195, 0.29) * (1 - 0.17 * row / 5)
                bud(
                    twig_point(t, root, side_span, rise),
                    vec,
                    length,
                    rng.uniform(0.17, 0.235),
                    h * 0.4 + 0.09 * ksign,
                )
            bud(
                twig_point(0.87, root, side_span, rise),
                np.array([sign * 0.84, 0.30]),
                0.18,
                0.19,
                h * 0.55,
            )
    for t in (0.78, 0.87, 0.93):
        for s in (-1, 1):
            bud(joint(t), np.array([s * 0.57, 0.69]), 0.12, 0.20, 0.82)
    surface = np.array(im)
    for args in leaves:
        leaf(surface, *args)
    return bleed(Image.fromarray(surface).resize((252, 252), Image.Resampling.LANCZOS))


def grain_channel(path):
    """Extract repeatable, zero-mean relief without the photographed lighting."""
    size, overlap = 1024, 96
    extent = size + overlap
    source = Image.open(path).convert("L").resize((extent, extent), Image.Resampling.LANCZOS)
    relief = np.asarray(source, np.float32) - np.asarray(source.filter(ImageFilter.GaussianBlur(22)), np.float32)
    blend = np.linspace(0, 1, overlap, dtype=np.float32)[:, None]
    for _ in range(2):
        relief[:overlap] = relief[size:] * (1 - blend) + relief[:overlap] * blend
        relief = relief[:size].T
    relief = (relief - relief.mean()) / max(1, relief.std())
    return Image.fromarray(np.clip(128 + 52 * relief, 0, 255).astype(np.uint8))


def bark_grain(folder):
    tree = grain_channel(folder / "treebark_gpt.png")
    palm = grain_channel(folder.parent / "palm1/Image_0.001.png")
    return Image.merge("RGB", (tree, palm, Image.new("L", tree.size)))


def bark(path):
    old = (
        np.asarray(Image.open(path).convert("L").resize((512, 512)), dtype=float) / 255
    )
    rng = np.random.default_rng(9517)
    y, x = np.mgrid[0:512, 0:512]
    a = 2 * np.pi * x / 512
    b = 2 * np.pi * y / 512

    def noise(nx, ny):
        grid = rng.random((ny, nx)).astype("float32")
        grid = np.pad(grid, ((2, 2), (2, 2)), mode="wrap")
        return np.asarray(
            Image.fromarray(grid).transform(
                (512, 512),
                Image.Transform.EXTENT,
                (2, 2, nx + 2, ny + 2),
                Image.Resampling.BICUBIC,
            )
        )

    sand = noise(27, 21)
    grain = noise(62, 17)
    fissure = np.maximum(0, 1 - np.abs(grain - 0.36) * 12) ** 2 * np.clip(
        (sand - 0.22) * 2, 0, 1
    )
    band = (
        0.98
        + 0.55 * (old - old.mean())
        + 0.13 * (noise(12, 9) - 0.5)
        - 0.17 * fissure
        + 0.095 * (sand - 0.5)
    )
    lichen = np.clip((sand + 0.16 * np.sin(3 * b + 4 * a) - 0.64) * 2.9, 0, 1)
    scars = Image.new("L", (512, 512))
    pen = ImageDraw.Draw(scars)
    for _ in range(175):
        x0, y0 = rng.uniform(0, 512, 2)
        length = rng.uniform(13, 88)
        phase = rng.uniform(-3, 3)
        line = [
            (
                x0
                + 0.071 * t
                + 1.7 * math.sin(t * 0.061 + phase)
                + 0.72 * math.sin(t * 0.18 + phase),
                y0 + t,
            )
            for t in np.linspace(0, length, 14)
        ]
        for xo in (-512, 0, 512):
            for yo in (-512, 0):
                pen.line(
                    [(x + xo, y + yo) for x, y in line],
                    fill=int(rng.uniform(55, 145)),
                    width=1,
                )
    band -= 0.30 * np.asarray(scars) / 255
    col = band[:, :, None] * np.array([119, 108, 91]) + lichen[:, :, None] * np.array(
        [15, 21, 12]
    )
    return Image.fromarray(np.clip(col, 0, 255).astype(np.uint8)).convert("RGBA")


def surface_atlas(bark_file):
    atlas = Image.new("RGBA", (SIZE, SIZE))
    atlas.paste(bark(bark_file), (0, 0))
    pigments = blade_pigments(bark_file.with_name("Image_1.png"))
    for i, (x, y, w, h) in enumerate(SPRIGS):
        atlas.paste(shoot(i, pigments), (x + 2, y + 2))
    return atlas
