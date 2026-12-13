"""Generate the riverbank plants and their direction-neutral distant views."""

import argparse
import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image

SOURCE = Path(__file__).resolve().parent
sys.path.insert(0, str(SOURCE.parent / "Tree1"))
sys.path.insert(0, str(SOURCE.parent / "Palms"))
from bank_forms import FORMS, fitted
from bank_fringe import FRINGE, fringe
from bank_leaves import SIZE, make_atlas
from bank_understory import BEDS, SPRAY_H, SPRAY_TOP, bed, lay_sprays, lip_leaves, lower_leaves
from build_palms import bundle_shape
from build_tree import capture
from crown import Mesh
from foliage_atlas import bleed

TILE = 84
COLUMNS = SIZE // TILE
SHEET_TOP = SPRAY_TOP + SPRAY_H
ELEVATIONS = (-38, 0, 38)


def fbx(vectors):
    points = np.asarray(vectors)
    return points[..., [0, 2, 1]] * [1, -1, 1]


def olive_understory(atlas):
    """Match the downhill canopy's olive midtones across leaf scans and distant views."""
    pixels = np.array(atlas)
    red, green, blue = np.moveaxis(pixels[:, :, :3].astype(np.float32), -1, 0)
    # Blend the greener specimens towards olive. Dry stems and yellow leaf tips
    # already sit on the warm side of the tree palette.
    leaf = np.clip((green - blue - 3) / 22, 0, 1)
    cool = np.maximum(green - red, 0)
    red += leaf * cool * .32
    # Thin undergrowth catches the same low sun, with fewer bright waxy highlights.
    shoulder = np.clip((green - 65) / 120, 0, 1)
    value = 1 - leaf * (.018 + .048 * shoulder)
    pixels[:, :, :3] = np.rint(np.stack((red, green, blue), axis=-1) * value[:, :, None]).clip(0, 255).astype(np.uint8)
    return Image.fromarray(pixels)


def outline(masks):
    """Enclose all 24 silhouettes and the filter footprint with up to ten vertices."""
    y, x = np.nonzero(np.any(masks, axis=0))
    pixels = np.stack(((x + 0.5) / TILE, 1 - (y + 0.5) / TILE), axis=1)
    phi = np.arange(32) * np.pi / 16
    normals = np.column_stack((np.cos(phi), np.sin(phi)))
    limits = (pixels @ normals.T).max(axis=0) + 1.55 / TILE

    def clip(poly, i):
        clipped = []
        for a, b in zip(poly, poly[1:] + poly[:1]):
            da = a @ normals[i] - limits[i]
            db = b @ normals[i] - limits[i]
            if da <= 0:
                clipped.append(a)
            if (da < 0) != (db < 0):
                clipped.append(a + da / (da - db) * (b - a))
        return clipped

    def area(poly):
        xy = np.array(poly)
        return abs(xy[:, 0] @ np.roll(xy[:, 1], -1) - xy[:, 1] @ np.roll(xy[:, 0], -1))

    hull = [np.array(p, dtype=float) for p in ((0, 0), (1, 0), (1, 1), (0, 1))]
    for i in range(0, 32, 4):
        hull = clip(hull, i)
    # Spend the two remaining cuts on the corners with the most unused area.
    choices = [i for i in range(32) if i % 4]
    for _ in range(2):
        i, hull = min(((i, clip(hull, i)) for i in choices), key=lambda pair: area(pair[1]))
        choices.remove(i)
    return hull


def build(project):
    dest = project / "Temp/RiverbankAuthoring"
    dest.mkdir(exist_ok=True, parents=True)
    atlas, masks = make_atlas(SOURCE / "leaf-specimens.png")
    normals = Image.new("RGB", (512, 512), (128, 255, 128))
    geometry = []
    spans = lay_sprays(atlas, SOURCE / "understory-sprays.png")
    species = [(name, lower_leaves(fitted(i, masks), i, spans)) for i, (name, *_) in enumerate(FORMS)]
    species.extend((name, lip_leaves(fringe(i, masks), i, spans)) for i, name in enumerate(FRINGE))
    species.extend((name, bed(i, spans)) for i, name in enumerate(BEDS))
    if SHEET_TOP + math.ceil(len(species) * 24 / COLUMNS) * TILE > SIZE:
        raise ValueError("The distance views do not fit in the bank atlas")
    for index, (name, near) in enumerate(species):
        pts = np.asarray(near.pos)
        middle = (pts.max(axis=0) + pts.min(axis=0)) * 0.5
        half = np.linalg.norm(pts - middle, axis=1).max() * 1.025
        sheets = []
        for elevation, pitch in enumerate(ELEVATIONS):
            for azimuth in range(8):
                pigment, normal = capture(
                    near, atlas, middle, half, 45 * azimuth, pitch, 192, True
                )
                tile = bleed(
                    pigment[-1].resize((TILE, TILE), Image.Resampling.LANCZOS), 6
                )
                cells = index * 24 + elevation * 8 + azimuth
                x = cells % COLUMNS * TILE
                y = SHEET_TOP + cells // COLUMNS * TILE
                atlas.paste(tile, (x, y))
                sheets.append(np.asarray(tile.getchannel("A")) > 60)
                n = bleed(
                    normal[-1].resize((TILE // 4, TILE // 4), Image.Resampling.LANCZOS),
                    3,
                )
                normals.paste(n.convert("RGB"), (x // 4, y // 4))
        card = Mesh()
        for u, v in outline(sheets):
            p = middle + np.array([(u - 0.5) * 2 * half, (v - 0.5) * 2 * half, 0])
            card.vert(fbx(p), (2 + u, index * 2 + v))
        card.face(*range(len(card.pos)))
        near.pos = fbx(pts).tolist()
        near.normals = fbx(near.normals).tolist()
        geometry.append(bundle_shape(near, name + " Leaves"))
        geometry.append(
            bundle_shape(card, name + " Distance", [*fbx(middle), 2 * half])
        )
        print(f"{name}: {len(near.pos)}/{len(card.pos)} vertices", flush=True)
    olive_understory(atlas).save(dest / "Bank Foliage.png", optimize=True)
    normals.save(dest / "Bank Leaf Directions.png", optimize=True)
    (dest / "meshes.json").write_text(
        json.dumps({"meshes": geometry}, separators=(",", ":"))
    )


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("project", type=Path)
    build(cli.parse_args().project.resolve())
