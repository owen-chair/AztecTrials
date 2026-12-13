"""Bake the outdoor limestone walls. Run from the repository with Python 3, numpy,
scipy, scikit-image and meshoptimizer. The guide stores the approved canyon envelope
and hill driving surface in Unity world metres. Unity imports each sector as one prefab.
"""

import ctypes
import struct
from pathlib import Path

import meshoptimizer as mo
import numpy as np

# meshoptimizer 0.2.30a0 on Windows omits this one ctypes signature.
from meshoptimizer._loader import lib
from scipy import ndimage as ndi
from scipy.interpolate import PchipInterpolator
from scipy.spatial import cKDTree
from skimage.measure import marching_cubes

if not lib.meshopt_simplifyWithAttributes.argtypes:
    f = ctypes.POINTER(ctypes.c_float)
    u = ctypes.POINTER(ctypes.c_uint)
    size = ctypes.c_size_t
    lib.meshopt_simplifyWithAttributes.argtypes = [
        u,
        u,
        size,
        f,
        size,
        size,
        f,
        size,
        f,
        size,
        ctypes.POINTER(ctypes.c_ubyte),
        size,
        ctypes.c_float,
        ctypes.c_uint,
        f,
    ]
    lib.meshopt_simplifyWithAttributes.restype = size

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[1] / "AztecTrials/Assets/Models/azec/Canyon Escarpments"
SECTORS = ("Temple bank", "Zipline bank", "Lower ascent", "Upper ascent")
STEP = 2.0
TILE = 112.0


def saturate(a):
    return np.clip(a, 0, 1)


def ease(a):
    a = saturate(a)
    return a * a * (3 - 2 * a)


def noise(x, z, scale, phase=0):
    """Smooth deterministic value noise in metres, independent of chunk boundaries."""
    a, b = x / scale + phase * 7.13, z / scale - phase * 3.51
    i, j = np.floor(a), np.floor(b)
    u, v = ease(a - i), ease(b - j)

    def corner(ii, jj):
        h = np.sin(ii * 127.1 + jj * 311.7 + phase * 13.428) * 43758.5453
        return 2.0 * (h - np.floor(h)) - 1

    return ((1 - u) * corner(i, j) + u * corner(i + 1, j)) * (1 - v) + (
        (1 - u) * corner(i, j + 1) + u * corner(i + 1, j + 1)
    ) * v


def raster(vertices, triangles, xs, zs):
    """Exact vertical intersections with the authoring guide, including tilted slabs."""
    lo = np.full((len(xs), len(zs)), np.inf, np.float32)
    hi = -lo.copy()
    for p, q, r in vertices[triangles]:
        x0, x1 = np.searchsorted(xs, [min(p[0], q[0], r[0]), max(p[0], q[0], r[0])], side="left")
        z0, z1 = np.searchsorted(zs, [min(p[2], q[2], r[2]), max(p[2], q[2], r[2])], side="left")
        if x1 <= x0 or z1 <= z0:
            continue
        x = xs[x0:x1, None] - p[0]
        z = zs[None, z0:z1] - p[2]
        a, b = q - p, r - p
        det = a[0] * b[2] - a[2] * b[0]
        if abs(det) < 1e-7:
            continue
        u = (x * b[2] - z * b[0]) / det
        v = (z * a[0] - x * a[2]) / det
        y = p[1] + u * a[1] + v * b[1]
        inside = (u >= -1e-5) & (v >= -1e-5) & (u + v <= 1.00001)
        sl = np.s_[x0:x1, z0:z1]
        np.minimum(lo[sl], y, out=lo[sl], where=inside)
        np.maximum(hi[sl], y, out=hi[sl], where=inside)
    return lo, hi


def extended(values, valid, sigma):
    nearest = ndi.distance_transform_edt(~valid, return_distances=False, return_indices=True)
    return ndi.gaussian_filter(values[tuple(nearest)], sigma)


def geology(x, z, y):
    # Two fracture sets break up broad, continuous sedimentary beds.
    w = x * 0.72 + z * 0.69 + 5.3 * np.sin(z * 0.034) + 2.4 * np.sin(x * 0.093) + y * 0.046
    k = x * 0.87 - z * 0.49 + 6 * np.sin(z * 0.025 + x * 0.013) - y * 0.075
    f1 = abs(np.sin(w * 0.099 + 0.51 * np.sin(w * 0.032)))
    f2 = abs(np.sin(k * 0.071 + 0.48 * np.sin(k * 0.041)))
    joint1 = np.exp(-np.square(f1 / 0.23))
    joint2 = np.exp(-np.square(f2 / 0.18))
    seam = y + 0.041 * x - 0.018 * z + 1.05 * np.sin(x * 0.033 + z * 0.022) + 0.4 * np.sin(z * 0.09)
    bed = abs(np.sin(seam * 0.177 + 0.66 * np.sin(seam * 0.079)))
    parting = np.exp(-np.square(bed / 0.24))
    band = np.sin(seam * 0.175 + 0.66 * np.sin(seam * 0.079))
    return joint1, joint2, parting, band


