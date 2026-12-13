"""Shared architecture of the tree, in prefab-local metres with Y up."""

import math
import random

import numpy as np
from foliage_atlas import BARK, CLUSTERS, SPRIGS, texture_uv

UP = np.array([0.0, 1.0, 0.0])
CENTRE = np.array([-0.065, 0.92, -0.09])
HALF_FRAME = 1.24
DEPTHS = (0.0, 0.22)
ELEVATIONS = (-9.0, 48.0)
# A baked terminal bough is framed in its own local coordinate system.
BOUGH_CENTRE = np.array([0.0, 0.21, 0.38])
BOUGH_HALF = 0.87


class Mesh:
    def __init__(self):
        self.pos = []
        self.uv = []
        self.colors = []
        self.normals = []
        self.tri = []

    def vert(self, p, uv, color=(1, 1, 1), normal=UP):
        self.pos.append(list(p))
        self.uv.append(list(uv))
        self.colors.append(list(np.clip(color, 0, 1)))
        self.normals.append(list(normal))
        return len(self.pos) - 1

    def face(self, *ids):
        for i in range(1, len(ids) - 1):
            self.tri.append([ids[0], ids[i], ids[i + 1]])

    def add(self, source, origin, matrix, shade):
        offset = len(self.pos)
        positions = np.asarray(source.pos) @ matrix.T + origin
        self.pos.extend(positions.tolist())
        transformed = np.asarray(source.normals) @ np.linalg.inv(matrix)
        transformed /= np.maximum(1.0e-8, np.linalg.norm(transformed, axis=1))[:, None]
        envelope = (positions - np.array([-0.07, 1.19, -0.10])) * [1.0, 1.45, 1.0]
        envelope /= np.maximum(1.0e-8, np.linalg.norm(envelope, axis=1))[:, None]
        mixed = transformed * 0.55 + envelope * 0.45
        self.normals.extend(
            (
                mixed / np.maximum(1.0e-8, np.linalg.norm(mixed, axis=1))[:, None]
            ).tolist()
        )
        self.colors.extend(np.clip(np.asarray(source.colors) * shade, 0, 1).tolist())
        self.uv.extend(source.uv)
        self.tri.extend((np.asarray(source.tri) + offset).tolist())


def unit(v):
    v = np.asarray(v, dtype=float)
    return v / max(1.0e-8, np.linalg.norm(v))


def basis(azimuth, elevation):
    a, e = map(math.radians, (azimuth, elevation))
    right = np.array([math.cos(a), 0, -math.sin(a)])
    facing = np.array(
        [math.sin(a) * math.cos(e), math.sin(e), math.cos(a) * math.cos(e)]
    )
    return right, np.cross(facing, right), facing


def bough(inner=False):
    """Seven bowed leaf sprays share a woody attachment, each with a different half-roll."""
    mesh = Mesh()
    shoots = [
        ((-0.06, 0.0, -0.13), (-0.66, 0.09, 0.37), 0.53, -0.52, 0),
        ((0.02, 0.01, -0.10), (0.64, -0.12, 0.42), 0.50, 0.65, 2),
        ((0.00, 0.06, 0.02), (-0.48, 0.52, 0.55), 0.59, 0.32, 1),
        ((0.02, 0.08, 0.01), (0.48, 0.49, 0.55), 0.61, -0.49, 0),
        ((-0.04, 0.08, 0.12), (-0.27, -0.19, 0.78), 0.53, -0.72, 2),
        ((0.03, 0.12, 0.06), (0.22, 0.26, 0.85), 0.53, 0.42, 3),
        ((0, 0.05, -0.01), (0.01, 0.56, 0.56), 0.56, 0.16, 1),
    ]
    for j, (start, tip, width, roll, kind) in enumerate(shoots):
        if inner and j in (1, 5):
            continue
        s = np.asarray(start)
        direction = np.asarray(tip)
        side = unit(np.cross(UP, direction))
        other = unit(np.cross(direction, side))
        # Follow the cutout's widest shoots; the narrow base and tip leave little empty card.
        outline = [
            (0.50, 0.002),
            (0.002, 0.10),
            (0.06, 0.83),
            (0.49, 0.998),
            (0.95, 0.83),
            (0.998, 0.10),
        ]
        ring = []
        for u, t in outline:
            twist = roll + (t - 0.48) * (0.85 if j % 2 == 0 else -0.96)
            across = (side * math.cos(twist) + other * math.sin(twist)) * width
            p = s + direction * t + across * (u - 0.5) * 1.44
            p = p + UP * (
                0.105 * math.sin(t * math.pi) - 0.10 * (abs(u - 0.5) * 2) ** 1.55
            )
            pigment = 0.92 + 0.065 * t
            normal = unit((p - BOUGH_CENTRE) * [1.35, 1.55, 1.3] + UP * 0.47)
            ring.append(
                mesh.vert(
                    p,
                    texture_uv(SPRIGS[kind], u, t),
                    (pigment * 0.98, pigment, pigment * 0.96),
                    normal,
                )
            )
        mesh.face(*ring)
    return mesh


