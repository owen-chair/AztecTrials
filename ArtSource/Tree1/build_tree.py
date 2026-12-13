"""Rebuild Tree 1. Run with the Unity project path, then use Tools/Environment/Import Tree 1."""

import argparse
import json
from pathlib import Path

import numpy as np
from crown import (
    BOUGH_CENTRE,
    BOUGH_HALF,
    CENTRE,
    DEPTHS,
    ELEVATIONS,
    HALF_FRAME,
    assembled,
    basis,
    bough,
    impostor,
)
from foliage_atlas import CLUSTERS, bark_grain, bleed, surface_atlas
from PIL import Image


def capture(mesh, texture, centre, half, az, elevation, resolution, split=False):
    """Orthographic cutout raster with a separate depth buffer per slice."""
    right, up, front = basis(az, elevation)
    pts = np.asarray(mesh.pos) - centre
    xy = (
        np.column_stack((pts @ right, -(pts @ up))) * resolution / (2 * half)
        + resolution / 2
    )
    depth = pts @ front
    tex = np.asarray(texture, dtype=np.uint8)
    height, width = tex.shape[:2]
    raw_uv = np.asarray(mesh.uv)
    uvs = raw_uv * [width, -height] + [-0.5, height - 0.5]
    colors = np.asarray(mesh.colors)
    normals = np.asarray(mesh.normals)
    n = 2 if split else 1
    targets = np.zeros((n, resolution, resolution, 4), np.uint8)
    if split:
        normal_views = np.zeros_like(targets)
    buffers = np.full((n, resolution, resolution), -1.0e8, dtype=np.float32)
    for ids in np.asarray(mesh.tri):
        triangle = xy[ids]
        low = np.maximum(0, np.floor(triangle.min(axis=0)).astype(int))
        high = np.minimum(resolution, np.ceil(triangle.max(axis=0)).astype(int))
        if np.any(high <= low):
            continue
        a, b, c = triangle
        det = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(det) < 1.0e-7:
            continue
        x0, y0 = low
        x1, y1 = high
        py, px = np.mgrid[y0:y1, x0:x1]
        px = px + 0.5 - c[0]
        py = py + 0.5 - c[1]
        w0 = ((b[1] - c[1]) * px + (c[0] - b[0]) * py) / det
        w1 = ((c[1] - a[1]) * px + (a[0] - c[0]) * py) / det
        w2 = 1 - w0 - w1
        inside = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
        iy, ix = np.nonzero(inside)
        if not len(ix):
            continue
        weights = np.column_stack((w0[iy, ix], w1[iy, ix], w2[iy, ix]))
        u, v = (weights @ uvs[ids]).T
        ix0 = np.floor(u).astype(int).clip(0, width - 2)
        iy0 = np.floor(v).astype(int).clip(0, height - 2)
        fx = (u - ix0)[:, None]
        fy = (v - iy0)[:, None]
        sample = (tex[iy0, ix0] * (1 - fx) + tex[iy0, ix0 + 1] * fx) * (1 - fy) + (
            tex[iy0 + 1, ix0] * (1 - fx) + tex[iy0 + 1, ix0 + 1] * fx
        ) * fy
        z = weights @ depth[ids]
        # Keep the bole and its forks together at the pivot. Cutting bark across depth
        # planes produces a detached sliver when walking between capture headings.
        is_wood = np.max(raw_uv[ids, 0]) < 0.5 if split else False
        layers = (
            (z >= 0).astype(int) if split and not is_wood else np.zeros(len(z), int)
        )
        ys = iy + y0
        xs = ix + x0
        valid = (sample[:, 3] >= 100) & (z > buffers[layers, ys, xs])
        k, j, i = layers[valid], ys[valid], xs[valid]
        buffers[k, j, i] = z[valid]
        targets[k, j, i, :3] = np.clip(
            sample[valid, :3] * (weights[valid] @ colors[ids]), 0, 255
        ).astype(np.uint8)
        targets[k, j, i, 3] = 255
        if split:
            nk = weights[valid] @ normals[ids]
            nk /= np.maximum(1.0e-8, np.linalg.norm(nk, axis=1))[:, None]
            normal_views[k, j, i, :3] = (
                np.rint((nk * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8)
            )
            normal_views[k, j, i, 3] = 255
    if split:
        front = (buffers[1] > buffers[0])[:, :, None]

        def packed(slices):
            return [
                Image.fromarray(im)
                for im in [*slices, np.where(front, slices[1], slices[0])]
            ]

        return packed(targets), packed(normal_views)
    return Image.fromarray(targets[0])


def view_rect(index):
    return (
        (4 + index % 4, index // 4)
        if index < 16
        else ((index - 16) % 8, 4 + (index - 16) // 8)
    )


def write_mesh(mesh, name, static):
    uv = np.asarray(mesh.uv, float)
    if static:
        uv = uv * 0.5 + [0, 0.5]
    else:
        uv[:, 0] += 2

    def flat(values):
        return np.around(np.array(values, dtype=float), 6).flatten().tolist()

    return {
        "name": name,
        "positions": flat(mesh.pos),
        "uv": flat(uv),
        "normals": flat(mesh.normals),
        "rgb": np.rint(np.clip(mesh.colors, 0, 1) * 255).astype(int).flatten().tolist(),
        "indices": np.asarray(mesh.tri).flatten().tolist(),
    }


def build(project):
    dest = project / "Temp" / "Tree1Authoring"
    dest.mkdir(exist_ok=True, parents=True)
    folder = project / "Assets/Models/azec/trees/tree1"
    bark_grain(folder).save(dest / "Bark grain.png", optimize=True)
    surface = surface_atlas(folder / "treebark_gpt.png")
    template = bough()
    for k, (angle, elev) in enumerate(((0, 8), (90, 29))):
        baked = capture(template, surface, BOUGH_CENTRE, BOUGH_HALF, angle, elev, 504)
        box = CLUSTERS[k]
        surface.paste(
            bleed(baked.resize((252, 252), Image.Resampling.LANCZOS)),
            (box[0] + 2, box[1] + 2),
        )
    fine, middle = assembled()
    atlas = Image.new("RGBA", (2048, 2048))
    directions = Image.new("RGB", (512, 512), (128, 255, 128))
    atlas.paste(surface, (0, 0))
    for band, elev in enumerate(ELEVATIONS):
        for heading in range(8):
            imgs, normals = capture(
                fine, surface, CENTRE, HALF_FRAME, heading * 45, elev, 512, True
            )
            for mode, (im, normal) in enumerate(zip(imgs, normals)):
                col, row = view_rect(heading + 8 * (mode + band * 3))
                atlas.paste(
                    bleed(im.resize((256, 256), Image.Resampling.LANCZOS)),
                    (col * 256, row * 256),
                )
                tile = bleed(
                    normal.resize((64, 64), Image.Resampling.LANCZOS), 8
                ).convert("RGB")
                directions.paste(tile, (col * 64, row * 64))
    atlas.save(dest / "Tree 1 Atlas.png", optimize=True)
    directions.save(dest / "Tree 1 Crown Normals.png", optimize=True)
    meshes = [
        write_mesh(fine, "Tree 1 Branches", True),
        write_mesh(middle, "Tree 1 Boughs", True),
        write_mesh(impostor(range(len(DEPTHS))), "Tree 1 Crown slices", False),
        write_mesh(impostor([2]), "Tree 1 Silhouette", False),
    ]
    (dest / "meshes.json").write_text(
        json.dumps({"meshes": meshes}, separators=(",", ":")), encoding="utf-8"
    )
    for m in meshes:
        print(
            m["name"],
            len(m["positions"]) // 3,
            "vertices",
            len(m["indices"]) // 3,
            "triangles",
        )
    print(dest, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    build(parser.parse_args().project.resolve())