def foot_of_cliff(field, xs, ys, zs):
    """Continue the overhanging beds behind the bent palm down into the approach."""
    X, Z = xs[:, None], zs[None, :]
    # Use the footprint of the overhang itself. Its two shoulders meet above the
    # palm but the blockout undersides retreat in opposite directions below it.
    overhang = field[:, :, (ys >= 99) & (ys <= 118)].max(axis=2)
    overhang = ndi.grey_closing(overhang, size=(7, 5))
    limit = 15.5 * (1 - ((X + 252) / 36) ** 2 - ((Z - 807) / 26) ** 2)
    top = 115.4 + 1.4 * noise(X, Z, 12, 76)
    foot = 43.3 + 1.6 * noise(X, Z, 17, 34)
    for j, y in enumerate(ys):
        if y > 120 or y < 40:
            continue
        joint, _, seam, bed = geology(X, Z, y)
        face = overhang - 1.7 - 1.6 * joint - 0.9 * seam + 0.72 * bed
        face += 1.8 * ease((90 - y) / 14)
        support = np.minimum(np.minimum(face, limit + 0.35 * bed), np.minimum(top - y, y - foot))
        np.maximum(field[:, :, j], support, out=field[:, :, j])


# The inner lip curves with the climb. The first few metres submerge into the
# approach apron, outside the westward sunset sightline. The far end runs into
# the existing upper buttress where the drive turns towards the zipline.
RIM_GUIDE = np.array([
    # world X, world Z, crest above the nearby road grade
    [-247, 731, -3], [-236, 737, 0.4], [-223, 744, 3.6], [-207, 752, 5.8],
    [-189, 754, 3.5], [-169, 756.6, 6.8], [-149, 754.4, 4.7], [-132, 752.7, 6.0],
    [-116, 755.5, 5.4], [-102, 754.3, 3.6], [-86, 755.1, 5.5], [-73, 761, 7.5],
    [-57, 768.8, 5.9], [-42, 779.2, 6.4], [-30, 791.3, 5.7],
    [-18, 804.1, 5.4], [-10, 814.5, 5.4], [-4, 823.5, 4.0],
])


def climb_shoulder(field, xs, ys, zs, drive):
    """A solid terrace with an inward-facing scarp, under the full exposed dirt edge."""
    Z = zs[None, :]
    X = xs[:, None]
    lip, lift = PchipInterpolator(RIM_GUIDE[:, 0], RIM_GUIDE[:, 1:], axis=0)(
        np.clip(xs, RIM_GUIDE[0, 0], RIM_GUIDE[-1, 0])
    ).T
    lip += 0.85 * np.sin(xs * 0.19) + 0.48 * np.cos(xs * 0.32)
    road_mask = np.isfinite(drive)
    surface = extended(drive, road_mask, 0.85)
    # The road mesh includes its sloping dirt shoulder. Sample inboard to choose
    # the visible rock height, and follow the actual outer boundary for the skirt.
    lane = np.interp(lip + 12.5, zs, np.arange(len(zs)))
    grade = ndi.map_coordinates(surface, [np.arange(len(xs)), lane], order=1)
    crest = grade + lift
    land_rows = np.flatnonzero(road_mask.any(axis=1))
    outer = zs[np.argmax(road_mask[land_rows], axis=1)]
    back = np.interp(xs, xs[land_rows], outer)
    back = np.minimum(ndi.gaussian_filter1d(back, 1.0) - 6.5, lip - 13.5)
    # At the foot of the outside face the northern edge of River reach 4 lies
    # below the road. Feather the rock toe through that lower bank at its own
    # grade, closing the strip of sky between the two terrain meshes.
    lower_bank = np.interp(xs, [-244, -204, -182, -163, -150, -130, -119, -101, -88],
                          [726, 724, 723, 718, 713, 712, 715, 716, 725])
    toe_width = np.maximum(0, back - lower_bank) * ease((xs + 245) / 13) * ease((-83 - xs) / 13)
    across = lip[:, None] - Z
    depth = ease((across - 3.8) / np.maximum(6, (lip - back - 6.0)[:, None]))
    edge_grade = ndi.map_coordinates(surface, [np.arange(len(xs)), np.interp(back + 6, zs, np.arange(len(zs)))], order=1)
    crown = crest[:, None] * (1 - depth) + (edge_grade[:, None] + 1.6) * depth
    crown += 0.95 * noise(X, Z, 9, 61) + 0.4 * noise(X, Z, 4, 13)
    # Leave the dirt wholly buried at its cut edge, including the irregular
    # triangles that extend a little farther than the smoothed footprint.
    crown = np.maximum(crown, np.where(road_mask & (depth > 0.68), drive + 0.65, -1000))
    end = np.minimum(X + 248.6, -2.7 - X) + 0.43 * np.sin(0.17 * Z)
    base = 25 + 0.12 * (X + 210) + 1.8 * np.sin(X / 23)
    for j, y in enumerate(ys):
        j1, j2, seam, bed = geology(X, Z, y)
        below = ease((crown - y) / 6)
        front = across + 0.50 * bed - 0.70 * seam - 0.85 * j1 - 0.55 * j2
        front += below * (0.85 + 0.6 * np.cos(X * 0.20 + y * 0.21))
        talus = toe_width * ease((edge_grade + 2.8 - y) / np.maximum(5, edge_grade - 78))
        rear = Z - back[:, None] + talus[:, None] + 0.75 * bed - 0.55 * seam
        # Let the shelf curl over its garden lip rather than producing a
        # razor edge where the horizontal and vertical fields meet.
        side = np.minimum(np.minimum(front, rear), end + 0.37 * bed - 0.24 * j1)
        roof = crown - y
        terrace = np.minimum(side, roof) - np.maximum(2.1 - abs(side - roof), 0) ** 2 / 8.4
        terrace = np.minimum(terrace, y - base)
        np.maximum(field[:, :, j], terrace, out=field[:, :, j])
    return xs, lip, crest


