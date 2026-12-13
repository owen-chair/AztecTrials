"""Water-worn limestone, sedge and riparian broadleaves grouped into native LOD patches."""

import math
from functools import lru_cache
from PIL import Image
import struct
import numpy as np
from scipy.spatial import ConvexHull
from waterline import cut_waterline
from bake_rapids import length, unit, UP, TAU, PROJECT, read_originals

SUN = unit(np.array([-0.81, 0.50, -0.30]))
ROCK = np.array([160.0, 145.0, 119.0])
GREEN = np.array([92.0, 115.0, 59.0])


class Mesh:
    def __init__(self):
        self.indices = []
        self.vertices = []
        self.keys = {}

    def point(self, pos, uv0, uv1, color):
        # A vertex is shared across coplanar facets with the same texture projection.
        v = (
            tuple(np.round(pos, 4))
            + tuple(np.round(np.r_[uv0, uv1], 7))
            + tuple(np.clip(np.round(color), 0, 255).astype(int))
        )
        k = self.keys.get(v)
        if k is None:
            k = len(self.vertices)
            self.keys[v] = k
            self.vertices.append(v)
        return k

    def write(self, f, pivot, scale=1.0):
        v = np.array(self.vertices)
        leaves = v[v[:, 10] == 0, 3:5]
        if leaves.size and (leaves.min() < 0 or leaves.max() > 1):
            raise ValueError("River leaf vertices must sample the interior of the foliage atlas")
        f.write(struct.pack("<ii", len(v), len(self.indices)))
        f.write(((v[:, :3] - pivot) / scale).astype("<f4").tobytes())
        f.write(v[:, 3:7].astype("<f4").tobytes())
        f.write(v[:, 7:].astype("B").tobytes())
        f.write(np.array(self.indices, "<u2").tobytes())


def sediment(v):
    x, y, z = v.T
    return (
        np.sin(x * 0.42 + y * 0.83 + z * 0.24) * 0.42
        + np.sin(y * 2.46 + z * 0.13) * 0.33
        + np.sin(x * 0.19 - z * 0.36 + y * 0.7) * 0.25
    )


def rock_mesh(out, v, ix, level, shade, water, tint, flow):
    # Smooth normals on rolled shoulders, with enough face normal left for fractured planes.
    tri = v[ix]
    cent = v.mean(axis=0)
    face = unit(np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]))
    reverse = np.sum(face * (tri.mean(axis=1) - cent), axis=1) < 0
    ix = ix.copy()
    ix[reverse] = ix[reverse, ::-1]
    face[reverse] *= -1
    welded, inv = np.unique(v.round(3), axis=0, return_inverse=True)
    normals = np.zeros_like(welded)
    for k in range(3):
        np.add.at(normals, inv[ix[:, k]], face)
    normals = unit(normals)[inv]
    facing = unit(normals[:, [0, 2]]) @ flow
    attack = np.clip(0.46 - 0.55 * facing, 0, 1)
    material_alpha = np.round(128 + 127 * attack)
    noise = sediment(v)
    localwet = v[:, 1] - water
    normallight = np.maximum(0, normals @ SUN) * 0.26 + 0.41 + 0.20 * np.maximum(0, normals[:, 1])
    base = tint[None, :] * (normallight * shade + 0.12 + noise * 0.035)[:, None]
    x, y, z = v.T
    cover = np.clip(
        0.41
        + 0.19 * np.sin(x * 0.35 - z * 0.23)
        + 0.17 * np.sin(x * 0.73 + z * 0.68)
        + 0.38 * np.clip(normals[:, 1], 0, 1)
        - 0.21 * (localwet < 0.7),
        0,
        1,
    )
    for ids, g in zip(ix, face):
        if np.all(localwet[ids] < -0.72):
            continue
        order = int(np.argmax(abs(g))) if level < 2 else 2
        coord = [(2, 1), (0, 2), (0, 1)][order]
        # Scale rock bedding by world metres, including around differently rotated outcrops.
        uvs = v[ids][:, coord] * np.array([0.078, 0.117]) + np.array([0.011, 0.021]) * v[ids, 1, None]
        lit = base[ids] * (0.88 + 0.17 * max(0, float(g @ SUN))) if level == 0 else base[ids]
        out.indices.extend(
            out.point(v[i], uv, (localwet[i], cover[i]), (*col, material_alpha[i]))
            for i, uv, col in zip(ids, uvs, lit)
        )


