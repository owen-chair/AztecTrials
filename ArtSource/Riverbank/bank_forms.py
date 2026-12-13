"""Bent fronds, rooted cane clusters and branching bank scrub in an upright frame."""

import itertools
import math
import random

import numpy as np
from bank_leaves import (
    ARUM,
    FERN,
    FERN_SPRAY,
    PEPPER,
    STRAP,
    THICKET,
    TWIG,
    XIAT,
    strip_edges,
    uv,
)
from crown import UP, Mesh, unit

# Local FBX envelopes in the original planting frame (+Z is up).
# Outer fern tips and aroid leaves extend below their sockets along the raised banks.
FORMS = (
    ("Bank fern", (-0.0093, -0.0094, -0.0060), (0.0093, 0.0056, 0.0082)),
    ("Xiat canes", (-1.70, -1.55, -0.15), (1.18, 1.10, 2.70)),
    ("Aroid colony", (-0.92, -1.00, -0.28), (0.97, 0.78, 0.86)),
    ("Bromeliad", (-1.00, -0.99, -0.13), (1.04, 0.99, 0.75)),
    ("River thicket", (-1.30, -1.25, -0.26), (1.43, 1.16, 1.82)),
    ("Pepper scrub", (-0.0071, -0.0070, -0.00035), (0.0076, 0.0083, 0.0113)),
)
GOLDEN = 2.399963229728653