def rim_plantings(rim, field, origin):
    """Sample the finished crest for the shared riverbank fern and pepper meshes."""
    xs, lip, crest = rim
    rng = np.random.default_rng(4983)
    ys = origin[1] + STEP * np.arange(field.shape[2])
    offsets = np.arange(-5.2, 1.5, 0.33)
    plants = []
    for centre, count in ((-220, 5), (-205, 8), (-190, 5), (-174, 10), (-156, 7),
                          (-142, 6), (-129, 10), (-113, 9), (-98, 5), (-84, 8),
                          (-70, 9), (-57, 6), (-46, 7), (-34, 5)):
        for i in range(count):
            x = centre + (i - (count - 1) / 2) * 1.32 + rng.uniform(-0.55, 0.55)
            z0 = np.interp(x, xs, lip)
            target = np.interp(x, xs, crest)
            heights = np.flatnonzero((ys > target - 6) & (ys < target + 6))
            zg, yg = np.meshgrid((z0 + offsets - origin[2]) / STEP, heights, indexing="ij")
            samples = ndi.map_coordinates(field, [np.full_like(zg, (x - origin[0]) / STEP), zg, yg], order=1)
            top = np.full(len(offsets), -np.inf)
            for k, profile in enumerate(samples):
                inside = np.flatnonzero(profile >= 0)
                if len(inside) and inside[-1] + 1 < len(profile):
                    a = inside[-1]
                    top[k] = ys[heights[a]] + STEP * profile[a] / (profile[a] - profile[a + 1])
            valid = np.isfinite(top)
            if not valid.any():
                continue
            rim_samples = np.flatnonzero(valid & (top > top[valid].max() - rng.uniform(0.55, 1.0)))
            k = rim_samples[-1]
            kind = (i + int(centre)) % 3
            if kind == 2:
                k = max(rim_samples[0], k - rng.integers(3, 8))
            slope = (np.interp(x + 1, xs, lip) - np.interp(x - 1, xs, lip)) * 0.5
            yaw = np.degrees(np.arctan2(-slope, 1)) + rng.uniform(-30, 30)
            plants.append((np.array([x, top[k] - 0.25, z0 + offsets[k]]), yaw, rng.uniform(1.28, 2.2), kind))
    return plants


def rim_silhouette(vertices, rim):
    """Retain the lip and its front break at the same stations in every LOD."""
    locked = np.zeros(len(vertices), dtype=bool)
    if rim is not None:
        xs, lip, crest = rim
        along = np.arange(-235, -18, 3.5)
        z = np.interp(along, xs, lip)
        y = np.interp(along, xs, crest)
        tree = cKDTree(vertices)
        for dz, dy in ((-2.6, -0.4), (-0.5, -1.6), (0.2, -4.5)):
            distance, index = tree.query(np.column_stack((along, y + dy, z + dz)))
            locked[index[distance < 4.6]] = True
    return locked


