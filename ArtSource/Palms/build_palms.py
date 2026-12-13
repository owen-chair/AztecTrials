"""Generate all palm meshes, crown views and shared textures for the Unity importer."""

import argparse
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

# Share the broadleaf's cutout raster, colour dilation and mesh representation.
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Tree1"))
from build_tree import capture
from foliage_atlas import bleed
from palm_forms import FORMS, add_part, crown, leaves, wood
from palm_surfaces import surface

ELEVATIONS = (-12, 48)
TILE = 128


def bundle_shape(mesh, name, frame=None):
    def flat(values):
        return np.around(np.asarray(values, float), 6).flatten().tolist()

    shape = {
        "name": name,
        "positions": flat(mesh.pos),
        "uv": flat(mesh.uv),
        "normals": flat(mesh.normals),
        "rgb": np.rint(np.clip(mesh.colors, 0, 1) * 255).astype(int).flatten().tolist(),
        "indices": np.asarray(mesh.tri).flatten().tolist(),
    }
    if frame is not None:
        shape["crownFrame"] = flat(frame)
    return shape


def add_crown_card(mesh, centre, half, index):
    quad = []
    for u, v in ((0, 0), (0, 1), (1, 1), (1, 0)):
        p = centre + np.array([(u - 0.5) * 2 * half, (v - 0.5) * 2 * half, 0])
        # The shader decodes the species row and the four corners in the palm material variant.
        # Filtering merges adjacent pinnae at distance. Match the colour and
        # coverage of the transition while leaving the light direction to Unity.
        quad.append(mesh.vert(p, (2 + u, index * 2 + v), (0.96, 0.96, 0.96)))
    mesh.face(*quad)


def build(project):
    dest = project / "Temp/PalmAuthoring"
    dest.mkdir(exist_ok=True, parents=True)
    atlas = surface(project / "Assets/Models/azec/trees")
    directions = Image.new("RGB", (512, 256), (128, 255, 128))
    meshes = []
    for species, form in enumerate(FORMS):
        leaf_set = leaves(form, species)
        near_crown = crown(form, leaf_set, 0)
        centre = np.asarray(form.path[-1][:3])
        half = (
            float(np.linalg.norm(np.asarray(near_crown.pos) - centre, axis=1).max())
            * 1.025
        )
        print("Palm", species + 1, form.name, flush=True)
        for level in range(4):
            mesh = wood(form, level)
            frame = None
            if level < 3:
                add_part(
                    mesh, near_crown if level == 0 else crown(form, leaf_set, level)
                )
            else:
                # The curved trunk remains 3D and attached, including at skyline distances.
                add_crown_card(mesh, centre, half, species)
                frame = [*centre, 2 * half]
            name = f"Palm {species + 1} LOD {level}"
            meshes.append(bundle_shape(mesh, name, frame))
            print(
                f"  LOD {level}    {len(mesh.pos)} vertices    {len(mesh.tri)} triangles",
                flush=True,
            )
        for altitude, elevation in enumerate(ELEVATIONS):
            for direction in range(8):
                rgba, normals = capture(
                    near_crown,
                    atlas,
                    centre,
                    half,
                    45 * direction,
                    elevation,
                    256,
                    True,
                )
                x = (altitude * 8 + direction) * TILE
                y = (3 + species) * TILE
                tile = bleed(rgba[-1].resize((TILE, TILE), Image.Resampling.LANCZOS), 7)
                tile.putalpha(tile.getchannel("A").point(lambda a: round(a * 0.87)))
                atlas.paste(tile, (x, y))
                normal = bleed(
                    normals[-1].resize(
                        (TILE // 4, TILE // 4), Image.Resampling.LANCZOS
                    ),
                    4,
                )
                directions.paste(normal.convert("RGB"), (x // 4, y // 4))
    atlas.save(dest / "Palm Atlas.png", optimize=True)
    directions.save(dest / "Palm Crown Normals.png", optimize=True)
    (dest / "meshes.json").write_text(
        json.dumps({"meshes": meshes}, separators=(",", ":")), encoding="utf-8"
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    build(parser.parse_args().project.resolve())