def worn_block(p, rx, rz, height, angle, seed, level):
    rng = np.random.default_rng(seed)
    n = (12, 8, 8 if max(rx, rz) >= 7 else 6)[level]
    phases = rng.uniform(0, TAU, 5)
    offset = rng.uniform(-0.22, 0.22, 2)
    r = np.array([[math.cos(angle), -math.sin(angle)], [math.sin(angle), math.cos(angle)]])
    verts = []
    ix = []
    rings = (
        [(-0.8, 0.70), (-0.04, 1.0), (0.44, 0.94), (0.79, 0.73), (0.98, 0.45)],
        [(-0.75, 0.75), (0.06, 1.0), (0.72, 0.8), (0.96, 0.44)],
        # Keep the waterline footprint and flattened crown even on the small gravel and sills.
        [(-0.28, 1.0), (0.67, 0.85), (0.96, 0.44)],
    )[level]
    for row, (h, rad) in enumerate(rings):
        for j in range(n):
            t = j * TAU / n + phases[0] * 0.19
            wave = 0.85 + 0.081 * math.cos(3 * t + phases[1]) + 0.065 * math.cos(5 * t + phases[2])
            # Soft rectilinear bedding with a broken corner and one long, rounded nose.
            point = np.array(
                [
                    math.copysign(abs(math.cos(t)) ** 0.79, math.cos(t)),
                    math.copysign(abs(math.sin(t)) ** 0.83, math.sin(t)),
                ]
            )
            planar = point * wave * rad + max(0, h) * offset
            planar += 0.033 * math.sin(t * 3 + row * 1.6 + phases[4]) * point
            x, z = r @ (planar * [rx, rz])
            y = h + (0.065 * math.sin(t * 2 + phases[3]) + 0.087 * point[0]) * rad
            verts.append([p[0] + x, p[1] + height * y, p[2] + z])
        if row:
            for j in range(n):
                a = (row - 1) * n + j
                b = (row - 1) * n + (j + 1) % n
                c = a + n
                d = b + n
                ix.extend([(a, c, b), (b, c, d)])
    top = len(verts)
    x, z = r @ (offset * [rx, rz])
    verts.append([p[0] + x, p[1] + height * 1.01, p[2] + z])
    for j in range(n):
        ix.append((top, (len(rings) - 1) * n + j, (len(rings) - 1) * n + (j + 1) % n))
    return np.array(verts), np.array(ix)


def triangles_on_top(v, ix, x, z):
    a, b, c = np.moveaxis(v[ix], 1, 0)
    dx = b[:, 0] - a[:, 0]
    dz = b[:, 2] - a[:, 2]
    ex = c[:, 0] - a[:, 0]
    ez = c[:, 2] - a[:, 2]
    det = dx * ez - ex * dz
    mask = abs(det) > 1e-7
    det = np.where(mask, det, 1)
    p = ((x - a[:, 0]) * ez - (z - a[:, 2]) * ex) / det
    q = ((z - a[:, 2]) * dx - (x - a[:, 0]) * dz) / det
    inside = mask & (p >= 0) & (q >= 0) & (p + q <= 1)
    heights = (a[:, 1] + p * (b[:, 1] - a[:, 1]) + q * (c[:, 1] - a[:, 1]))[inside]
    return heights.max() if len(heights) else -1e4


@lru_cache(maxsize=1)
def leaf_rows():
    # Pick only the opaque interior of the local forest atlas's first leaf specimen.
    # Its actual silhouette is modeled; the atlas supplies the veins and mottling.
    atlas = np.asarray(Image.open(PROJECT / "Assets/Models/azec/trees/riverbank/Bank Foliage.png"))
    rows = {}
    for y in range(44, 406):
        opaque = np.flatnonzero(atlas[y, :510, 3] > 235)
        rows[y] = (float(opaque[0]), float(opaque[-1]))
    return rows, atlas.shape[:2]