def root_flare(angle, height):
    """Radial reach of the buttresses, tapering into the lower bole."""
    height = max(0, height)
    width = 0.205 + 0.14 * min(1, height / 0.4)
    reach_at_angle = 0.0
    for theta, reach, decay in (
        (0.12, 0.275, 5.4),
        (1.37, 0.175, 7.1),
        (2.34, 0.25, 4.3),
        (3.73, 0.245, 5.0),
        (4.65, 0.16, 6.6),
        (5.45, 0.24, 4.5),
    ):
        dist = math.atan2(math.sin(angle - theta), math.cos(angle - theta))
        reach_at_angle += reach * math.exp(-((dist / width) ** 2) - height * decay)
    return reach_at_angle


def tube(mesh, points, radii, sides, *, root=False, seed=0):
    pts = np.asarray(points)
    rng = random.Random(seed)
    step = np.arange(sides + 1) * math.tau / sides
    phase = rng.uniform(0, 0.6)
    distances = np.r_[0, np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))]
    widths = 0.875 if root else min(0.995, radii[0] * 7.1)
    u0 = rng.uniform(0, 1 - widths)
    span = min(0.995, distances[-1] / 1.42)
    v0 = rng.uniform(0, 1 - span)
    ridges = (0.12, 1.37, 2.34, 3.73, 4.65, 5.45)
    if root:
        angles = sorted(
            (a + da) % math.tau
            for a in ridges
            for da in ((-0.23, 0, 0.23) if sides >= 18 else (0, 0.40))
        )
        step = np.array(angles + [angles[0] + math.tau])
        sides = len(angles)
        phase = 0
    prior = []
    last_dir = None
    for j, (p, rad) in enumerate(zip(pts, radii)):
        tangent = unit(pts[min(len(pts) - 1, j + 1)] - pts[max(0, j - 1)])
        if last_dir is None:
            last_dir = unit(
                np.cross(tangent, [0, 0, 1] if abs(tangent[2]) < 0.8 else [1, 0, 0])
            )
        dx = unit(last_dir - tangent * np.dot(last_dir, tangent))
        dz = unit(np.cross(tangent, dx))
        last_dir = dx
        row = []
        for i, a0 in enumerate(step):
            a = a0 + phase
            n = dx * math.cos(a) + dz * math.sin(a)
            radius = rad * (
                1
                + 0.065 * math.sin(3 * a + 0.5 * j / len(pts))
                + 0.032 * math.sin(5 * a)
            )
            if root:
                # Unequally spaced buttresses grow directly out of the lower bole.
                # A low continuous root rim sits below the planting surface on slopes.
                radius += root_flare(a, p[1])
                if j == 0:
                    radius *= 0.74
                    n[1] = 0
            # Carry the actual fluted cross-section into the world-space lighting shader.
            surface = n
            if root:
                tangent_around = -dx * math.sin(a) + dz * math.cos(a)
                surface = unit(
                    n
                    - tangent_around
                    * (root_flare(a + 0.06, p[1]) - root_flare(a - 0.06, p[1]))
                    / (0.12 * radius)
                )
            tint = (
                np.array([0.94, 0.92, 0.88]) if root else np.array([0.96, 0.93, 0.90])
            )
            pvertex = p + radius * n
            if root and j == 0:
                pvertex[1] = p[1] - 0.030 * math.cos(3 * a)
            # The bark tile runs up the tree. Repeat at ring boundaries, never across an atlas edge.
            row.append(
                mesh.vert(
                    pvertex,
                    texture_uv(
                        BARK,
                        u0 + widths * (a0 - step[0]) / math.tau,
                        v0 + span * distances[j] / max(distances[-1], 0.01),
                    ),
                    tint,
                    surface,
                )
            )
        if root:
            ring = np.array([mesh.pos[index] for index in row])
            arc = np.r_[0, np.cumsum(np.linalg.norm(np.diff(ring, axis=0), axis=1))]
            seam = (step[0] - (ridges[0] - 0.23)) / math.tau
            height_uv = v0 + span * distances[j] / distances[-1]
            for index, fraction in zip(row, arc / arc[-1]):
                mesh.uv[index] = list(texture_uv(BARK, u0 + widths * (fraction + seam), height_uv))
        if prior:
            for i in range(sides):
                mesh.face(prior[i], prior[i + 1], row[i + 1], row[i])
        elif root:
            mesh.face(*reversed(row[:-1]))
        prior = row
    mesh.face(*prior[:-1])


