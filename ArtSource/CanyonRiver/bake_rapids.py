"""Bake the opaque canyon river from its original ProBuilder ribbon and the two finished cliff banks.
Run with Python 3, numpy, scipy and Pillow. The small rock guide holds the seven world-space
collision surfaces from the river parent. Distances and all authoring coordinates are metres.
"""

from pathlib import Path
import re
import struct
import numpy as np
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
from PIL import Image
from waterline import Shoreline, cut_waterline

SOURCE = Path(__file__).resolve().parent
PROJECT = SOURCE.parents[1] / "AztecTrials"
OUT = PROJECT / "Assets/Models/azec/Canyon Rapids"
CLIFF = OUT.parent / "Canyon Escarpments"
ORIGIN = np.array([-325.65, 49.847, 1339.8])
SCALE = 3.1777334
TAU = 2 * np.pi
UP = np.array([0.0, 1.0, 0.0])


def length(v):
    return np.linalg.norm(v, axis=-1)


def unit(v):
    return v / np.maximum(np.expand_dims(length(v), -1), 1e-9)


class Channel:
    def __init__(self):
        original = PROJECT / "Assets/Scenes/VRCDefaultWorldScene/ProBuilder Meshes/pb_Mesh-140226.asset"
        text = original.read_text()
        raw = bytes.fromhex(re.search(r"_typelessdata: (\w+)", text)[1])
        count = int(re.search(r"m_VertexCount: (\d+)", text)[1])
        verts = np.frombuffer(raw, "<f4").reshape(count, -1)[:, :3].astype(float) * SCALE + ORIGIN
        ix = np.frombuffer(bytes.fromhex(re.search(r"m_IndexBuffer: (\w+)", text)[1]), "<u2").reshape(-1, 6)
        # Weld the two triangles per reach and identify the actual shared cross sections.
        reaches = [set(tuple(x) for x in np.round(verts[row], 4)) for row in ix[::-1]]
        rings = [a & b for a, b in zip(reaches, reaches[1:])]
        rings = [reaches[0] - rings[0], *rings, reaches[-1] - rings[-1]]
        pairs = []
        for ring in rings:
            a, b = sorted(ring)
            if pairs and length(a - pairs[-1][0]) + length(b - pairs[-1][1]) > length(
                a - pairs[-1][1]
            ) + length(b - pairs[-1][0]):
                a, b = b, a
            pairs.append(np.array([a, b]))
        self.shadow_faces = []
        self.sides = np.array(pairs)
        mid = self.sides.mean(axis=1)
        self.s = np.r_[0, np.cumsum(length(np.diff(mid[:, [0, 2]], axis=0)))]
        self.total = self.s[-1]
        distances = np.arange(0, self.total, 0.6)
        midpoints = self.at(distances, 0.5)
        self.tree = cKDTree(midpoints[:, [0, 2]])
        self.distances = distances

    def at(self, s, u):
        i = np.clip(np.searchsorted(self.s, s, side="right") - 1, 0, len(self.s) - 2)
        f = np.expand_dims((s - self.s[i]) / (self.s[i + 1] - self.s[i]), -1)
        left = self.sides[i, 0] * (1 - f) + self.sides[i + 1, 0] * f
        right = self.sides[i, 1] * (1 - f) + self.sides[i + 1, 1] * f
        return left + np.expand_dims(u, -1) * (right - left)

    def height(self, xz):
        # Interpolate along the original skewed cross sections, including their mitred bends.
        _, k = self.tree.query(xz)
        s = self.distances[k]
        u = np.full_like(s, 0.5, dtype=float)
        for _ in range(4):
            p = self.at(s, u)[..., [0, 2]]
            ds = (self.at(s + 0.05, u)[..., [0, 2]] - p) * 20
            du = (self.at(s, 1.0) - self.at(s, 0.0))[..., [0, 2]]
            det = ds[..., 0] * du[..., 1] - ds[..., 1] * du[..., 0]
            err = xz - p
            s = np.clip(s + (err[..., 0] * du[..., 1] - err[..., 1] * du[..., 0]) / det, 0, self.total)
            u = np.clip(u + (ds[..., 0] * err[..., 1] - ds[..., 1] * err[..., 0]) / det, -1, 2)
        return self.at(s, u)[..., 1], s, u