def make_field(sources, road, name):
    allv = np.concatenate([v for v, t, tier in sources])
    lower = np.floor((allv.min(0) - 17) / STEP) * STEP
    upper = np.ceil((allv.max(0) + 17) / STEP) * STEP
    ascent = name in SECTORS[2:]
    if ascent:
        # The four old outboard boulders end below the road. The upper sector's
        # culling bounds cover the entire new connected terrace on that side.
        sources = [(v, t, tier) for v, t, tier in sources
                   if not (tier == 0 and -225 < v[:, 0].mean() < -32 and v[:, 2].mean() < 748)]
    if name == "Upper ascent":
        lower[0] = min(lower[0], -258)
        lower[1] = min(lower[1], 8)
    xs, ys, zs = (np.arange(lower[i], upper[i] + STEP, STEP, dtype="f4") for i in range(3))
    X, Z = xs[:, None], zs[None, :]
    shape = (len(xs), len(zs))
    slab = np.full((*shape, len(ys)), -1000, "f4")
    original = np.zeros(slab.shape, bool)
    known = []
    for v, t, tier in sources:
        # A local raster keeps the guide intersection work proportional to its footprint.
        xa, xb = np.searchsorted(xs, [v[:, 0].min() - 1, v[:, 0].max() + 1])
        za, zb = np.searchsorted(zs, [v[:, 2].min() - 1, v[:, 2].max() + 1])
        loc = np.s_[xa:xb, za:zb]
        lo, hi = raster(v, t, xs[xa:xb], zs[za:zb])
        original[loc] |= (ys >= lo[..., None]) & (ys <= hi[..., None])
        known.append((loc, lo, hi, v[:, 1].min(), v[:, 1].max(), tier))
    broad = 3.4 * noise(X, Z, 28, 3) + 2.1 * noise(X, Z, 12, 2)
    for tier in sorted({e[-1] for e in known}):
        plan = np.zeros(shape, bool)
        bot = np.full(shape, np.inf, "f4")
        cap = -bot.copy()
        for sl, lo, hi, y0, y1, level in known:
            if level != tier:
                continue
            # A joined intermediate section is the scarp batter. The source
            # crowns still locate the vegetation and the two playable plateaux.
            plan[sl] |= (lo <= y0 + 0.69 * (y1 - y0)) & (hi >= y0 + 0.36 * (y1 - y0))
            np.minimum(bot[sl], lo, out=bot[sl])
            np.maximum(cap[sl], hi, out=cap[sl])
        valid = np.isfinite(cap)
        cap = extended(cap, valid, 1.1)
        cap += np.minimum(6, np.maximum(0, ndi.grey_closing(cap, size=(13, 13)) - cap))
        bot = extended(bot, valid, 3)
        plan = ndi.binary_closing(plan, iterations=4)
        plan = ndi.gaussian_filter(plan.astype("f4"), 1.9) > 0.36
        sd = ndi.gaussian_filter(
            (ndi.distance_transform_edt(plan) - ndi.distance_transform_edt(~plan)).astype("f4") * STEP,
            1.3,
        )
        # Gentle rounding of the rim becomes a hard broken face just below it.
        for j, y in enumerate(ys):
            j1, j2, parting, band = geology(X, Z, y)
            crown = cap - y
            base = y - bot
            course = sd + broad + 1.15 * band - 2.6 * parting - 5.6 * j1 - 3.9 * j2
            course -= 0.048 * (y - (cap + bot) * 0.5)
            course += 2.4 * ease((8 - base) / 8)
            hood = np.minimum(course, crown) - np.maximum(3.8 - abs(course - crown), 0) ** 2 / 15.2
            mixed = np.minimum(hood, base)
            np.maximum(slab[:, :, j], mixed, out=slab[:, :, j])
    # Keep the old walkable ground/poles and vehicle headroom on the actual
    # approach, while letting the visible faces farther out become near-vertical.
    _, drive = raster(road[0], road[1], xs, zs)
    gate = np.sqrt((X + 29) ** 2 + (Z - 852) ** 2)
    preserve = (gate < 28) | np.isfinite(drive)
    if np.any(preserve):
        ix, iz = np.where(preserve)
        sx = slice(max(0, ix.min() - 5), min(len(xs), ix.max() + 6))
        sz = slice(max(0, iz.min() - 5), min(len(zs), iz.max() + 6))
        old = original[sx, sz]
        ds = ((ndi.distance_transform_edt(old) - ndi.distance_transform_edt(~old)) * STEP).astype("f4")
        driveHere = drive[sx, sz]
        for j, y in enumerate(ys):
            tol = np.maximum(0, np.maximum(driveHere - y - 1.5, y - driveHere - 7)) * 2.4
            gateTol = np.maximum(0, gate[sx, sz] - 10) * 1.4 + np.maximum(0, abs(y - 158) - 9) * 1.3
            tol = np.minimum(tol, gateTol)
            f = slab[sx, sz, j]
            np.minimum(f, ds[:, :, j] + 0.65 + tol, out=f)
            # Recover original ground immediately beneath the zipline launch.
            keep = np.maximum(0, gate[sx, sz] - 10) * 1.7 + np.maximum(0, abs(y - 153) - 6) * 1.7
            np.maximum(f, ds[:, :, j] - keep, out=f)
    if name == "Zipline bank":
        # The launch deck follows the dirt mesh right to the lip. Build a pedestal from
        # that surveyed outline, with a recessed toe and exactly the road's cap grade.
        footprint = np.isfinite(drive) & (((X + 28) / 34) ** 2 + ((Z - 858) / 29) ** 2 < 1)
        edge = ndi.gaussian_filter(
            (ndi.distance_transform_edt(footprint) - ndi.distance_transform_edt(~footprint)) * STEP,
            0.65,
        )
        deck = extended(np.where(footprint, drive, 0), footprint, 0.45) - 0.48
        for j, y in enumerate(ys):
            below = saturate((deck - y) / 13)
            toe = below * (
                1.3 + 1.3 * np.sin(0.107 * X + 0.085 * Z) + 0.8 * np.sin(0.21 * y + 0.043 * X)
            )
            pedestal = np.minimum(np.minimum(edge - toe, deck - y), y - 43)
            np.maximum(slab[:, :, j], pedestal, out=slab[:, :, j])
    rim = None
    if name == "Lower ascent":
        foot_of_cliff(slab, xs, ys, zs)
    elif name == "Upper ascent":
        rim = climb_shoulder(slab, xs, ys, zs, drive)
    return slab, lower, rim


def illumination(v, n, vol, origin):
    x, y, z = v.T
    j1, j2, bed, band = geology(x, z, y)
    shadow = np.zeros(len(v))
    cavity = np.zeros(len(v))
    sun = np.array([-0.81, 0.50, -0.30])

    def sample(offset):
        grid = (v + offset - origin) / STEP
        return ndi.map_coordinates(vol, grid[:, [0, 2, 1]].T, order=1, mode="constant", cval=-80)

    # Bake broad penumbras and local occlusion against the actual continuous relief.
    for length, weight in [(3, 0.36), (7, 0.30), (16, 0.22), (32, 0.12)]:
        cavity += weight * saturate(1 + sample(n * length) / length)
    for length in [3, 7, 14, 27, 53]:
        shadow = np.maximum(
            shadow, ease((sample(n * 1.1 + sun * length) + length * 0.09) / (1.1 + length * 0.17))
        )
    face = saturate((n @ sun + 0.12) / 1.12) * (1 - 0.78 * shadow)
    sunlit = (0.52 + 0.46 * face) * (1 - 0.43 * cavity)
    ochre = noise(x + y * 0.17, z - y * 0.21, 32, 8) * 0.5 + 0.5
    streak = 0.18 * j1 + 0.15 * j2 + 0.10 * bed
    variations = 1 + 0.067 * noise(x + y * 0.18, z, 16, 1) + 0.046 * band - streak
    light = sunlit * variations
    rgb = np.stack(
        [light * (1.01 + 0.07 * ochre), light * (0.97 - 0.045 * ochre), light * (0.93 - 0.13 * ochre)],
        axis=1,
    )
    # Root pockets run along the lip; separate damp joints allow narrow vertical gardens.
    top_sample = sample(n * 1.6 + np.array([0, 6.0, 0]))
    patch = (
        noise(x, z, 24, 15) * 0.60
        + noise(x + y * 0.09, z, 9, 12) * 0.28
        + noise(x * 0.85 + y * 0.41, z, 19, 5) * 0.30
    )
    crest = ease((n[:, 1] - 0.20) / 0.6)
    damp = (j1 * 0.78 + j2 * 0.54) * (0.48 + 0.52 * ease((noise(x + y * 0.14, z, 41, 27) + 0.25) * 1.6))
    vegetation = saturate(
        (patch + 0.76 * crest + 0.74 * damp + 0.14 * ease((top_sample + 1) / 3) - 0.28) * 2.15
    )
    return np.column_stack((np.uint8(saturate(rgb) * 255 + 0.5), np.uint8(vegetation * 255 + 0.5)))