ROOT = np.array([-0.102, 0.0, -0.139])
STEM = [
    (0, -0.19, 0),
    (0.004, 0.022, 0.005),
    (0.022, 0.13, -0.002),
    (0.048, 0.32, 0.014),
    (0.064, 0.54, 0.037),
    (0.023, 0.72, 0.049),
    (-0.012, 0.86, 0.074),
    (0.028, 1.06, 0.090),
    (0.092, 1.29, 0.103),
    (0.077, 1.45, 0.146),
]
RADII = [0.102, 0.114, 0.108, 0.090, 0.083, 0.077, 0.066, 0.055, 0.035, 0.012]
# Each leader has its own insertion height and path through the canopy.
LEADERS = [
    (4, -0.66, 0.98, -0.14, 0.40),
    (5, -0.56, 1.18, 0.45, 0.40),
    (6, -0.15, 1.35, 0.62, 0.39),
    (5, 0.45, 1.13, 0.45, 0.43),
    (4, 0.72, 1.00, 0.03, 0.44),
    (6, 0.46, 1.34, -0.37, 0.42),
    (5, -0.02, 1.23, -0.57, 0.43),
    (5, -0.54, 1.07, -0.46, 0.36),
    (8, 0.09, 1.54, 0.11, 0.38),
]


def framework(middle=False):
    mesh = Mesh()
    pts = np.asarray(STEM) + ROOT
    keep = [0, 2, 4, 6, 9] if middle else [0, 1, 2, 3, 4, 5, 7, 8, 9]
    tube(
        mesh,
        pts[keep],
        np.asarray(RADII)[keep],
        8 if middle else 18,
        root=True,
        seed=11,
    )
    placements = []
    paths = []
    for i, (which, x, y, z, size) in enumerate(LEADERS):
        rng = random.Random(731 + i)
        start = pts[which]
        end = np.array([x, y, z]) + ROOT
        out = unit([x + 0.03, 0, z + 0.04])
        side = unit(np.cross(UP, out))
        parent = {
            1: (0, 0.43),
            2: (1, 0.37),
            4: (3, 0.43),
            6: (5, 0.34),
            7: (0, 0.57),
        }.get(i)
        if parent:
            host = paths[parent[0]]
            start = host(parent[1] - 0.055)
            departure = unit(host(parent[1] + 0.04) - start)
        else:
            departure = unit(pts[which + 1] - pts[which - 1])
            start = start - departure * 0.033
        end = (
            end
            + UP * ((-0.07, 0.04, 0.015, -0.015, -0.09, 0.035, 0.04, -0.04, 0.01)[i])
        )
        delta = end - start
        ctrl1 = (
            start
            + departure * (0.12 if parent else 0.16)
            + delta * 0.15
            + side * rng.uniform(-0.035, 0.033)
        )
        ctrl2 = (
            start
            + delta * 0.69
            + out * 0.052
            - UP * 0.060
            + side * rng.uniform(-0.081, 0.073)
        )

        def curve(t, p=start, a=ctrl1, b=ctrl2, e=end):
            return (
                (1 - t) ** 3 * p
                + 3 * t * (1 - t) ** 2 * a
                + 3 * (1 - t) * t * t * b
                + t**3 * e
            )

        paths.append(curve)
        rings = (0, 0.40, 0.76, 1) if middle else (0, 0.21, 0.49, 0.76, 1)
        base = 0.032 if parent else 0.055
        rr = [base * (1 - t) ** 0.80 + 0.0045 for t in rings]
        rr[0] = 0.012 if parent else 0.028
        tube(mesh, [curve(t) for t in rings], rr, 4 if middle or parent else 5, seed=i)
        for n, s in enumerate((-0.92, 0.88, 0.0)):
            branchFrom = curve((0.53, 0.83, 0.96)[n])
            end2 = (
                branchFrom
                + side * s * size * (0.28 if n != 0 else 0.17)
                + UP * (0.058 if n == 2 else rng.uniform(-0.044, 0.038))
            )
            if not middle and n != 2:
                tube(mesh, [branchFrom, end2], [0.014, 0.004], 3, seed=35 * i + n)
            verticality = (
                rng.uniform(-0.14, 0.30),
                rng.uniform(-0.28, 0.22),
                rng.uniform(0.24, 0.78),
            )[n]
            head = unit(
                out * (0.85 if s == 0 else 0.53)
                + side * s
                + UP * (verticality if i != 8 else 0.50)
            )
            right = unit(np.cross(UP, head))
            vertical = unit(np.cross(head, right))
            roll = rng.uniform(-0.36, 0.36)
            right2 = right * math.cos(roll) + vertical * math.sin(roll)
            vert2 = vertical * math.cos(roll) - right * math.sin(roll)
            scale = size * rng.uniform(1.08, 1.44)
            mat = np.column_stack((right2 * scale, vert2 * scale * 0.92, head * scale))
            pigment = rng.uniform(0.89, 1.0)
            tint = np.array(
                [
                    pigment * rng.uniform(0.96, 1.035),
                    pigment,
                    pigment * rng.uniform(0.93, 1.03),
                ]
            )
            placements.append((end2, mat, tint))
    return mesh, placements