def cliff_waterline(channel, name):
    segments, slopes = [], []
    with (CLIFF / (name + ".escarpment")).open("rb") as f:

        def ints(n):
            return struct.unpack("<" + "i" * n, f.read(4 * n))

        version, tiles = ints(2)
        assert version in (3, 4, 5)
        for _ in range(tiles):
            f.read(8)
            origin = np.frombuffer(f.read(12), "<f4")
            for lod in range(3):
                n, ni, solid = ints(3)
                verts = np.frombuffer(f.read(12 * n), "<f4").reshape(-1, 3) + origin
                f.seek(n * 16, 1)
                faces = np.frombuffer(f.read(4 * ni), "<i4")[:solid].reshape(-1, 3)
                if lod == 0:
                    faces3 = verts[faces]
                    channel.shadow_faces.append(faces3[faces3[:, :, 1].min(axis=1) > 62])
                if lod == 0 and np.min(verts[:, 1]) < 70:
                    line, incline = cut_waterline(verts, faces, channel.height(verts[:, [0, 2]])[0])
                    segments.extend(line)
                    slopes.extend(incline)
                if lod == 1:
                    if version == 5:
                        nv, nt = ints(2)
                        f.seek(12 * nv + 4 * nt, 1)
                    else:
                        f.seek(ints(1)[0] * 4, 1)
            if version >= 4:
                f.seek(ints(1)[0] * 24, 1)
        assert not f.read(1)
    return np.array(segments), np.array(slopes)


class Banks:
    def __init__(self, channel):
        self.s = np.r_[np.arange(0, channel.total, 1.5), channel.total]
        banks = []
        self.sections = []
        for name in ("Temple bank", "Zipline bank"):
            segs, incline = cliff_waterline(channel, name)
            self.sections.append((segs, incline, None))
            a = segs[:, 0]
            side = segs[:, 1] - a
            samples = []
            for s in self.s:
                left = channel.at(s, 0)[[0, 2]]
                across = (channel.at(s, 1) - channel.at(s, 0))[[0, 2]]
                det = across[0] * side[:, 1] - across[1] * side[:, 0]
                valid = abs(det) > 1e-8
                delta = a - left
                t = np.divide(
                    delta[:, 0] * side[:, 1] - delta[:, 1] * side[:, 0],
                    det,
                    out=np.zeros(len(a)),
                    where=valid,
                )
                q = np.divide(
                    delta[:, 0] * across[1] - delta[:, 1] * across[0], det, out=np.zeros(len(a)), where=valid
                )
                inside = t[valid & (q >= 0) & (q <= 1) & (t > -0.65) & (t < 1.65)]
                samples.append(inside[np.argmin(abs(inside - 0.5))] if len(inside) else np.nan)
            samples = np.asarray(samples)
            valid = np.isfinite(samples)
            if not valid.any():
                raise ValueError("No intersections with " + name)
            banks.append(np.interp(self.s, self.s[valid], samples[valid]))
        self.low = np.minimum(*banks).clip(0.005, 0.935)
        self.high = np.maximum(*banks).clip(0.065, 0.995)

    def at(self, s):
        return np.interp(s, self.s, self.low), np.interp(s, self.s, self.high)


def read_originals():
    with (SOURCE / "Outcrop guides.bin").open("rb") as f:
        (count,) = struct.unpack("<i", f.read(4))
        for _ in range(count):
            name = f.read(f.read(1)[0]).decode()
            n, k = struct.unpack("<ii", f.read(8))
            v = np.frombuffer(f.read(12 * n), "<f4").reshape(-1, 3).astype(float)
            ix = np.frombuffer(f.read(4 * k), "<i4").reshape(-1, 3)
            yield name, v, ix