def reduced(v, tri, ratio, attributes, error, locks=None):
    indices = np.ascontiguousarray(tri.ravel(), dtype=np.uint32)
    out = np.empty_like(indices)
    weights = np.array([0.075, 0.075, 0.075, 0.18, 0.12], dtype="f4")
    count = mo.simplify_with_attributes(
        out,
        indices,
        np.ascontiguousarray(v),
        attributes,
        weights,
        target_index_count=max(12, round(len(indices) * ratio / 3) * 3),
        target_error=error,
        vertex_lock=locks,
        options=1,
    )
    used, index = np.unique(out[:count], return_inverse=True)
    return used, index.astype("<i4")


# Disjoint outer leaves are built into the same opaque draw as the stone.
# The skirts of each plant intersect the rock; a few tapering lobes break its silhouette.
def hanging_gardens(v, n, c, seed):
    rng = np.random.default_rng(seed)
    keep = (n[:, 1] > -0.12) & (n[:, 1] < 0.78) & (c[:, 3] > 162) & (v[:, 1] > 78)
    keep &= ~((np.linalg.norm(v[:, [0, 2]] - [-28.7, 852], axis=1) < 29) & (abs(v[:, 1] - 157) < 12))
    ids = np.flatnonzero(keep)
    grid = np.floor(v[ids] / [22, 18, 22]).astype("i4")
    _, labels = np.unique(grid, axis=0, return_inverse=True)
    clumps = []
    order = np.argsort(labels)
    groups = np.split(ids[order], np.cumsum(np.bincount(labels))[:-1])
    for candidates in groups:
        if rng.random() > 0.24:
            continue
        choice = rng.choice(candidates, size=min(6, len(candidates)), replace=False)
        index = choice[np.argmax(c[choice, 3].astype(float) + 22 * n[choice, 1])]
        p = v[index].copy()
        out = n[index].copy()
        out[1] = 0
        out /= max(0.0001, np.linalg.norm(out))
        side = np.array([out[2], 0, -out[0]])
        size = rng.uniform(1.5, 3.6)
        clumps.append(
            (
                p,
                out,
                side,
                size,
                rng.uniform(0, 6.28),
                rng.random(),
                min(1.0, 0.14 + c[index, 0] / 255.0 * 1.03),
            )
        )
    return clumps


def leafy_mesh(clumps, level):
    points = []
    normals = []
    colors = []
    faces = []
    sun = np.array([-0.81, 0.50, -0.30])
    for p, out, side, size, phase, variant, light_at_root in clumps:
        for lobe in range(3 if level == 0 else 2):
            lateral = (0, 0.45, -0.37)[lobe] * (1 if variant > 0.5 else -1)
            radius = size * (1, 0.61, 0.43)[lobe]
            pos = (
                p + side * size * lateral + np.array([0, -size * (0, 0.77, 1.27)[lobe], 0]) - 0.36 * out
            )
            segments = (9, 7, 5)[level]
            # Outer hem, full middle, narrower tuft at the top.
            start = len(points)
            for ring, (spread, height) in enumerate(((0.80, -0.80), (1, 0.04), (0.65, 0.68))):
                for j in range(segments):
                    a = 2 * np.pi * j / segments
                    ripple = 1 + 0.12 * np.sin(3 * a + phase) + 0.09 * np.cos(5 * a - phase)
                    lift = 0.13 * np.sin(2 * a - phase) + 0.10 * np.sin(5 * a + phase + ring * 0.5)
                    droop = 0.44 * (0.5 + 0.5 * np.cos(a - phase)) ** 6 if ring == 0 else 0.0
                    w = np.cos(a) * spread * ripple
                    d = np.sin(a) * spread * ripple
                    points.append(
                        pos
                        + radius
                        * (
                            side * w * (0.8 + 0.32 * variant)
                            + out * (0.22 + 0.33 * d)
                            + [0, (height + lift - droop) * (1.04 + 0.45 * variant), 0]
                        )
                    )
                    normal = side * w + out * (0.65 * d) + [0, height + 0.30, 0]
                    normal /= np.linalg.norm(normal)
                    normals.append(normal)
                    light = light_at_root * (
                        0.66
                        + 0.23 * (height + 1) / 1.7
                        + 0.16 * max(0, np.dot(normal, sun))
                        + 0.055 * np.cos(3 * a + phase)
                    )
                    colors.append(
                        [
                            min(255, int(246 * light)),
                            min(255, int(252 * light)),
                            min(255, int((215 + 10 * variant) * light)),
                            255,
                        ]
                    )
            for ring in (0, 1):
                for j in range(segments):
                    a = start + ring * segments + j
                    b = start + ring * segments + (j + 1) % segments
                    faces.extend(((a, a + segments, b), (b, a + segments, b + segments)))
            for top in (False, True):
                ring = start + (2 * segments if top else 0)
                mid = len(points)
                points.append(
                    pos
                    + radius * (out * 0.22 + [0, (0.80 if top else -0.82) * (1.04 + 0.45 * variant), 0])
                )
                normals.append([0, 1 if top else -1, 0])
                colors.append(
                    [int(x * light_at_root) for x in ((228, 233, 204) if top else (148, 156, 135))]
                    + [255]
                )
                for j in range(segments):
                    a = ring + j
                    b = ring + (j + 1) % segments
                    faces.append((a, mid, b) if top else (a, b, mid))
    if not points:
        return None
    v = np.asarray(points, "f4")
    n = np.asarray(normals, "f4")
    c = np.asarray(colors, "u1")
    tri = np.asarray(faces, "i4")
    # Match Unity's mesh winding to the outward normals even on irregular low lobes.
    dots = (
        np.cross(v[tri[:, 1]] - v[tri[:, 0]], v[tri[:, 2]] - v[tri[:, 0]]) * n[tri].mean(axis=1)
    ).sum(axis=1)
    tri[dots < 0] = tri[dots < 0][:, [0, 2, 1]]
    return v, n, c, tri