class Plant:
    def __init__(self, seed, masks):
        self.rng = random.Random(seed)
        self.mesh = Mesh()
        self.masks = masks
        self.trim = {}

    def frond(
        self,
        kind,
        base,
        yaw,
        run,
        width,
        rise,
        arch,
        *,
        fold=True,
        segments=2,
        roll=0,
        warm=0,
    ):
        rng = self.rng
        d = np.array([math.cos(yaw), 0, math.sin(yaw)])
        side = np.array([-d[2], 0, d[0]])
        origin = np.asarray(base, dtype=float)
        sweep = rng.uniform(-0.16, 0.16) * run
        twist = rng.uniform(-0.19, 0.19)
        tone = rng.uniform(0.86, 0.99)
        tint = np.clip(
            [tone + 0.07 * warm, tone + 0.015 - 0.065 * warm, tone - 0.13 * warm],
            0.64,
            1,
        )
        steps = tuple(j / segments for j in range(segments + 1))
        key = (kind, segments)
        if key not in self.trim:
            self.trim[key] = strip_edges(self.masks[kind], steps)
        rows = []
        for t, (left, right) in zip(steps, self.trim[key]):
            bow = math.sin(math.pi * t)
            center = (
                origin
                + d * (run * t)
                + UP * (rise * t + arch * bow)
                + side * sweep * t * t
            )
            tangent = unit(
                d * run
                + UP * (rise + arch * math.pi * math.cos(math.pi * t))
                + side * 2 * sweep * t
            )
            tilt = roll + twist * t
            across = unit(side + UP * tilt)
            normal = unit(np.cross(across, tangent))
            coords = (left, 0.5, right) if fold else (left, right)
            row = []
            for u in coords:
                k = u - 0.5
                p = center + across * (k * width)
                if fold:
                    p = p - normal * (abs(k) * 0.22 * width * bow)
                n = unit(0.72 * normal + 0.32 * UP + (0.24 * k if fold else 0) * across)
                c = tint * (0.87 + 0.12 * t)
                row.append(self.mesh.vert(p, uv(kind, u, t), c, n))
            rows.append(row)
        for a, b in itertools.pairwise(rows):
            for i in range(len(a) - 1):
                self.mesh.face(a[i], a[i + 1], b[i + 1], b[i])

    def stem(self, points, radii, green=False):
        points = np.asarray(points)
        rows = []
        for j, (p, radius) in enumerate(zip(points, radii)):
            axis = unit(points[min(j + 1, len(points) - 1)] - points[max(j - 1, 0)])
            reference = (1, 0, 0) if abs(axis[0]) < 0.80 else (0, 0, 1)
            side = unit(np.cross(axis, reference))
            other = np.cross(side, axis)
            row = []
            for i in range(4):
                angle = math.tau * i / 4 + 0.31
                n = side * math.cos(angle) + other * math.sin(angle)
                coord = uv(STRAP, 0.49 + 0.015 * (i % 2), 0.33 + 0.32 * (j % 2))
                tint = (0.78, 0.94, 0.66) if green else (0.61, 0.52, 0.43)
                row.append(
                    self.mesh.vert(p + n * radius, coord, tint, unit(n + UP * 0.17))
                )
            rows.append(row)
        for a, b in itertools.pairwise(rows):
            for i in range(4):
                self.mesh.face(a[i], b[i], b[(i + 1) % 4], a[(i + 1) % 4])

    def shield(self, foot, yaw, size, reach, height, droop, roll):
        """A domed sagittate blade on an arched petiole, attached at the vein junction."""
        forward = np.array([math.cos(yaw), 0, math.sin(yaw)])
        side = np.array([-forward[2], 0, forward[0]])
        root = np.asarray(foot, dtype=float)
        socket = root + size * (forward * reach + UP * height)
        self.stem(
            [
                root,
                root + size * (forward * 0.10 * reach + UP * 0.44 * height),
                root + size * (forward * 0.50 * reach + UP * 0.85 * height),
                socket,
            ],
            np.array([0.028, 0.023, 0.017, 0.011]) * size,
            True,
        )
        steps = (0, 0.18, 0.30, 0.54, 0.78, 1)
        key = (ARUM, "shield")
        if key not in self.trim:
            self.trim[key] = strip_edges(self.masks[ARUM], steps)
        length = 0.91 * size
        width = 0.61 * size
        # The scan's two basal lobes straddle the petiole below the vein junction.
        joint = 0.28
        bend = lambda t: (
            length
            * (
                0.19 * (math.sin(math.pi * t) - math.sin(math.pi * joint))
                - droop * (t - joint)
            )
        )
        tone = self.rng.uniform(0.89, 0.99)
        rows = []
        for t, (left, right) in zip(steps, self.trim[key]):
            ucenter = (
                socket
                + forward * length * (t - joint)
                + UP * bend(t)
                + side * (0.08 * length * (t - joint) ** 2)
            )
            span = math.sin(math.pi * t)
            tangent = unit(
                forward + UP * (0.19 * math.pi * math.cos(math.pi * t) - droop)
            )
            across = unit(side + UP * (roll + 0.14 * (t - joint)))
            n = unit(np.cross(across, tangent))
            row = []
            for u in (left, (left + 0.5) * 0.5, 0.5, (right + 0.5) * 0.5, right):
                k = u - 0.5
                cup = (abs(k) ** 1.35) * width * (0.50 + 0.38 * span)
                ripple = (
                    0.045 * width * math.sin(t * math.tau * 1.4 + 2 * k) * (2 * k) ** 2
                )
                p = ucenter + across * (k * width) - n * (cup + ripple)
                normal = unit(n + across * k * 0.76 + UP * 0.18)
                row.append(
                    self.mesh.vert(
                        p, uv(ARUM, u, t), (tone * 0.95, tone, tone * 0.91), normal
                    )
                )
            rows.append(row)
        for a, b in itertools.pairwise(rows):
            for i in range(len(a) - 1):
                self.mesh.face(a[i], a[i + 1], b[i + 1], b[i])

    def rosette(self, kind, base, n, scale, phase, compound=False):
        for i in range(n):
            rank = i / max(1, n - 1)
            yaw = phase + i * GOLDEN + self.rng.uniform(-0.22, 0.22)
            run = scale * (1.15 - 0.70 * rank) * self.rng.uniform(0.84, 1.18)
            rise = scale * (-0.35 + 1.40 * rank) + self.rng.uniform(-0.17, 0.15) * scale
            arch = scale * (0.30 + 0.19 * (1 - rank))
            relative = {
                FERN: 0.34,
                FERN_SPRAY: 0.77,
                STRAP: 0.17,
                ARUM: 0.47,
                XIAT: 0.49,
                PEPPER: 0.53,
                THICKET: 0.72,
                TWIG: 0.50,
            }[kind]
            width = relative * scale * (1 - 0.24 * rank) * self.rng.uniform(0.79, 1.18)
            self.frond(
                kind,
                base,
                yaw,
                run,
                width,
                rise,
                arch,
                fold=not compound and i % 3 != 1,
                segments=3 if (i % 4 == 0 or kind == STRAP) else 2,
                roll=self.rng.uniform(-0.31, 0.31),
                warm=(1 - rank) * self.rng.uniform(0.02, 0.65),
            )

    def build(self, index):
        if index == 0:
            self.rosette(FERN, (-0.19, 0.08, 0.10), 8, 1.18, 0.41)
            self.rosette(FERN_SPRAY, (0.40, 0.01, -0.30), 4, 0.62, 2.04, True)
        elif index == 1:
            for x, z, h, yaw, n in [
                (-0.29, -0.02, 1.15, 0.53, 7),
                (0.38, -0.12, 0.73, 2.35, 5),
                (-0.07, 0.47, 0.48, 4.4, 4),
            ]:
                top = (x + 0.17 * math.cos(yaw), h, z + 0.17 * math.sin(yaw))
                self.stem(
                    [(x, -0.13, z), (x + 0.06, h * 0.48, z + 0.03), top],
                    [0.034, 0.023, 0.017],
                )
                self.rosette(XIAT, top, n, 0.65 + 0.25 * h, yaw, True)
        elif index == 2:
            for foot, phase, scale, heights in [
                ((-0.24, -0.08, 0.02), 0.66, 1.0, (1.24, 0.89, 1.58, 0.75)),
                ((0.34, -0.06, -0.28), 2.27, 0.66, (1.08, 1.35, 0.73)),
            ]:
                for j, h in enumerate(heights):
                    yaw = phase + j * GOLDEN
                    self.shield(
                        foot,
                        yaw,
                        scale,
                        0.43 + 0.13 * (j % 3),
                        h,
                        (0.29, 0.57, 0.13, 0.69)[j],
                        0.25 * math.sin(yaw),
                    )
        elif index == 3:
            self.rosette(STRAP, (-0.09, 0.14, 0.12), 13, 1.02, 0.31)
            self.rosette(STRAP, (0.59, 0.02, -0.32), 6, 0.47, 2.0)
        elif index == 4:
            # Several branching saplings share the footprint of the old oversized paddle leaves.
            for x, z, h, phase in [
                (-0.39, -0.1, 1.15, 0.22),
                (0.36, -0.12, 0.86, 2.4),
                (0.02, 0.44, 0.64, 4.32),
            ]:
                top = np.array(
                    [x + 0.19 * math.cos(phase), h, z + 0.21 * math.sin(phase)]
                )
                fork = np.array([x + 0.07, h * 0.49, z + 0.04])
                self.stem([(x, -0.21, z), fork, top], [0.043, 0.030, 0.013])
                for j in range(5):
                    yaw = phase + j * GOLDEN
                    base = fork + (top - fork) * (0.12 + j * 0.19)
                    self.frond(
                        THICKET,
                        base,
                        yaw,
                        0.70 + 0.30 * h,
                        0.77 + 0.21 * h,
                        -0.23 + 0.17 * j,
                        0.19 + 0.03 * j,
                        fold=False,
                        segments=2,
                        roll=0.24 * math.sin(yaw),
                    )
            self.rosette(ARUM, (0.19, 0.03, -0.3), 4, 0.49, 1.7)
        else:
            for x, z, h, phi in [
                (-0.29, 0.15, 1.0, 1.4),
                (0.36, 0.09, 0.68, 4.0),
                (0, -0.47, 0.72, 2.84),
            ]:
                fork = np.array([x, 0.41 * h, z])
                tip = np.array([x + 0.20 * math.cos(phi), h, z + 0.16 * math.sin(phi)])
                self.stem(
                    [(x - 0.08, -0.14, z + 0.04), fork, tip], [0.047, 0.029, 0.012]
                )
                for j in range(5):
                    y = phi + j * GOLDEN
                    socket = fork + (tip - fork) * (0.05 + 0.20 * j)
                    self.frond(
                        TWIG if j % 3 else THICKET,
                        socket,
                        y,
                        0.78 + 0.13 * math.sin(y),
                        0.72,
                        -0.26 + 0.17 * j,
                        0.22,
                        fold=False,
                        roll=0.32 * math.cos(y),
                    )
            self.rosette(PEPPER, (0.15, 0.22, 0.03), 5, 0.68, 4.2)
        return self.mesh


def fitted(index, masks):
    mesh = Plant(2917 + index * 839, masks).build(index)
    pos = np.asarray(mesh.pos)
    norm = np.asarray(mesh.normals)
    low, high = np.array(FORMS[index][1:])
    # Capture and light in upright plant coordinates before returning to the imported FBX axes.
    lo = np.array([low[0], low[2], -high[1]])
    hi = np.array([high[0], high[2], -low[1]])
    scale = (hi - lo) / np.ptp(pos, axis=0)
    mesh.pos = ((pos - pos.min(axis=0)) * scale + lo).tolist()
    norm = norm / scale
    mesh.normals = (norm / np.linalg.norm(norm, axis=1)[:, None]).tolist()
    return mesh