def cluster_cards():
    mesh = Mesh()
    # The frontal spray is broad and low, the side capture leans left.
    # Trace their separate alpha envelopes, including a guard for filtered
    # mips. Keep the capture's original scale, centre and six-vertex fans.
    outlines = (
        ((.35, .19), (.92, .26), (.956, .51), (.79, .77), (.17, .75), (.025, .44)),
        ((.49, .10), (.73, .13), (.92, .55), (.39, .88), (.16, .55), (.16, .29)),
    )
    # Differently inclined cards retain depth from walking height and from the canyon ledges.
    for k, (az, elev) in enumerate(((0, 8), (90, 29))):
        right, up, _ = basis(az, elev)
        box = CLUSTERS[k]
        ring = []
        for u, v in outlines[k]:
            p = BOUGH_CENTRE + (right * (u - 0.5) + up * (v - 0.5)) * BOUGH_HALF * 2
            ring.append(
                mesh.vert(
                    p,
                    texture_uv(box, u, v),
                    normal=unit((p - BOUGH_CENTRE) * [1.35, 1.55, 1.3] + UP * 0.47),
                )
            )
        mesh.face(*ring)
    return mesh


def assembled():
    fine, places = framework()
    medium, _ = framework(True)
    spray = bough()
    inner = bough(True)
    cloud = cluster_cards()
    for index, (anchor, matrix, tint) in enumerate(places):
        fine.add(inner if index % 3 == 0 else spray, anchor, matrix, tint)
        medium.add(cloud, anchor, matrix, tint)
    return fine, medium


def impostor(layers):
    m = Mesh()
    for layer in layers:
        ring = []
        # Store a real three-dimensional bound. UVs encode the corner and depth slice
        # used by the stereo-safe view selector; the last tile is the whole-tree bake.
        # Common outline across the sixteen azimuth/elevation captures. Leave
        # room for mip filtering. The front slice never contains a trunk.
        foot, inset = (.12, .23) if layer == 1 else (0, .35)
        outline = (
            (inset, foot), (1 - inset, foot), (1, .41), (1, .75),
            (.75, 1), (.25, 1), (0, .75), (0, .41),
        )
        for u, v in outline:
            corner = np.array(
                [
                    (2 * u - 1) * HALF_FRAME,
                    (2 * v - 1) * HALF_FRAME,
                    (1 if (u < .5) == (v < .5) else -1) * HALF_FRAME,
                ]
            )
            ring.append(m.vert(CENTRE + corner, (u, v + 2 * layer)))
        m.face(*ring)
    return m