def foliage(mesh, origin, kind, scale, seed, level):
    rng = np.random.default_rng(seed)
    color = GREEN * np.array([0.93, 1.00, 0.88]) * rng.uniform(0.82, 1.12)
    yaw = rng.uniform(0, TAU)

    specimen, (atlas_height, atlas_width) = leaf_rows()

    def vertex(p, c, uv=(0.5, 0.52)):
        row = round(405 - 361 * uv[1])
        left, right = specimen[row]
        x = left + (0.055 + 0.89 * uv[0]) * (right - left)
        return mesh.point(p, ((x + 0.5) / atlas_width, 1 - (row + 0.5) / atlas_height), (0, 0), (*c, 0))

    if level == 2:
        # From the cable only the crown survives subpixel filtering. Match the fan and its
        # height with a few folded leaf silhouettes and fold the rachis into the same outline.
        for j in range(4 if kind in (1, 3) else 3):
            angle = yaw + j * 2.4
            d = np.array([math.cos(angle), 0, math.sin(angle)])
            side = np.cross(d, UP)
            size = scale * rng.uniform(0.78, 1.18)
            span = size * (1.30 if kind in (1, 3) else 0.87)
            rise = size * (0.74 if kind == 1 else 1.13)
            halfwidth = size * (0.20 if kind == 3 else 0.14 if kind in (1, 2) else 0.045)
            foot = origin + d * size * 0.04
            mid = foot + d * span * 0.48 + UP * rise * 0.93
            tip = foot + d * span + UP * rise * (0.62 if kind in (1, 3) else 0.83)
            a = vertex(foot, color * 0.60, (0.5, 0))
            b = vertex(mid + side * halfwidth, color * 0.84, (0, 0.52))
            c = vertex(mid - side * halfwidth, color, (1, 0.52))
            e = vertex(tip, color * 1.05, (0.5, 1))
            if kind == 3:
                outer = 0.43 * mid + 0.57 * tip + UP * size * 0.045
                le = vertex(outer + side * halfwidth * 0.74, color * 0.90, (0, 0.78))
                ri = vertex(outer - side * halfwidth * 0.74, color, (1, 0.78))
                crest = vertex(mid + UP * size * 0.055, color * 1.09, (0.5, 0.52))
                mesh.indices.extend(
                    (a, b, crest, a, crest, c, b, le, crest, le, ri, crest, crest, ri, c, le, e, ri)
                )
            else:
                mesh.indices.extend((a, b, c, b, e, c))
        return

    def blade(coords, widths, axis, tint):
        previous = None
        for k, (p, w) in enumerate(zip(coords, widths)):
            fraction = k / (len(widths) - 1)
            c = tint * (0.62 + 0.44 * fraction)
            if w <= 0.00001:
                a = vertex(p, c, (0.5, fraction))
                row = (a, a, a)
            else:
                row = (
                    vertex(p + axis * w, c * 0.85, (0, fraction)),
                    vertex(p + UP * w * 0.26, c * 1.085, (0.5, fraction)),
                    vertex(p - axis * w, c * 0.97, (1, fraction)),
                )
            if previous is not None:
                a, b, d = previous
                e, f, g = row
                for face in ((a, e, b), (b, e, f), (b, f, d), (d, f, g)):
                    if len(set(face)) == 3:
                        mesh.indices.extend(face)
            previous = row

    def lance(root, tip, halfwidth, tint):
        direction = tip - root
        axis = unit(np.cross(direction, UP))
        mid = root + direction * 0.57 + UP * halfwidth * 0.48
        # Pointed, folded leaflets are closed by their outline, with no cutout texture.
        a = vertex(root, tint * 0.73, (0.5, 0))
        l = vertex(mid + axis * halfwidth, tint * 0.87, (0, 0.55))
        r = vertex(mid - axis * halfwidth, tint * 0.99, (1, 0.55))
        e = vertex(tip, tint * 1.04, (0.5, 1))
        if level == 0:
            c = vertex(mid + UP * halfwidth * 0.29, tint * 1.13, (0.5, 0.55))
            mesh.indices.extend((a, l, c, a, c, r, l, e, c, c, e, r))
        else:
            mesh.indices.extend((a, l, r, l, e, r))

    if kind == 3:
        # Broad stream-margin leaves provide a readable silhouette from the zipline.
        # Each has a narrow petiole, raised midrib and an overhanging, tapered blade.
        count = (8, 7, 5)[level]
        for j in range(count):
            turn = yaw + j * 2.37 + rng.uniform(-0.27, 0.27)
            d = np.array([math.cos(turn), 0, math.sin(turn)])
            side = np.cross(d, UP)
            size = scale * rng.uniform(0.78, 1.27)
            inner = j % 4 == 1
            rise = size * (1.23 if inner else 0.89)
            span = size * (0.82 if inner else 1.42) * rng.uniform(0.88, 1.13)
            base = origin + d * rng.uniform(0.015, 0.16) * size
            tip_turn = rng.uniform(-0.28, 0.28)
            ts = (
                np.array([0, 0.28, 0.44, 0.60, 0.76, 0.9, 1])
                if level == 0
                else np.array([0, 0.30, 0.55, 0.79, 1])
            )
            coords = []
            widths = []
            for t in ts:
                # Leaves rise out of the crown before opening and bending towards the water.
                coords.append(
                    base
                    + d * span * t**1.32
                    + side * size * tip_turn * t * t
                    + UP * rise * (1.98 * t - 1.39 * t * t + 0.20 * math.sin(t * math.pi))
                )
                blade_t = np.clip((t - 0.30) / 0.70, 0, 1)
                width = (0.014 if t <= 0.30 else 0.24 * math.sin(blade_t * math.pi) ** 0.78) * (
                    1.0 if j % 3 else 0.84
                )
                widths.append(0 if t == 1 else width * size)
            lit = color * np.array([0.92, 1.04, 0.96]) * rng.uniform(0.83, 1.14)
            blade(coords, widths, side, lit)
        return

    if kind == 0:
        # Tufted shoreline sedge, with dry tips tucked among the green blades.
        count = (14, 9, 5)[level]
        for j in range(count):
            ang = yaw + j * 2.4 + rng.uniform(-0.32, 0.32)
            d = np.array([math.cos(ang), 0, math.sin(ang)])
            side = np.cross(d, UP)
            size = scale * rng.uniform(0.52, 1.2)
            reach = size * rng.uniform(0.56, 1.24)
            rise = size * rng.uniform(0.66, 1.35)
            foot = origin + d * rng.uniform(0, 0.25) * scale
            t = np.array([0, 0.30, 0.59, 0.82, 1.0]) if level == 0 else np.array([0, 0.49, 0.78, 1.0])
            coords = [
                foot
                + d * reach * u**1.34
                + UP * rise * (1.60 * u - 0.77 * u * u)
                + side * size * 0.13 * u * u * math.sin(j)
                for u in t
            ]
            widths = size * rng.uniform(0.024, 0.055) * np.sin(0.23 + t * 2.91) ** 0.74
            widths[-1] = 0
            blade(
                coords,
                widths,
                side,
                color
                * (
                    rng.uniform(0.80, 1.08)
                    * (np.array([1.32, 1.09, 0.77]) if j % 6 == 0 else np.array([1.0, 1.0, 1.0]))
                ),
            )
        return
    if kind == 1:
        # Fern fronds have a continuous rachis and opposing tapered pinnae.
        count = (6, 4, 3)[level]
        for j in range(count):
            angle = yaw + TAU * j / count + rng.uniform(-0.24, 0.24)
            d = np.array([math.cos(angle), 0, math.sin(angle)])
            side = np.cross(d, UP)
            size = rng.uniform(0.77, 1.21) * scale
            reach = size * rng.uniform(0.94, 1.48)
            h = size * rng.uniform(0.60, 0.98)
            foot = origin + d * 0.07 * scale

            def spine(t):
                return foot + d * reach * t + UP * h * (2.15 * t - 1.55 * t * t)

            tint = color * rng.uniform(0.79, 1.10) * np.array([1.09, 1.02, 0.89])
            t = np.linspace(0, 1, (5, 4, 3)[level])
            blade([spine(u) for u in t], size * 0.018 * (1 - 0.86 * t), side, tint * 0.83)
            for u in np.linspace(0.21, 0.92, (6, 4, 3)[level]):
                width = size * 0.34 * math.sin(math.pi * (0.05 + 0.92 * u)) ** 0.72
                for sign in (-1, 1):
                    root = spine(u + sign * 0.012)
                    tip = (
                        root
                        + side * sign * width
                        + d * (size * 0.15 + u * 0.09 * size)
                        + UP * (0.045 - u * 0.09) * size
                    )
                    lance(
                        root,
                        tip,
                        size * (0.052 if level == 0 else 0.072) * (1 - 0.42 * u),
                        tint * (0.88 + 0.15 * u),
                    )
        return
    # Multi-stemmed riparian shoots: a low mass of overlapping leaves between the sedges.
    for j in range((5, 3, 2)[level]):
        ang = yaw + j * 2.37
        d = np.array([math.cos(ang), 0, math.sin(ang)])
        side = np.cross(d, UP)
        size = scale * rng.uniform(0.68, 1.18)

        def stem(t):
            return origin + d * (0.10 + 0.69 * t * t) * size + UP * size * (1.40 * t - 0.35 * t * t)

        blade([stem(u) for u in (0, 0.48, 1)], np.array([0.022, 0.018, 0.004]) * size, side, color * 0.59)
        for k, u in enumerate(np.linspace(0.24, 1, (7, 5, 4)[level])):
            turn = ang + (-1 if k % 2 else 1) * 1.12 + 0.18 * math.sin(k * 1.6 + j)
            reach = np.array([math.cos(turn), 0, math.sin(turn)])
            leaf = size * (0.60 - 0.17 * u) * rng.uniform(0.87, 1.1)
            root = stem(u)
            tip = root + reach * leaf + UP * leaf * (0.27 + 0.19 * math.cos(k + j))
            lance(root, tip, 0.245 * leaf, color * rng.uniform(0.89, 1.11) * [0.94, 1.02, 1.0])