def planted_heights(vertices, indices, plants):
    """Project each root onto upward-facing triangles of this exact visual LOD."""
    heights = np.full(len(plants), np.nan)
    if not plants:
        return heights
    a, b, c = vertices[indices.reshape(-1, 3)].transpose(1, 0, 2)
    e, f = b - a, c - a
    den = e[:, 0] * f[:, 2] - e[:, 2] * f[:, 0]
    upward = den < -1e-6
    for i, (root, _, _, _) in enumerate(plants):
        x, z = root[0] - a[:, 0], root[2] - a[:, 2]
        with np.errstate(divide="ignore", invalid="ignore"):
            u = (x * f[:, 2] - z * f[:, 0]) / den
            v = (z * e[:, 0] - x * e[:, 2]) / den
            hit = a[:, 1] + u * e[:, 1] + v * f[:, 1]
            on_crest = upward & (u >= 0) & (v >= 0) & (u + v <= 1) & (abs(hit - root[1]) <= 2)
        if on_crest.any():
            heights[i] = hit[on_crest].max()
    return heights


def crown_heightfield(field):
    """Upper zero crossing of each column of the original, watertight stone."""
    filled = field >= 0
    cut = filled.shape[-1] - 1 - np.argmax(filled[:, :, ::-1], axis=2)
    low = np.take_along_axis(field, cut[..., None], axis=2)[:, :, 0]
    high = np.take_along_axis(field, np.minimum(cut + 1, filled.shape[-1] - 1)[..., None], axis=2)[:, :, 0]
    with np.errstate(divide="ignore", invalid="ignore"):
        top = cut + np.divide(low, low - high, out=np.zeros_like(low), where=low != high)
    return extended(top, filled.any(axis=2), 0)


def climb_visible_triangles(vertices, triangles, rim, roof):
    """Keep the player-facing wall and a cap behind the skyline. The outboard
    batter and underside are only needed by the closed collision mesh."""
    points = vertices[triangles]
    centres = points.mean(axis=1)
    x, y, z = centres.T
    xs, lip, crest = rim
    behind = np.interp(x, xs, lip) - z
    below = np.interp(x, xs, crest) - y
    # The standing buttress beyond the last bend is visible across the valley.
    # Follow its diagonal junction with the planted terrace.
    end = -17 - 0.52 * np.maximum(0, behind - 8)
    terrace = (x > -250) & (x < end) & (behind > 2) & (behind < 73) & (below > -3.0)
    face = np.cross(points[:, 1] - points[:, 0], points[:, 2] - points[:, 0])
    # The slightly rolling sky-facing shelf supports the tree line even when
    # viewed downhill. Preserve a short return at each end of the inward face.
    surface, corner = roof
    altitude = corner[1] + STEP * ndi.map_coordinates(surface,
        [(x - corner[0]) / STEP, (z - corner[2]) / STEP], order=1, mode="nearest")
    # The downhill side of the shelf slopes towards the sky as well. A test
    # against the surface normal alone would keep that entire unseen slope.
    crown = (behind < 7.0) | ((behind < 12) & (below < 3.2))
    cap = crown & (y > altitude - 2.2) & (face[:, 1] > 0.10 * np.linalg.norm(face, axis=1))
    lip_return = (behind < 12) & (below < 2.0 + .34 * behind) & (face[:, 1] > 0)
    return ~terrace | (behind < 4.2) | lip_return | cap


def fit_entrance_to_road(points, normals=None):
    """Run the toe of the terrace under the dirt where the river turns across it."""
    x, y, z = points.T
    local = (x > -258) & (x < -225) & (z > 698) & (z < 744) & (y > 49)
    if not np.any(local):
        return
    x, y, z = points[local].T

    def drop(x, y, z):
        along = ease((x + 258) / 8) * ease((-225 - x) / 18)
        across = ease((z - 698) / 13) * ease((744 - z) / 12)
        return 8.5 * along * across * ease((y - 49) / 24)

    depth = drop(x, y, z)
    points[local, 1] -= depth
    if normals is not None:
        # Inverse-transpose of the local vertical deformation. All LODs use
        # the same field, including the shared vertices at a tile boundary.
        step = .125
        dx = (drop(x + step, y, z) - drop(x - step, y, z)) / (2 * step)
        dy = (drop(x, y + step, z) - drop(x, y - step, z)) / (2 * step)
        dz = (drop(x, y, z + step) - drop(x, y, z - step)) / (2 * step)
        n = normals[local].copy()
        n[:, 0] = (1 - dy) * n[:, 0] + dx * n[:, 1]
        n[:, 2] = (1 - dy) * n[:, 2] + dz * n[:, 1]
        normals[local] = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-8)


