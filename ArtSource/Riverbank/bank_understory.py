"""Low, interleaved boughs for the riverbank understorey, in upright plant space."""

import math
import random

import numpy as np
from bank_leaves import BORDER, CELL_H, CELL_W, SIZE, strip_edges, trimmed
from crown import Mesh, UP, unit
from foliage_atlas import bleed
from PIL import Image

SPRAY_H = 312
SPRAY_TOP = 2 * CELL_H
PEPPER, FERN, COFFEE, PALM = range(4)
BEDS = ("Pepper understory", "Fern understory")
ROWS = (0, 0.53, 1)
GOLDEN = 2.399963229728653


def lay_sprays(atlas, source):
    scan = Image.open(source).convert("RGBA")
    w, h = scan.size
    spans = []
    for i in range(4):
        x, y = i % 2 * w // 2, i // 2 * h // 2
        tile = trimmed(scan.crop((x, y, x + w // 2, y + h // 2))).resize(
            (CELL_W - BORDER * 2, SPRAY_H - BORDER * 2), Image.Resampling.LANCZOS
        )
        padded = Image.new("RGBA", (CELL_W, SPRAY_H))
        padded.paste(tile, (BORDER, BORDER))
        atlas.paste(bleed(padded, BORDER - 1), (i * CELL_W, SPRAY_TOP))
        spans.append(strip_edges(np.asarray(tile.getchannel("A")) > 70, ROWS))
    return spans


def spray(mesh, spans, kind, root, azimuth, run, lift, bow, width, twist, tone):
    """Cup a photographed branch across its midrib and rake it out from the crown."""
    forward = np.array([math.cos(azimuth), 0, math.sin(azimuth)])
    side = np.array([-forward[2], 0, forward[0]])
    root = np.asarray(root)
    rows = []
    for t, (left, right) in zip(ROWS, spans[kind]):
        arch = math.sin(math.pi * t)
        stem = root + forward * run * (0.61 * t + 0.39 * t * t)
        stem = stem + UP * (lift * t + bow * arch) + side * (twist * 0.23 * width * t * t)
        row = []
        for u in (left, 0.5, right):
            k = u - 0.5
            p = stem + side * k * width + UP * twist * k * width * (0.4 + 0.6 * t)
            # Curl the edges back in depth. Overlapping lobes retain real parallax
            # from the road and have continuous surfaces when seen from above.
            p = p - (forward * 0.52 + UP * 0.28) * (k * k * width * (0.82 + arch))
            n = unit(UP * (0.98 - 0.24 * t) + forward * (0.34 + 0.39 * t) + side * k * 0.91)
            uv = (
                (kind * CELL_W + BORDER + u * (CELL_W - 2 * BORDER)) / SIZE,
                1 - (SPRAY_TOP + BORDER + (1 - t) * (SPRAY_H - 2 * BORDER)) / SIZE,
            )
            pigment = tone * (0.82 + 0.18 * t)
            row.append(mesh.vert(p, uv, (pigment, pigment, pigment * 0.94), n))
        rows.append(row)
    for a, b in zip(rows, rows[1:]):
        for j in range(2):
            mesh.face(a[j], a[j+1], b[j+1], b[j])


def lower_leaves(mesh, index, spans):
    # Preserve the original detailed leaves, pivot and fit. Lower branches spread
    # around the existing plant's feet, scaled for both metre and centimetre FBXs.
    recipes = ((FERN, FERN, PEPPER, FERN), (PALM, COFFEE, PALM, PEPPER),
               (COFFEE, PEPPER, COFFEE), (FERN, COFFEE, FERN),
               (PEPPER, COFFEE, PEPPER, FERN, COFFEE), (PEPPER, PEPPER, FERN, COFFEE))
    points = np.asarray(mesh.pos)
    extent = np.ptp(points, axis=0)
    radius = 0.48 * (extent[0] + extent[2]) * 0.5
    base = np.array([0, min(0, points[:, 1].min() * 0.43), 0])
    for j, kind in enumerate(recipes[index]):
        heading = index * 1.8 + j * GOLDEN
        root = base + radius * np.array([0.10 * math.cos(heading), 0, 0.10 * math.sin(heading)])
        spray(mesh, spans, kind, root, heading, radius * (0.89 + 0.14 * (j % 3)),
              extent[1] * (0.23 + 0.085 * (j % 3)), extent[1] * 0.19,
              radius * (1.25 + 0.20 * (j % 2)), 0.20 * math.sin(heading), 0.96)
    return mesh


def lip_leaves(mesh, index, spans):
    # A second layer follows the shoulder of the bank beneath the original long
    # individual fronds. The uncovered tips still define the lowest silhouette.
    rng = random.Random(86106 + index)
    pattern = (FERN, PEPPER, FERN, FERN) if index == 0 else (PEPPER, COFFEE, PEPPER, FERN)
    for j, x in enumerate((-1.06, -0.42, 0.28, 0.97)):
        yaw = math.pi / 2 + rng.uniform(-0.63, 0.63)
        run = rng.uniform(0.91, 1.29) if index == 0 else rng.uniform(0.60, 0.76)
        spray(mesh, spans, pattern[j], (x, 0.035, -0.18), yaw, run,
              -rng.uniform(0.46, 0.96), rng.uniform(0.38, 0.58),
              rng.uniform(1.04, 1.49), rng.uniform(-0.21, 0.22), 0.95)
    return mesh


def bed(index, spans):
    rng = random.Random(17603 + index * 951)
    mesh = Mesh()
    # Unequally sized neighbouring crowns share one draw. Alternate upright fans
    # with lower outward-facing growth so the rim and the top both read as leaves.
    colonies = (
        ((-0.78, -0.15, 0.07), 1.10, 4), ((0.71, -0.19, -0.47), 0.96, 4),
        ((-0.02, -0.12, 0.58), 1.19, 5)
    ) if index == 0 else (
        ((0.46, -0.17, 0.38), 1.24, 5), ((-0.76, -0.16, -0.28), 1.04, 4),
        ((0.91, -0.18, -0.65), 0.81, 4)
    )
    species = (PEPPER, COFFEE, PEPPER, FERN, COFFEE) if index == 0 else (FERN, PALM, FERN, PEPPER, PALM)
    for colony, (root, size, count) in enumerate(colonies):
        phase = rng.uniform(0, math.tau)
        for j in range(count):
            rank = j / (count - 1)
            yaw = phase + j * GOLDEN + rng.uniform(-0.28, 0.28)
            w = size * rng.uniform(1.55, 2.16) * (1.07 - 0.15 * rank)
            spray(mesh, spans, species[(colony + j) % len(species)], root, yaw,
                  size * rng.uniform(1.16, 1.52) * (1.27 - 0.65 * rank),
                  size * rng.uniform(0.82, 1.07) * (0.39 + rank * (1.35 if index == 0 else 1.66)),
                  size * rng.uniform(0.45, 0.76), w, rng.uniform(-0.29, 0.29), rng.uniform(0.91, 1.0))
    return mesh
