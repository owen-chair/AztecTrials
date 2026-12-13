"""Prepare unlit botanical scans and compound leaf sprays for the shared cutout atlas."""

import itertools
import math
from pathlib import Path

import numpy as np
from foliage_atlas import bleed
from PIL import Image, ImageDraw

SIZE = 2048
CELL_W, CELL_H, BORDER = 512, 448, 10
PEPPER, FERN, STRAP, ARUM, XIAT, TWIG, THICKET, FERN_SPRAY = range(8)


def uv(kind, u, v):
    x, y = kind % 4 * CELL_W, kind // 4 * CELL_H
    return (
        (x + BORDER + u * (CELL_W - 2 * BORDER)) / SIZE,
        1 - (y + BORDER + (1 - v) * (CELL_H - 2 * BORDER)) / SIZE,
    )


def lay(canvas, leaf, origin, tip, width, tint):
    """Position a scanned petiole at its branch socket."""
    delta = np.subtract(tip, origin)
    height = max(1, int(np.linalg.norm(delta)))
    patch = leaf.resize((max(1, int(width)), height), Image.Resampling.LANCZOS)
    pix = np.array(patch)
    pix[:, :, :3] = np.clip(pix[:, :, :3] * np.array(tint), 0, 255).astype("uint8")
    patch = Image.fromarray(pix)
    angle = math.atan2(delta[0], -delta[1])
    patch = patch.rotate(-math.degrees(angle), Image.Resampling.BICUBIC, expand=True)
    center = (np.array(origin) + tip) * 0.5
    canvas.alpha_composite(
        patch, (round(center[0] - patch.width / 2), round(center[1] - patch.height / 2))
    )


def compound(leaf, sprig):
    canvas = Image.new("RGBA", (600, 680))
    if sprig:
        axis = [(286, 660), (305, 522), (276, 371), (309, 199), (285, 73)]
        pen = ImageDraw.Draw(canvas)
        for i, (a, b) in enumerate(itertools.pairwise(axis)):
            pen.line((a, b), fill=(81, 77, 43, 255), width=9 - 2 * i)
        shoots = [
            (axis[1], (50, 339), 180),
            (axis[1], (540, 295), 201),
            (axis[2], (100, 150), 172),
            (axis[2], (488, 125), 181),
            (axis[3], (285, 18), 136),
        ]
    else:
        shoots = [
            ((279, 652), (30, 352), 128),
            ((285, 650), (566, 300), 150),
            ((282, 655), (140, 88), 159),
            ((279, 651), (419, 59), 152),
            ((286, 654), (278, 18), 135),
        ]
    for i, (base, end, w) in enumerate(shoots):
        lime = 0.92 + 0.024 * i
        lay(canvas, leaf, base, end, w, (lime, min(1, lime + 0.014), 0.87 + 0.035 * i))
    return canvas


def trimmed(im):
    mask = im.getchannel("A")
    box = mask.point(lambda a: 255 if a > 60 else 0).getbbox()
    if box is None:
        raise ValueError("Empty botanical specimen")
    return im.crop(box)


def make_atlas(source: Path):
    src = Image.open(source).convert("RGBA")
    sw, sh = src.size
    leaves = []
    for i in range(6):
        x, y = i % 3, i // 3
        leaf = trimmed(
            src.crop((x * sw // 3, y * sh // 2, (x + 1) * sw // 3, (y + 1) * sh // 2))
        )
        leaves.append(leaf)
    heroes = Image.open(source.with_name("canopy-leaves.png")).convert("RGBA")
    # Find the transparent gutter. One specimen's basal lobe crosses the image midpoint.
    coverage = np.count_nonzero(np.asarray(heroes.getchannel("A")) > 60, axis=0)
    lo, hi = heroes.width * 47 // 100, heroes.width * 55 // 100
    gutters = np.flatnonzero(coverage[lo:hi] == coverage[lo:hi].min())
    split = lo + int(np.median(gutters))
    # The two larger scans preserve the leaf veins and leaflet notches at hand distance.
    leaves[ARUM] = trimmed(heroes.crop((0, 0, split, heroes.height)))
    leaves[FERN] = trimmed(heroes.crop((split, 0, heroes.width, heroes.height)))
    for index, pigment in [
        (PEPPER, (0.85, 1.04, 1.04)),
        (ARUM, (0.91, 1.01, 1.02)),
        (TWIG, (0.87, 1.00, 0.98)),
        (FERN, (0.94, 0.99, 0.99)),
    ]:
        pixels = np.array(leaves[index])
        rgb = pixels[:, :, :3].astype(float) * pigment
        if index in (FERN, ARUM):
            luminance = rgb @ np.array([0.24, 0.66, 0.10])
            rgb = 0.82 * rgb + 0.18 * luminance[:, :, None] * np.array(
                [1.03, 1.00, 0.83]
            )
        pixels[:, :, :3] = np.clip(rgb, 0, 255).astype("uint8")
        leaves[index] = Image.fromarray(pixels)
    leaves += [
        trimmed(compound(leaves[TWIG], True)),
        trimmed(compound(leaves[FERN], False)),
    ]
    atlas = Image.new("RGBA", (SIZE, SIZE))
    edges = []
    for i, leaf in enumerate(leaves):
        tile = leaf.resize(
            (CELL_W - 2 * BORDER, CELL_H - 2 * BORDER), Image.Resampling.LANCZOS
        )
        # The border carries adjacent pigment, so mip filters never see a black outline.
        padded = Image.new("RGBA", (CELL_W, CELL_H))
        padded.paste(tile, (BORDER, BORDER))
        atlas.paste(bleed(padded, 9), (i % 4 * CELL_W, i // 4 * CELL_H))
        edges.append(np.asarray(tile.getchannel("A")) > 70)
    return atlas, edges


def strip_edges(mask, steps):
    """Trim geometry to the scanned outline; include both adjacent spans at a bend."""
    h, w = mask.shape
    spans = []
    for a, b in itertools.pairwise(steps):
        row0 = max(0, int((1 - b) * h) - 1)
        row1 = min(h, int((1 - a) * h) + 2)
        xs = np.nonzero(mask[row0:row1])[1]
        spans.append(
            (max(0, xs.min() / w - 0.014), min(1, (xs.max() + 1) / w + 0.014))
            if len(xs)
            else (0.47, 0.53)
        )
    return [
        (min(a[0], b[0]), max(a[1], b[1]))
        for a, b in zip([spans[0]] + spans, spans + [spans[-1]])
    ]
