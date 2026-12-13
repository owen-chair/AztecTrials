"""Five palm forms in their original planted coordinate frames, in metres."""

import itertools
import math
import random
from dataclasses import dataclass

import numpy as np
from crown import UP, Mesh, unit
from palm_surfaces import (
    BARK,
    FAN_ARC,
    FANS,
    FEATHERS,
    PETIOLE,
    fan_coords,
    feather_span,
    uv,
)


@dataclass(frozen=True)
class Form:
    name: str
    fan: bool
    width: float
    height: float
    layers: tuple
    path: tuple  # x, y, z, trunk radius, in the upright frame of the original prefab


FORMS = (
    Form(
        "Tall feather",
        False,
        3.02,
        2.43,
        (7, 8, 5),
        (
            (0.06, -0.15, 0.06, 0.29),
            (0.10, 0.28, -0.04, 0.23),
            (0.23, 1.8, -0.07, 0.173),
            (0.22, 4.08, 0.02, 0.144),
            (0.15, 6.28, -0.13, 0.139),
            (-0.08, 7.17, -0.14, 0.147),
            (-0.13, 7.63, -0.12, 0.164),
        ),
    ),
    Form(
        "High fan",
        True,
        2.22,
        1.75,
        (7, 7, 4),
        (
            (-2.19, -0.11, -1.68, 0.234),
            (-2.17, 0.54, -1.70, 0.198),
            (-2.40, 2.32, -1.75, 0.153),
            (-2.54, 3.73, -1.61, 0.137),
            (-2.43, 5.17, -1.57, 0.132),
            (-2.47, 6.04, -1.67, 0.146),
            (-2.53, 6.77, -1.77, 0.171),
        ),
    ),
    Form(
        "Leaning fan",
        True,
        2.16,
        1.48,
        (6, 6, 4),
        (
            (0.045, -0.13, 0.04, 0.185),
            (0.05, 0.26, 0.03, 0.165),
            (0.35, 0.84, 0.11, 0.14),
            (0.68, 1.63, 0.25, 0.126),
            (0.84, 2.26, 0.34, 0.125),
            (0.92, 2.77, 0.38, 0.145),
            (0.96, 3.16, 0.39, 0.174),
        ),
    ),
    Form(
        "River bend feather",
        False,
        2.18,
        1.51,
        (6, 7, 4),
        (
            (0.07, -0.14, 0.10, 0.199),
            (0.05, 0.24, -0.07, 0.175),
            (0.02, 0.57, -0.65, 0.143),
            (0.02, 0.94, -1.88, 0.127),
            (-0.01, 1.29, -2.65, 0.119),
            (-0.025, 1.82, -3.21, 0.111),
            (-0.03, 2.31, -3.45, 0.111),
            (-0.035, 2.81, -3.6, 0.126),
            (-0.04, 3.22, -3.68, 0.147),
        ),
    ),
    Form(
        "Understory feather",
        False,
        1.87,
        1.30,
        (5, 6, 4),
        (
            (0.04, -0.105, -0.02, 0.137),
            (0.016, 0.22, -0.032, 0.119),
            (0.018, 0.82, -0.045, 0.099),
            (-0.045, 1.42, -0.052, 0.094),
            (-0.065, 1.91, -0.045, 0.087),
            (-0.09, 2.43, -0.09, 0.10),
            (-0.11, 2.84, -0.10, 0.121),
        ),
    ),
)


def add_part(mesh, part):
    offset = len(mesh.pos)
    mesh.pos.extend(part.pos)
    mesh.normals.extend(part.normals)
    mesh.uv.extend(part.uv)
    mesh.colors.extend(part.colors)
    mesh.tri.extend([[offset + i for i in face] for face in part.tri])