def write_mesh(
    stream,
    v,
    n,
    c,
    tri,
    ratio,
    origin,
    attributes,
    error,
    locks,
    gardens,
    plants,
    level,
    layers=None,
    collision=False,
    rim=None,
    roof=None,
):
    used, index = reduced(v, tri, ratio, attributes, error, locks)
    positions, normals, colors = v[used], n[used], c[used]
    if rim is not None:
        if collision:
            solid_vertices, solid_indices = positions, index
        rock = index.reshape(-1, 3)
        visible = rock[climb_visible_triangles(positions, rock, rim, roof)]
        referenced, index = np.unique(visible.ravel(), return_inverse=True)
        index = index.astype("<i4")
        positions, normals, colors = positions[referenced], normals[referenced], colors[referenced]
    rock_index_count = len(index)
    root_heights = planted_heights(positions, index, plants) if level < 2 else None
    canopy = leafy_mesh(gardens, level)
    if canopy is not None:
        pv, pn, pc, pt = canopy
        index = np.concatenate((index, pt.ravel() + len(positions))).astype("<i4")
        positions = np.concatenate((positions, pv))
        normals = np.concatenate((normals, pn))
        colors = np.concatenate((colors, pc))
    # Fit the finished meshes so this local road cut cannot redistribute the
    # simplification budget or reseed plants on the rest of the escarpment.
    if rim is not None:
        fit_entrance_to_road(positions, normals)
        if collision:
            fit_entrance_to_road(solid_vertices)
    if index.min() < 0 or index.max() >= len(positions):
        raise ValueError(f"Invalid escarpment indices at {origin}, LOD {level}")
    stream.write(struct.pack("<III", len(positions), len(index), rock_index_count))
    stream.write(np.ascontiguousarray(positions - origin, dtype="<f4").tobytes())
    stream.write(np.ascontiguousarray(normals, dtype="<f4").tobytes())
    stream.write(np.ascontiguousarray(colors, dtype="uint8").tobytes())
    stream.write(index.tobytes())
    if collision and rim is not None:
        stream.write(struct.pack("<II", len(solid_vertices), len(solid_indices)))
        stream.write(np.ascontiguousarray(solid_vertices - origin, dtype="<f4").tobytes())
        stream.write(np.ascontiguousarray(solid_indices, dtype="<i4").tobytes())
    elif collision:
        special = np.array([], dtype="<i4")
        if layers is not None:
            tree, flag = layers
            midpoints = positions[index[:rock_index_count].reshape(-1, 3)].mean(axis=1)
            _, nearest = tree.query(midpoints)
            special = np.flatnonzero(flag[nearest]).astype("<i4")
        stream.write(struct.pack("<I", len(special)))
        stream.write(special.tobytes())
    return len(positions), root_heights