def plant_shelf(group, channel, v, ix, centre, ext, flow, seed, is_gravel):
    # A broadleaf clump on the dry shoulder, with lower growth trailing into its lee.
    # Ground every root separately; a sloping or partly submerged rock can support a partial clump.
    rng = np.random.default_rng(38017 + seed)
    across = np.array([-flow[1], flow[0]]) * rng.choice([-1, 1])
    span = min(ext[0], ext[2])
    anchor = centre[[0, 2]] + flow * span * rng.uniform(0.04, 0.22) + across * span * rng.uniform(-0.32, 0.32)
    spread = np.clip(span * 0.40, 0.8, 3.6)
    scale = rng.uniform(0.88, 1.18) * np.clip(span * 0.47, 0.94, 2.40)
    # Alongstream, cross-stream, species, relative size, keep in the distant outline.
    plants = (
        (0, 0, 3, 1.52, True),
        (0.62, -0.86, 2, 1.0, True),
        (1.18, 0.37, 0, 0.84, False),
        (-0.74, 0.77, 1, 0.92, True),
        (0.21, 1.26, 3, 0.82, True),
    )
    if is_gravel:
        plants = ((0, 0, 0, 0.95, True), (0.65, 0.38, 1, 0.72, False))
    for j, (along, cross, kind, relative_size, far) in enumerate(plants):
        x, z = anchor + spread * (flow * along + across * cross)
        y = triangles_on_top(v, ix, x, z)
        if y < channel.height(np.array([x, z]))[0] + (0.42 if is_gravel else 0.70):
            continue
        origin = np.array([x, y - 0.09, z])
        for lod, mesh in enumerate(group):
            if lod == 2 and not far:
                continue
            # These secondary plants share the rock draw and use the simpler blade topology up close.
            foliage(mesh, origin, kind, scale * relative_size, seed * 83 + j, min(2, lod + 1))