def wood(form, level):
    mesh = Mesh()
    points = np.array(form.path)
    # Keep the elbow of the river palm even in the skyline mesh.
    if level >= 2:
        count = 6 if form.name == "River bend feather" else 5
        points = points[
            np.unique(np.rint(np.linspace(0, len(points) - 1, count)).astype(int))
        ]
    mesh_sides = (10, 7, 5, 4)[level]
    rings = []
    lengths = np.r_[
        0, np.cumsum(np.linalg.norm(np.diff(points[:, :3], axis=0), axis=1))
    ]
    for j, point in enumerate(points):
        tangent = unit(
            points[min(j + 1, len(points) - 1), :3] - points[max(0, j - 1), :3]
        )
        if j == 0:
            tangent = UP
        across = unit(np.cross(tangent, [1, 0, 0]))
        along = unit(np.cross(tangent, across))
        ring = []
        for k in range(mesh_sides + 1):
            a = k / mesh_sides * math.tau
            n = across * math.cos(a) + along * math.sin(a)
            radius = point[3] * (1 + 0.037 * math.sin(3 * a + lengths[j] * 0.5))
            ring.append(
                mesh.vert(
                    point[:3] + n * radius,
                    uv(BARK, k / mesh_sides, 1 - lengths[j] / lengths[-1]),
                    (0.98, 0.98, 0.96),
                    n,
                )
            )
        rings.append(ring)
    for low, high in itertools.pairwise(rings):
        for k in range(mesh_sides):
            mesh.face(low[k], low[k + 1], high[k + 1], high[k])
    mesh.face(*rings[-1][:-1])
    mesh.face(*reversed(rings[0][:-1]))
    if level < 2:
        # Old petiole bases grip the shaft in a short overlapping spiral under the living crown.
        rng = random.Random(801)
        p = points[-1, :3]
        r = points[-1, 3]
        for k in range(13 if level == 0 else 7):
            a = k * 2.4
            radial = np.array([math.sin(a), 0, math.cos(a)])
            side = np.cross(UP, radial)
            h = (k / (13 if level == 0 else 7) - 1) * r * 2.5
            centre = p + UP * h + radial * r * 0.87
            extent = r * rng.uniform(0.78, 1.18)
            corners = (
                centre - side * extent * 0.72,
                centre - UP * extent * 1.23 + radial * r * 0.39,
                centre + side * extent * 0.72,
                centre + UP * extent * 0.38 + radial * r * 0.62,
            )
            ids = [
                mesh.vert(
                    v,
                    uv(BARK, 0.3 + i * 0.10, 0.39 + i * 0.03),
                    (0.76, 0.71, 0.56),
                    unit(radial + UP * 0.15),
                )
                for i, v in enumerate(corners)
            ]
            mesh.face(*ids)
    return mesh


@dataclass
class Leaf:
    azimuth: float
    spread: float
    tip: float
    arch: float
    curl: float
    twist: float
    base_height: float
    tint: tuple
    kind: int


def leaves(form, index):
    rng = random.Random(858 + index * 97)
    cast = rng.uniform(0, math.tau)
    result = []
    count = sum(form.layers)
    for k in range(count):
        # Successive fronds unfurl on a spiral. The gradual change of pitch keeps
        # the crown continuous and leaves irregular gaps for the sky to show through.
        age = k / (count - 1)
        angle = cast + k * 2.4 + rng.uniform(-0.20, 0.20)
        ages = [0.0, 0.25, 0.56, 0.82, 1.0]
        spread = (
            form.width
            * np.interp(age, ages, [0.75, 1.02, 0.94, 0.67, 0.29])
            * rng.uniform(0.92, 1.08)
        )
        tip = form.height * (
            np.interp(age, ages, [-0.93, -0.36, 0.15, 0.71, 1.04])
            + rng.uniform(-0.11, 0.10)
        )
        arch = (
            form.width
            * (0.18 + 0.15 * math.sin(math.pi * age))
            * rng.uniform(0.72, 1.12)
        )
        tint = rng.uniform(0.82, 1.0)
        warm = age < 0.26 and k % 3 == 1
        pigment = (
            tint * (1.04 if warm else 0.96),
            tint * (0.88 if warm else 1.0),
            tint * (0.68 if warm else 0.92),
        )
        twist = rng.uniform(-0.88, 0.88) if form.fan else rng.uniform(-0.41, 0.41)
        result.append(
            Leaf(
                angle,
                spread,
                tip,
                arch,
                rng.uniform(-0.22, 0.22),
                twist,
                form.path[-1][3] * (age * 1.2 - 0.78),
                pigment,
                (k + index) % 2,
            )
        )
    return result


def petiole(mesh, start, end, side, normal, width, tint):
    ids = [
        mesh.vert(p, uv(PETIOLE, s, t), tint, normal)
        for p, s, t in (
            (start - side * width, 0.25, 0),
            (start + side * width, 0.75, 0),
            (end + side * width * 0.62, 0.75, 1),
            (end - side * width * 0.62, 0.25, 1),
        )
    ]
    mesh.face(*ids)