def soften(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def shadow_at_water(channel, points):
    from PIL import ImageDraw

    direction = np.array([-0.81, -0.30]) / 0.50

    def project(v):
        return v[..., [0, 2]] - (v[..., 1, None] - 57.0) * direction

    origin = np.array([-480.0, 705.0])
    step = 1.55
    canvas = Image.new("L", (760, 580), 0)
    draw = ImageDraw.Draw(canvas)
    for faces in channel.shadow_faces:
        points2 = ((project(faces) - origin) / step).round().astype(int)
        for t in points2:
            draw.polygon(tuple(map(tuple, t)), fill=255)
    mask = ndi.gaussian_filter(np.array(canvas).astype(float) / 255.0, 2.1)
    q = (project(points) - origin) / step
    return ndi.map_coordinates(mask, [q[..., 1], q[..., 0]], order=1, mode="nearest")


def field(channel, banks, obstacles):
    from PIL import ImageDraw

    width, height = 256, 1024
    s = ((np.arange(height) + 0.5) / height * channel.total)[:, None]
    u = ((np.arange(width) + 0.5) / width)[None, :]
    world = channel.at(s, u)
    raw_width = length(channel.at(s, 1) - channel.at(s, 0))
    lo, hi = banks.at(s)
    w = (hi - lo) * raw_width
    lateral = (u - lo) * raw_width
    wall = np.minimum(lateral, w - lateral)
    shadows = shadow_at_water(channel, world)
    sunlight = np.clip(1.0 - shadows * 0.77, 0, 1)
    # Keep a cooler, quieter pool under the cliffs with some sky reflected on both sides.
    light = np.clip(0.16 + 0.69 * sunlight + 0.13 * np.exp(-abs(wall) / 7), 0, 1)
    steer = (1.05 * np.sin(s / 19.0 + u * 6.6) + 2.55 * np.sin(s / 51.0 + u * 3.8)) * np.sin(u * np.pi)
    turbulence = 0.12 + 0.16 * (0.5 + 0.5 * np.sin(s / 27.0 + u * 9))
    turbulence = turbulence + np.zeros_like(lateral)
    standing = np.zeros_like(lateral)
    # The fine shoreline is carried by the fitted mesh. Here only broad bank shear remains.
    turbulence += 0.10 * np.exp(-abs(wall) / 5)
    solid = Image.new("L", (width, height), 0)
    draw = ImageDraw.Draw(solid)
    for footprint in obstacles:
        _, ds, du = channel.height(footprint)
        if np.max(du) < 0 or np.min(du) > 1:
            continue
        ds0 = (max(ds) + min(ds)) * 0.5
        u0 = (max(du) + min(du)) * 0.5
        localw = float(np.interp(ds0, s[:, 0], raw_width[:, 0]))
        half_s = max(1.0, (max(ds) - min(ds)) * 0.5)
        half_x = max(0.9, (max(du) - min(du)) * 0.5 * localw)
        draw.polygon(list(zip(du * width, ds / channel.total * height)), fill=255)
        roi = (s[:, 0] > ds0 - half_s * 2 - 11) & (s[:, 0] < ds0 + half_s * 5 + 36)
        d = s[roi] - ds0
        x = (u - u0) * localw
        behind = soften((d - half_s * 0.1) / (half_s * 0.84 + 1))
        stem = np.maximum(0, d - half_s * 0.2)
        wake_length = 13 + half_s * 3.8
        # Water peels off both shoulders; their frothy shear lines gradually converge and fray.
        width_after = half_x * (1.03 - 0.62 * np.minimum(1, stem / wake_length)) + 0.65
        braid = width_after + 0.10 * stem * np.sin(stem / (half_s + 4) + u0 * 7) * np.exp(-stem / wake_length)
        seam = np.exp(-(((abs(x) - braid) / (1.4 + 0.073 * stem + half_x * 0.11)) ** 2))
        trail = np.exp(-np.maximum(d, 0) / wake_length)
        bow = np.exp(-(((d + half_s * 0.66) / (half_s * 0.51 + 1.9)) ** 2) - (x / (half_x + 2.7)) ** 4)
        wake = behind * trail * seam
        standing[roi] = np.maximum(standing[roi], 0.71 * wake + 0.28 * bow)
        wake_pool = behind * trail * np.exp(-((x / (half_x + 0.08 * stem + 1.2)) ** 2))
        turbulence[roi] = np.maximum(
            turbulence[roi], np.clip(0.90 * wake_pool + 0.74 * wake + 0.66 * bow, 0, 1)
        )
        steering = (
            np.tanh(x / (half_x * 0.49 + 0.85))
            * min(7, half_x * 0.58)
            * np.exp(-(((abs(x) - half_x * 0.66) / (half_x + 3)) ** 2))
        )
        steering = steering * np.exp(-(((d + half_s * 0.20) / (half_s * 1.8 + 10)) ** 2))
        steer[roi] -= steering
    distance = ndi.distance_transform_edt(
        np.array(solid) == 0, sampling=(channel.total / height, float(np.median(raw_width)) / width)
    )
    # Leave the sheltered rock contact open. Foam leaving the shoulders is still picked up
    # by the downstream wakes above; the waterline itself uses the measured face direction.
    turbulence = np.maximum(turbulence, 0.37 * np.exp(-distance / 3.0))
    # Shallow diagonal bed sills leave a deep, visibly faster tongue between broken wave trains.
    for k, (station, mid, span) in enumerate(
        [
            (82, 0.48, 0.27),
            (163, 0.59, 0.20),
            (251, 0.39, 0.32),
            (309, 0.50, 0.26),
            (359, 0.52, 0.26),
            (409, 0.39, 0.25),
            (459, 0.45, 0.24),
            (505, 0.39, 0.28),
            (546, 0.55, 0.24),
            (585, 0.55, 0.34),
            (611, 0.36, 0.27),
            (659, 0.54, 0.24),
            (702, 0.54, 0.35),
            (777, 0.41, 0.26),
            (817, 0.47, 0.35),
            (904, 0.32, 0.23),
            (984, 0.45, 0.25),
        ]
    ):
        cross = (u - mid) * raw_width
        d = s - station
        curv = d - 0.27 * cross * np.cos(k * 2.4) - 0.009 * cross**2 - 2.15 * np.sin(cross * 0.12 + k)
        crossfade = np.exp(-(((u - mid) / span) ** 4))
        pool = np.exp(-((curv / 12.7) ** 2)) * crossfade
        turbulence = np.maximum(turbulence, pool * 0.92)
        for j in range(3 + k % 2):
            crest = np.exp(-(((curv - j * (3.4 + 0.38 * j)) / (1.18 + 0.19 * j)) ** 2))
            broken = 0.5 + 0.5 * np.sin(cross * 0.19 + k * 1.33 + j * 0.93)
            standing = np.maximum(standing, crossfade * crest * (0.43 + 0.30 * broken) * (1 - j * 0.12))
    steer = ndi.gaussian_filter(steer, (1.15, 1.1), mode="nearest")
    rgba = np.stack(
        [np.clip(0.5 + steer / 28.0, 0, 1), light, np.clip(standing, 0, 1), np.clip(turbulence, 0, 1)],
        axis=-1,
    )
    Image.fromarray(np.round(rgba[::-1] * 255).astype("B")).save(OUT / "Current and breakers.png")


def whitewater_tile():
    # All channels are band-limited, periodic data. R = directional wave slope, G = foam lace,
    # B = breaking wave crests, A = low frequency distortion. A is data, not surface opacity.
    from scipy.spatial import cKDTree

    n = 512
    rng = np.random.default_rng(8021)
    yy, xx = np.mgrid[:n, :n] / n

    def noise(scale):
        a = ndi.gaussian_filter(rng.normal(size=(n, n)), scale, mode="wrap")
        return a / max(a.std(), 1e-5)

    n0, n1, n2, n3 = (noise(s) for s in (40, 18, 7, 2.2))
    warp_x = (xx + 0.054 * n0 + 0.018 * n2) % 1
    warp_y = (yy + 0.057 * n1 + 0.013 * n2) % 1
    phase = TAU * (yy * 6 + xx * 1.0) + 1.55 * n0 + 0.68 * n1 + 0.32 * n2
    ripple = (
        np.sin(phase)
        + 0.66 * np.sin(TAU * (yy * 12 - xx * 3) + 1.6 * n1 + 0.55 * n2)
        + 0.27 * np.sin(TAU * (yy * 24 + xx * 4) + n2 * 1.9)
    )
    slope = np.clip(0.5 + ripple * 0.225, 0, 1)

    def cells(size):
        y, x = np.indices((size, size))
        pts = (np.stack([x, y], axis=-1) + rng.uniform(0.08, 0.92, (size, size, 2))).reshape(-1, 2) / size
        tree = cKDTree(pts, boxsize=1.0)
        distances = tree.query(np.stack([warp_x, warp_y], axis=-1), k=2)[0]
        return (distances[:, :, 1] - distances[:, :, 0]) * size

    lace1 = np.exp(-((cells(8) / (0.128 + 0.042 * soften(n1 + 0.4))) ** 2))
    lace2 = np.exp(-((cells(21) / 0.14) ** 2))
    lace = np.clip(
        (lace1 * 0.83 + lace2 * 0.54 * soften(0.58 + 0.47 * n2)) * soften(0.83 + n3 * 0.19) + 0.08 * n3, 0, 1
    )
    crest = soften((ripple - 0.23) * 0.72) * soften(0.61 + 0.42 * n1 + 0.14 * n2)
    warp = np.clip(0.5 + 0.17 * n0 + 0.095 * n1 + 0.045 * n2, 0, 1)
    Image.fromarray(np.round(np.stack([slope, lace, crest, warp], axis=-1) * 255).astype("B")).save(
        OUT / "Whitewater detail.png"
    )


def write_river(channel, groups, shoreline):
    surface = shoreline.surface(channel)
    # The cliff importer uses these same level cross sections to shade the wall above the water.
    with (OUT / "River stages.bytes").open("wb") as f:
        f.write(struct.pack("<i", len(channel.sides)))
        f.write(channel.sides.astype("<f4").tobytes())
    with (OUT / "Canyon river.canyonriver").open("wb") as f:
        f.write(b"RPD1")
        surface.write(f, ORIGIN, SCALE)
        f.write(struct.pack("<i", len(groups)))
        for key, levels in sorted(groups.items()):
            near = levels[0]
            positions = np.array(near.vertices)[:, :3]
            pivot = (positions.min(axis=0) + positions.max(axis=0)) * 0.5
            f.write(struct.pack("<i3f", key, *pivot))
            for mesh in levels:
                if len(mesh.vertices) >= 65535:
                    raise ValueError("Split the riverbank reach")
                mesh.write(f, pivot)
    print(
        f"Surface {len(surface.vertices)} vertices, {len(surface.indices) // 3} triangles, {len(groups)} bank patches"
    )
    print("Banks by LOD:", [sum(len(group[i].vertices) for group in groups.values()) for i in (0, 1, 2)])


def bake():
    from river_scenery import make_scenery

    OUT.mkdir(parents=True, exist_ok=True)
    channel = Channel()
    banks = Banks(channel)
    groups, outlines, shore_sections = make_scenery(channel, banks)
    field(channel, banks, outlines)
    whitewater_tile()
    write_river(channel, groups, Shoreline(channel, banks, shore_sections))
    print(len(outlines), "waterline contacts")


if __name__ == "__main__":
    bake()