def build(name, sources, road, layers):
    vol, origin, rim = make_field(sources, road, name)
    roof = (crown_heightfield(vol), origin) if rim is not None else None
    lattice, tri, n, _ = marching_cubes(vol, 0, spacing=(STEP,) * 3, allow_degenerate=False)
    v = np.ascontiguousarray(lattice[:, [0, 2, 1]] + origin, dtype="f4")
    n = np.ascontiguousarray(n[:, [0, 2, 1]], dtype="f4")
    # Marching cubes uses a Z-up array convention. Set winding from the actual gradient.
    e = v[tri[:, 1]] - v[tri[:, 0]]
    f = v[tri[:, 2]] - v[tri[:, 0]]
    if np.sum(np.cross(e, f) * n[tri[:, 0]]) < 0:
        tri = tri[:, [0, 2, 1]]
    # Exact binary grid positions let sector boundaries round-trip through local
    # float coordinates without tiny seams, even a kilometre from world origin.
    v = np.round(v * 1024) / 1024
    v, first, inverse = np.unique(v, axis=0, return_index=True, return_inverse=True)
    n = n[first]
    tri = inverse[tri]
    tri = tri[(tri[:, 0] != tri[:, 1]) & (tri[:, 1] != tri[:, 2]) & (tri[:, 2] != tri[:, 0])]
    c = illumination(v, n, vol, origin)
    # Reduce broad, continuous vegetation masks to streaks, retaining lush crowns.
    c[:, 3] = np.uint8(np.minimum(255, c[:, 3] * 0.76 + 26 * ease((n[:, 1] - 0.38) / 0.44)))
    fringe = []
    if rim is not None:
        x, y, z = v.T
        xs, lip, crest = rim
        edge = z - np.interp(x, xs, lip)
        depth = np.interp(x, xs, crest) - y
        pockets = ease((noise(x, z, 9, 48) + 0.64 * noise(x, z, 21, 35) + 0.8) / 1.35)
        band = ease((edge + 12) / 5) * ease((3.4 - edge) / 3)
        spill = ease((1.8 + 6.4 * pockets - depth) / 2.5)
        ends = ease((x + 232) / 12) * ease((-21 - x) / 11)
        c[:, 3] = np.maximum(c[:, 3], np.uint8(239 * band * spill * ends * (0.45 + 0.55 * pockets)))
        fringe = rim_plantings(rim, vol, origin)
    gardens = hanging_gardens(v, n, c, 1203 + SECTORS.index(name))
    if name == "Lower ascent":
        # The bent palm and its understory already occupy this close-up seam.
        gardens = [g for g in gardens if not (-277 < g[0][0] < -229 and 785 < g[0][2] < 836)]
    elif rim is not None:
        # The road terrace has individually rooted fronds near the player and
        # a baked creeper cover at distance. Keep the bulky canyon shrubs on
        # the taller formations behind it. Include the buried toe at the first
        # bend: the hanging clumps extend several metres above their rock roots.
        xs, lip, _ = rim
        gardens = [g for g in gardens if not (
            -256 < g[0][0] < -21 and g[0][2] < np.interp(g[0][0], xs, lip) + 3.5
        )]
    # Simplify the continuous envelope once before cutting it into culling
    # tiles. Every shared boundary is retained in all subsequent LODs.
    attrs = np.ascontiguousarray(np.column_stack((n, c[:, 0] / 255.0, c[:, 3] / 255.0)), dtype="f4")
    keep, base = reduced(v, tri, 0.33, attrs, 0.008)
    v, n, c, attrs = v[keep], n[keep], c[keep], attrs[keep]
    tri = base.reshape(-1, 3)
    skyline = rim_silhouette(v, rim)
    # Break exact collinearity introduced by snapping very thin marching-cubes facets.
    cross = np.cross(v[tri[:, 1]] - v[tri[:, 0]], v[tri[:, 2]] - v[tri[:, 0]])
    for a, b, d in tri[np.linalg.norm(cross, axis=1) < 1e-6]:
        shift = np.cross(n[b], v[d] - v[a])
        v[b] += np.round(4 * shift / max(np.linalg.norm(shift), 1e-8)) / 1024

    # The two long banks are crescent-shaped. Cut across the bank rather than
    # splitting its shoulders into small square renderers that cost an extra draw.
    def section(p):
        if name in SECTORS[:2]:
            distance = p[..., 0] - 0.68 * (p[..., 2] - 960)
            return np.stack((np.floor(distance / 105), np.zeros_like(distance)), axis=-1).astype("i4")
        return np.floor(p[..., [0, 2]] / TILE).astype("i4")

    tile = section(v[tri].mean(axis=1))
    keys = np.unique(tile, axis=0)
    chunks = []
    membership = np.zeros(len(v), np.uint8)
    for i, j in keys:
        sub = tri[(tile[:, 0] == i) & (tile[:, 1] == j)]
        used, ids = np.unique(sub, return_inverse=True)
        membership[used] += 1
        chunks.append((i, j, used, ids.reshape(-1, 3)))
    dest = DEST / (name + ".escarpment")
    total = np.zeros(3, int)
    with dest.with_suffix(".writing").open("wb") as file:
        file.write(struct.pack("<II", 5 if rim is not None else 3, len(chunks)))
        for i, j, used, faces in chunks:
            verts, normals, colors = v[used], n[used], c[used]
            locks = (membership[used] > 1).astype("u1")
            near_edge = locks[faces].any(axis=1)
            locks[faces[near_edge].ravel()] = 1
            locks[skyline[used]] = 1
            local = [g for g in gardens if tuple(section(g[0])) == (i, j)]
            patch = [p for p in fringe if tuple(section(p[0])) == (i, j)]
            centre = np.round((verts.min(0) + verts.max(0)) * 0.5)
            file.write(struct.pack("<ii3f", i, j, *centre))
            heights = []
            for k, (ratio, error) in enumerate(((0.46, 0.010), (0.13, 0.023), (0.041, 0.045))):
                count, planted = write_mesh(
                    file,
                    verts,
                    normals,
                    colors,
                    faces,
                    ratio,
                    centre,
                    attrs[used],
                    error,
                    locks,
                    local,
                    patch,
                    k,
                    layers,
                    k == 1,
                    rim,
                    roof,
                )
                total[k] += count
                heights.append(planted)
            if rim is not None:
                # Use one stable root through both visible tiers. Omit edge
                # cases where a coarse rock facet would leave the plant floating.
                anchored = np.flatnonzero(np.abs(heights[0] - heights[1]) < 0.85)
                file.write(struct.pack("<I", len(anchored)))
                for k in anchored:
                    pos, yaw, size, kind = patch[k]
                    pos[1] = min(heights[0][k], heights[1][k]) - 0.13
                    file.write(struct.pack("<5fi", *(pos - centre), yaw, size, kind))
    dest.with_suffix(".writing").replace(dest)
    print(name, len(chunks), "chunks; LOD vertices:", *total, flush=True)


if __name__ == "__main__":
    data = np.load(HERE / "Canyon guide.npz")
    road = (data["roadVertices"], data["roadFaces"])
    DEST.mkdir(parents=True, exist_ok=True)
    for sector, name in enumerate(SECTORS):
        sources = [
            (data[f"v{i}"], data[f"t{i}"], tier)
            for i, (g, tier) in enumerate(data["tiers"])
            if g == sector
        ]
        layers = None
        if sector == 1:
            points = []
            flags = []
            for i, (g, tier) in enumerate(data["tiers"]):
                if g != sector:
                    continue
                v, t = data[f"v{i}"], data[f"t{i}"]
                samples = np.concatenate(
                    (
                        v,
                        v[t].mean(axis=1),
                        (v[t[:, 0]] + v[t[:, 1]]) * 0.5,
                        (v[t[:, 2]] + v[t[:, 1]]) * 0.5,
                        (v[t[:, 0]] + v[t[:, 2]]) * 0.5,
                    )
                )
                points.append(samples)
                flags.append(np.full(len(samples), data["special"][i]))
            layers = (cKDTree(np.concatenate(points)), np.concatenate(flags))
        build(name, sources, road, layers)