def feather(mesh, form, leaf, base, radial, side, level):
    rows = (
        (0.0, 0.12, 0.27, 0.47, 0.68, 0.84, 1.0),
        (0.0, 0.23, 0.50, 0.78, 1.0),
        (0.0, 0.32, 0.68, 1.0),
    )[level]
    width = (
        form.width
        * (0.241 if form.name == "Understory feather" else 0.20)
        * (1 if leaf.kind else 0.92)
    )
    rect = FEATHERS[leaf.kind]
    previous = []
    for t in rows:
        along = (
            radial * leaf.spread
            + side * (2 * t * leaf.curl)
            + UP * (leaf.tip + math.pi * leaf.arch * math.cos(math.pi * t))
        )
        cross = unit(side + UP * (leaf.twist * math.sin(t * math.pi * 0.75)))
        centre = (
            base
            + radial * leaf.spread * t
            + side * (t * t * leaf.curl)
            + UP * (leaf.tip * t + leaf.arch * math.sin(t * math.pi))
        )
        normal = unit(np.cross(along, cross))
        envelope = feather_span(t)
        edge_height = width * envelope * (0.36 + 0.36 * t)
        ring = []
        across = (-1.0, 0.0, 1.0)
        for w in across:
            point = (
                centre + cross * (w * width * envelope) - UP * (abs(w) * edge_height)
            )
            n = unit(normal + cross * w * 0.44 + radial * 0.18)
            ring.append(
                mesh.vert(point, uv(rect, t, 0.5 + 0.5 * w * envelope), leaf.tint, n)
            )
        if previous:
            for j in range(len(across) - 1):
                mesh.face(previous[j], ring[j], ring[j + 1], previous[j + 1])
        previous = ring


def fan(mesh, form, leaf, base, radial, side, level):
    width = form.width
    hinge = (
        base
        + radial * (leaf.spread * 0.34)
        + side * (leaf.curl * 0.22)
        + UP * (leaf.tip * 0.32 + leaf.arch * 0.68)
    )
    foot_normal = unit(np.cross(hinge - base, side))
    petiole(mesh, base, hinge, side, foot_normal, width * 0.017, leaf.tint)
    towards = radial * leaf.spread * 0.67 + UP * (leaf.tip * 0.68 - leaf.arch * 0.46)
    reach = leaf.spread * 0.43 + width * 0.15
    unrolled = unit(np.cross(towards, side))
    across = side * math.cos(leaf.twist) + unrolled * math.sin(leaf.twist)
    face_normal = unit(np.cross(towards, across))
    arcs = (16, 9, 5)[level]
    radii = ((0.35, 0.71, 1.0), (0.64, 1.0), (0.60, 1.0))[level]
    focus = mesh.vert(
        hinge, uv(FANS[leaf.kind], *fan_coords(0, 0)), leaf.tint, foot_normal
    )
    old = []
    for radius in radii:
        row = []
        for k in range(arcs + 1):
            phase = k / arcs
            a = (2 * phase - 1) * FAN_ARC
            s, c = math.sin(a), math.cos(a)
            folded = ((k % 2) * 2 - 1) * reach * 0.032
            keel = reach * (
                0.2 * math.sin(radius * math.pi) - 0.25 * abs(s) ** 1.35 * radius
            )
            # The distal fingers of the fan hang under their own weight.
            droop = (
                reach
                * (0.13 + 0.11 * (0.5 + 0.5 * math.sin(3 * a + leaf.azimuth)))
                * max(0.0, (radius - 0.56) / 0.44) ** 1.55
            )
            p = (
                hinge
                + towards * (c * radius)
                + across * (reach * s * radius)
                + face_normal * (keel + folded * radius)
            )
            p += side * (leaf.curl * radius * radius) - UP * droop
            n = unit(
                face_normal
                + across * (0.45 * s + (0.32 if k % 2 else -0.32))
                + radial * (radius * 0.38 - 0.19)
            )
            row.append(
                mesh.vert(p, uv(FANS[leaf.kind], *fan_coords(a, radius)), leaf.tint, n)
            )
        for k in range(arcs):
            if old:
                mesh.face(old[k], row[k], row[k + 1], old[k + 1])
            else:
                mesh.face(focus, row[k], row[k + 1])
        old = row


def crown(form, leaves_, level):
    mesh = Mesh()
    end = np.array(form.path[-1][:3])
    for leaf in leaves_:
        radial = np.array([math.sin(leaf.azimuth), 0, math.cos(leaf.azimuth)])
        side = np.cross(UP, radial)
        base = end + radial * form.path[-1][3] * 0.45 + UP * leaf.base_height
        if form.fan:
            fan(mesh, form, leaf, base, radial, side, level)
        else:
            feather(mesh, form, leaf, base, radial, side, level)
    return mesh