def make_scenery(channel, banks):
    chunks = {}
    obstacles = []
    shore_sections = []

    def chunk(pos):
        s = float(channel.height(pos[[0, 2]])[1])
        key = int(s // 82)
        if key not in chunks:
            chunks[key] = [Mesh(), Mesh(), Mesh()]
        return chunks[key]

    def add(levels, tint, seed, plants, shade=0.94, gravel_plants=False):
        v, ix = levels[0]
        centre = (v.max(axis=0) + v.min(axis=0)) * 0.5
        h, s, u = channel.height(centre[[0, 2]])
        water = channel.height(v[:, [0, 2]])[0]
        cuts, incline = cut_waterline(v, ix, water)
        flow = unit((channel.at(s + 0.1, u) - channel.at(s, u))[[0, 2]])
        if len(cuts):
            shore_sections.append((cuts, incline, centre[[0, 2]]))
            points = np.unique(cuts.reshape(-1, 2).round(3), axis=0)
            if len(points) >= 3:
                obstacles.append(points[ConvexHull(points).vertices])
        group = chunk(centre)
        for lod, (vv, ii) in enumerate(levels):
            rock_mesh(group[lod], vv, ii, lod, shade, channel.height(vv[:, [0, 2]])[0], tint, flow)
        ext = (v.max(axis=0) - v.min(axis=0)) * 0.5
        if plants or gravel_plants:
            plant_shelf(group, channel, v, ix, centre, ext, flow, seed, gravel_plants)
        if plants:
            rng = np.random.default_rng(seed)
            sheltered = 940 <= seed <= 1025 or seed in (622, 626, 627)
            if sheltered:
                plants += 3
            for j in range(plants):
                # Root each cluster into its individual stone crown, above the wet line.
                x, z = centre[[0, 2]] + ext[[0, 2]] * rng.uniform(-0.73, 0.73, 2)
                y = triangles_on_top(v, ix, x, z)
                if y < h + 0.65:
                    continue
                size = rng.uniform(0.83, 1.88) * min(1.24, max(0.72, ext[0] / 6))
                if j % 6 == 0:
                    size *= 1.35
                kind = (1, 0, 2, 0, 2, 1, 0)[(j + seed) % 7]
                if sheltered and j % 4 in (0, 2):
                    kind = 3
                    size *= 1.68 if j % 4 == 0 else 1.25
                for lod in range(3):
                    if lod == 2 and j % 3 != 0 and kind != 3:
                        continue
                    if lod and j % 3 == 2 and kind != 3:
                        continue
                    foliage(group[lod], np.array([x, y - 0.13, z]), kind, size, seed * 59 + j, lod)

    def block(s, u, rx, rz, h, angle, seed, plants, gravel_plants=False):
        pt = channel.at(s, u)
        levels = [worn_block(pt, rx, rz, h, angle, seed, lod) for lod in range(3)]
        rng = np.random.default_rng(seed)
        tint = (
            ROCK * np.array([1.0, rng.uniform(0.97, 1.03), rng.uniform(0.94, 1.06)]) * rng.uniform(0.9, 1.08)
        )
        add(levels, tint, seed, plants, gravel_plants=gravel_plants)

    for i, (name, v, ix) in enumerate(read_originals()):
        # Exact silhouette of the seven collision rocks. Light, weathering and smaller neighbouring
        # slabs break up the former repeated rock-pack look while the gameplay contact stays exact.
        npos = (v[ix[:, 0]] + v[ix[:, 1]]) * 0.5
        p1 = (v[ix[:, 1]] + v[ix[:, 2]]) * 0.5
        p2 = (v[ix[:, 2]] + v[ix[:, 0]]) * 0.5
        vnew = np.vstack([v, npos, p1, p2])
        a = np.arange(len(ix)) + len(v)
        b = a + len(ix)
        c = b + len(ix)
        faces = np.vstack(
            [np.c_[ix[:, 0], a, c], np.c_[a, ix[:, 1], b], np.c_[b, ix[:, 2], c], np.c_[a, b, c]]
        )
        add(
            ((vnew, faces), (v, ix), (v, ix)),
            ROCK * np.array([1.0, 1.015, 1.04]),
            621 + i,
            [2, 7, 2, 6, 3, 11, 7][i],
            0.98,
        )
        mid = (v.min(axis=0) + v.max(axis=0)) * 0.5
        _, station, u = channel.height(mid[[0, 2]])
        width = length(channel.at(station, 1) - channel.at(station, 0))
        radius = 0.25 * (np.ptp(v[:, 0]) + np.ptp(v[:, 2]))
        for k in range(2 if i % 2 else 3):
            ang = i * 2.11 + k * 0.81
            offset = radius * (0.73 + 0.19 * k)
            size = radius * (0.46 - 0.065 * k)
            block(
                station + offset * math.cos(ang),
                u + offset * math.sin(ang) / width,
                size * 1.36,
                size * 0.77,
                size * (0.40 + 0.09 * (i % 2)),
                ang * 0.59,
                6760 + i * 9 + k,
                0,
            )
    rng = np.random.default_rng(7216)
    # Perched shelves and gravel bars follow the drawn cliff's actual waterline, rather than the
    # hidden boundary of the oversized water ribbon. Several stretches intentionally stay bare.
    for side, stations in enumerate(
        (
            [54, 184, 288, 354, 421, 472, 528, 564, 604, 672, 751, 841, 963],
            [117, 239, 323, 395, 454, 501, 550, 627, 711, 791, 883, 1007],
        )
    ):
        for j, s in enumerate(stations):
            if s > channel.total - 8:
                continue
            low, high = banks.at(s)
            inward = 1 if side == 0 else -1
            fullwidth = length(channel.at(s, 1) - channel.at(s, 0))
            u = (low if side == 0 else high) + inward * rng.uniform(0.4, 2.2) / fullwidth
            d = channel.at(s + 1, u) - channel.at(s - 1, u)
            angle = math.atan2(d[2], d[0]) + rng.uniform(-0.4, 0.4)
            sz = rng.uniform(5.2, 11.8)
            h = rng.uniform(1.2, 3.9)
            block(s, u, sz, sz * 0.55, h, angle, 940 + side * 70 + j, 6 if j % 4 else 10)
            for k in range(2 + j % 3):
                ds = rng.uniform(-1.22, 1.2) * sz
                ss = s + ds
                shore = banks.at(ss)[side]
                uu = shore + inward * rng.uniform(0.6, 8) / fullwidth
                a = rng.uniform(1.1, 4.5)
                block(
                    ss,
                    uu,
                    a * 1.46,
                    a,
                    rng.uniform(0.42, 1.38),
                    angle + rng.uniform(-0.7, 0.7),
                    3120 + side * 900 + j * 17 + k,
                    0,
                    gravel_plants=k == 0 and j % 3 != 1,
                )
    # Broken sills: leave a strong open tongue between opposing outcrops.
    for j, (s, u, r) in enumerate(
        [
            (169, 0.60, 3.8),
            (317, 0.42, 3.4),
            (371, 0.57, 4.8),
            (463, 0.40, 3.5),
            (516, 0.52, 4.1),
            (559, 0.58, 3.6),
            (581, 0.64, 5.4),
            (603, 0.33, 3.5),
            (680, 0.57, 4.3),
            (811, 0.53, 3.6),
            (894, 0.35, 3.2),
        ]
    ):
        a = rng.uniform(0, np.pi)
        for k in range(2 if j % 3 else 3):
            block(
                s + rng.uniform(-2.4, 3.8),
                u + 0.046 * k,
                r * (1 - 0.19 * k),
                r * 0.53,
                r * 0.36 * (1 - 0.23 * k),
                a,
                8440 + j * 8 + k,
                0,
            )
    return chunks, obstacles, shore_sections
