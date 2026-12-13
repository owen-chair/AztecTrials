"""Coachbuilt nose, wheel housings and recovery bumper. Dimensions use chassis X, up, forward."""

import math
from math import pi, sin, cos
from geometry import V, avg
from cowl_cheek import OPENING, cheek_face, cowl_cheek, cowl_wing_row, wing_side_x


def strip(p, a, b, mat, normal, smooth=False):
    """Bridge matching open contours with a visible bevel or return."""
    for i in range(len(a) - 1):
        p.face((a[i], a[i + 1], b[i + 1], b[i]), mat, normal, smooth)


def loop_band(p, outer, inner, mat, normal):
    strip(p, list(outer) + [outer[0]], list(inner) + [inner[0]], mat, normal)


def reveal(p, a, b, mat, front, cavity):
    """Wind each reveal toward its aperture, or away from an exterior bead."""
    normal = V(front).normalized()
    center = (avg(a) + avg(b)) * 0.5
    for i in range(len(a)):
        j = (i + 1) % len(a)
        quad = [a[i], a[j], b[j], b[i]]
        ray = avg(quad) - center
        radial = ray - normal * normal.dot(ray)
        p.face(quad, mat, -radial if cavity else radial)


def mix_row(z, sections):
    for lo, hi in zip(sections, sections[1:]):
        if z <= hi[0]:
            t = max(0, (z - lo[0]) / (hi[0] - lo[0]))
            return tuple(a + (b - a) * t for a, b in zip(lo[1:], hi[1:]))
    return sections[-1][1:]


# Station profiles in chassis metres, measured from each axle. From outside to inside:
# painted mounting flange, outboard armour crease, rolled opening and the closing body seam.
# Axle-relative sections of the front flare, from the sill to the bumper.
# The upper mounting edge, crease and hem use the rear plate's side profile.
# At the two ends the same folds meet the cab step and the lamp apron.
FRONT_ARCH = [
    (
        (1.2360, 0.8555, -0.8435),
        (1.3030, 0.8693, -0.7254),
        (1.2830, 0.8609, -0.6619),
        (1.1790, 0.8552, -0.8548),
    ),
    (
        (1.2295, 0.9571, -0.8087),
        (1.3174, 0.9562, -0.6920),
        (1.2987, 0.9410, -0.6333),
        (1.1861, 0.9681, -0.8137),
    ),
    (
        (1.2133, 1.2111, -0.7216),
        (1.3534, 1.1734, -0.6086),
        (1.3378, 1.1413, -0.5618),
        (1.1600, 1.2221, -0.7266),
    ),
    (
        (1.2000, 1.4200, -0.6500),
        (1.3830, 1.3520, -0.5400),
        (1.3700, 1.3060, -0.5030),
        (1.1385, 1.4310, -0.6550),
    ),
    (
        (1.2020, 1.5420, -0.5150),
        (1.3990, 1.4500, -0.3630),
        (1.3830, 1.3830, -0.3490),
        (1.1469, 1.5530, -0.5200),
    ),
    (
        (1.2040, 1.5677, -0.4803),
        (1.4060, 1.4623, -0.3291),
        (1.3920, 1.3985, -0.3049),
        (1.1501, 1.5787, -0.4853),
    ),
    (
        (1.2040, 1.5757, -0.4478),
        (1.4060, 1.4675, -0.2863),
        (1.3940, 1.4102, -0.2702),
        (1.1582, 1.5867, -0.4428),
    ),
    (
        (1.2070, 1.5743, 0.4049),
        (1.4120, 1.4635, 0.4952),
        (1.3940, 1.4054, 0.4160),
        (1.2057, 1.5853, 0.4099),
    ),
    (
        (1.2070, 1.5594, 0.4497),
        (1.4040, 1.4570, 0.5032),
        (1.3860, 1.3992, 0.4341),
        (1.2093, 1.5704, 0.4547),
    ),
    (
        (1.2020, 1.5100, 0.5150),
        (1.3950, 1.4270, 0.5440),
        (1.3740, 1.3570, 0.5310),
        (1.1620, 1.5210, 0.5200),
    ),
    (
        (1.1710, 1.4060, 0.6130),
        (1.3140, 1.3540, 0.6300),
        (1.2910, 1.3160, 0.6080),
        (1.1310, 1.4170, 0.6180),
    ),
    (
        (1.1190, 1.3000, 0.6840),
        (1.2160, 1.2570, 0.6940),
        (1.1850, 1.2070, 0.6530),
        (1.0870, 1.3010, 0.6910),
    ),
]

# The liner attaches inboard of the visible plate. These are the existing
# steering and coilover clearances; the straight outer hem folds up to them.
FRONT_THROAT = [
    (1.2360, 0.8609, -0.6619),
    (1.2540, 1.0080, -0.6360),
    (1.2980, 1.2622, -0.5140),
    (1.3090, 1.3940, -0.4340),
    (1.3400, 1.5400, -0.3460),
    (1.3500, 1.5567, -0.3220),
    (1.0790, 1.5567, -0.2702),
    (1.0920, 1.5510,  0.3800),
    (1.0880, 1.5230,  0.4080),
    (1.0700, 1.3910,  0.4600),
    (1.0490, 1.3050,  0.5070),
    (1.0400, 1.2070,  0.5750),
]


REAR_ARCH = [
    (
        (1.1730, 0.8690, -0.7573),
        (1.2810, 0.8852, -0.6673),
        (1.2880, 0.8905, -0.6353),
        (1.1170, 0.8800, -0.7573),
    ),
    (
        (1.1640, 0.9288, -0.8541),
        (1.3100, 0.9175, -0.6806),
        (1.3060, 0.9045, -0.6473),
        (1.1080, 0.9398, -0.8541),
    ),
    (
        (1.1660, 1.0283, -0.8638),
        (1.3500, 1.0553, -0.6192),
        (1.3510, 1.0577, -0.5868),
        (1.1100, 1.0393, -0.8638),
    ),
    (
        (1.1650, 1.0938, -0.8499),
        (1.3700, 1.1220, -0.5682),
        (1.3640, 1.1153, -0.5304),
        (1.1090, 1.1048, -0.8499),
    ),
    (
        (1.1530, 1.4373, -0.6461),
        (1.3850, 1.4476, -0.3543),
        (1.3690, 1.3588, -0.3544),
        (1.0970, 1.4483, -0.6461),
    ),
    (
        (1.1510, 1.5677, -0.4803),
        (1.3900, 1.4623, -0.3291),
        (1.3760, 1.3985, -0.3049),
        (1.0950, 1.5787, -0.4803),
    ),
    (
        (1.1510, 1.5757, -0.4478),
        (1.3900, 1.4675, -0.2863),
        (1.3780, 1.4102, -0.2702),
        (1.0950, 1.5867, -0.4478),
    ),
    (
        (1.1540, 1.5743, 0.4049),
        (1.3960, 1.4635, 0.4952),
        (1.3780, 1.4054, 0.4160),
        (1.0980, 1.5853, 0.4049),
    ),
    (
        (1.1540, 1.5594, 0.4497),
        (1.3880, 1.4570, 0.5032),
        (1.3700, 1.3992, 0.4341),
        (1.0980, 1.5704, 0.4497),
    ),
    (
        (1.1500, 1.5138, 0.5092),
        (1.3800, 1.4326, 0.5134),
        (1.3600, 1.3723, 0.4644),
        (1.0940, 1.5248, 0.5092),
    ),
    (
        (1.1440, 1.3643, 0.5972),
        (1.3500, 1.3115, 0.5686),
        (1.3400, 1.2837, 0.5121),
        (1.0880, 1.3753, 0.5972),
    ),
    (
        (1.1160, 0.9241, 0.8369),
        (1.3090, 0.9725, 0.7433),
        (1.2800, 0.9722, 0.6689),
        (1.0600, 0.9351, 0.8369),
    ),
]


def arch_rows(z0, level, side, rear):
    stations = REAR_ARCH if rear else FRONT_ARCH
    rows = []
    for i, (outer, crease, opening, wall) in enumerate(stations):

        def point(p):
            return V((side * p[0], p[1], z0 + p[2]))

        mount, crown, aperture, body = map(point, (outer, crease, opening, wall))
        # A three-dimensional mitre joins the top cap to the forward slant.
        # The exposed belt changes direction at its crown, then returns into the well.
        throat = aperture - V((side * 0.047, 0, 0)) if rear else point(FRONT_THROAT[i])
        if not rear and 0 < i < len(stations) - 1:
            # The tall liner turns behind the mounting flange. Carrying that
            # height to the outboard face would cut through the sloping plate.
            throat.x = side * min(abs(throat.x), abs(body.x) - 0.075)
        radius = min(1.0, max(0.0, (0.40 - abs(opening[2])) / 0.19))
        liner_x = 0.952 if rear else 0.682 - 0.147 * radius * radius * (3 - 2 * radius)
        inner = V((side * liner_x, aperture.y, aperture.z))
        radial = V((0, aperture.y - 0.49, opening[2])).normalized()
        # The vault rises behind the lips. Its lower edge clears the spring towers.
        inner += radial * (0.046 if rear else 0.086)
        vault = throat.lerp(inner, 0.47) + radial * 0.067
        flange = mount.lerp(body, min(0.27, 0.011 / max(0.001, (body - mount).length)))
        crown_end = crown.lerp(
            mount, min(0.18, 0.010 / max(0.001, (crown - mount).length))
        )
        lip = aperture.lerp(throat, 0.21 if rear else 0.065) - radial * 0.004
        rows.append(
            [inner, vault, throat, lip, aperture, crown, crown_end, mount, flange, body]
        )

    if rear:
        # A shallow stamped pocket behind the rear coilover brings the crown
        # into the bedside, while the visible outside flare retains its contour.
        # Split only the one long crown run, following its existing straight cut.
        reshaped = []
        cuts = (-0.235, -0.162, 0.133, 0.218, 0.295)
        for row in rows:
            if reshaped:
                prev = reshaped[-1]
                dz = row[4].z - prev[4].z
                for cut in cuts:
                    z = z0 + cut
                    if prev[4].z < z < row[4].z and dz > 0.02:
                        t = (z - prev[4].z) / dz
                        reshaped.append([a.lerp(b, t) for a, b in zip(prev, row)])
            reshaped.append(row)
        rows = reshaped
        for row in rows:
            u = abs(row[4].z - z0)
            blend = max(0.0, min(1.0, (0.292 - u) / 0.130))
            blend *= blend * (3.0 - 2.0 * blend)
            row[0].x -= side * 0.161 * blend
            row[1].x -= side * 0.076 * blend

    else:
        # Add the axle section to the liner and flare together. Interpolating
        # all rails preserves the planes on the outside and the vault at the strut.
        for i, (a, b) in enumerate(zip(rows, rows[1:])):
            if a[2].z < z0 < b[2].z:
                t = (z0 - a[2].z) / (b[2].z - a[2].z)
                rows.insert(i + 1, [v.lerp(w, t) for v, w in zip(a, b)])
                break

    # Short tangency fillets only at changes in plan. Long physical folds stay planar.
    if level == 2:
        return rows
    profile = [rows[0]]
    for i in range(1, len(rows) - 1):
        curr = rows[i]
        clips = []
        for neighbor in (rows[i - 1], rows[i + 1]):
            amount = min(0.18, 0.012 / max(0.001, (neighbor[7] - curr[7]).length))
            clips.append([a.lerp(b, amount) for a, b in zip(curr, neighbor)])
        first, last = clips
        profile.append(first)
        if level == 0:
            profile.append(
                [
                    a.lerp(b, 0.5).lerp(b.lerp(c, 0.5), 0.5)
                    for a, b, c in zip(first, curr, last)
                ]
            )
        profile.append(last)
    profile.append(rows[-1])
    return profile


def rear_shield(p, l, s, z0, rows):
    # A pressed splash shield follows the top of the wheel well. The window
    # below it exposes the links through their stroke. At the two ends, the
    # shield extends back down to the chassis and turns into a stiffening lip.
    upper = [r[0] for r in rows]
    steps = [-0.58, -0.49, -0.40, -0.32, -0.20, 0, 0.20, 0.32, 0.40, 0.49, 0.58]
    if l == 1:
        steps = (-0.49, -0.30, 0, 0.30, 0.49)
    elif l == 2:
        steps = (-0.32, 0.32)
    zs = sorted({v.z for v in upper} | {z0 + u for u in steps})
    edge = []
    for z in zs:
        xx, yy = mix_row(z, sorted((v.z, v.x, v.y) for v in upper))
        t = max(0, min(1, (0.60 - abs(z - z0)) / 0.35))
        bottom = min(yy - 0.069, 0.564 + 0.543 * t * t * (3 - 2 * t))
        # The aft splash panel folds up onto the cargo-floor return. The
        # departure corner clears the raised outer bumper and the shield stays
        # connected to the deck alongside the rear axle through all three LODs.
        if z < z0:
            rear_rise = min(1.0, max(0.0, (z0 - z - 0.29) / 0.24))
            bottom = min(yy - 0.048, max(bottom, 0.602 + 0.225 * rear_rise))
        # Tuck the centre of the shield above the shock shoulder, with a
        # radiused transition at either side of the opening. The closed bed
        # pressing behind the spring forms the back of this service pocket.
        cut = max(0.0, min(1.0, (0.320 - abs(z - z0)) / 0.125))
        bottom += (yy - 0.029 - bottom) * cut * cut * (3.0 - 2.0 * cut)
        edge.append(
            [
                V((xx, yy, z)),
                V((xx - 0.012 * s, bottom + 0.012, z)),
                V((xx - 0.021 * s, bottom, z)),
                V((xx - 0.044 * s, bottom + 0.004, z)),
            ]
        )
    for a, b in zip(edge, edge[1:]):
        folds = (range(4), (0, 1, 3), (0, 1))[l]
        for k, j in zip(folds, folds[1:]):
            p.face(
                [a[k], b[k], b[j], a[j]],
                "liner" if k == 0 else "graphite",
                (s, 0, 0) if k == 0 else (s * 0.35, -1, 0),
            )
    if l == 0:
        # Embossed beads land above the cut edge on the shield's remaining cheeks.
        for u in [-0.49, -0.40, 0.40, 0.49]:
            row = min(edge, key=lambda r: abs(r[0].z - z0 - u))
            a = row[1].lerp(row[0], 0.19) + V((s * 0.004, 0, 0))
            b = row[1].lerp(row[0], 0.81) + V((s * 0.004, 0, 0))
            p.tube(a, b, 0.007, "graphite", 6)


def well_triangle(p, a, b, c, material, winding, smooth=False):
    # The two sides are mirrored. Use the ordering of the joined contours
    # to keep the entire wheel-facing sheet front-facing through the corner.
    normal = (b - a).cross(c - a) * winding
    # Lay the liner texture around the wheel. Adjacent triangles use the
    # same UV on a common edge, including where the underside turns forward.
    points = (a, b, c)
    uv = [(0.08 + 0.74 * (abs(v.x) - 0.22),
           0.5 + 0.31 * math.atan2(v.z - 1.6655, v.y - 0.488)) for v in points]
    p.face(points, material, normal, smooth, uv)


def stitch_well_edges(p, upper, lower, material, winding):
    """Join two cut edges in order, using every real corner on both edges."""
    def parameters(edge):
        distances = [0.0]
        for a, b in zip(edge, edge[1:]):
            distances.append(distances[-1] + (b - a).length)
        return [d / distances[-1] for d in distances]

    u, v = parameters(upper), parameters(lower)
    i = j = 0
    while i + 1 < len(upper) or j + 1 < len(lower):
        if j + 1 == len(lower) or (i + 1 < len(upper) and u[i + 1] < v[j + 1]):
            well_triangle(p, upper[i], lower[j], upper[i + 1], material, winding)
            i += 1
        else:
            well_triangle(p, upper[i], lower[j], lower[j + 1], material, winding)
            j += 1


def front_tub(p, l, s, z0, rows):
    """Draw the wheel-facing pressing from the flare hem down to the chassis rail."""
    # The lip is already radiused by arch_rows. Reuse its actual vertices, including
    # the short tangent clips, so the vault never exposes a T-junction along the lip.
    opening = [r[2] for r in rows]
    lengths = [0.0]
    for a, b in zip(opening, opening[1:]):
        lengths.append(lengths[-1] + (b - a).length)
    heel = V((s * 1.125, 0.864, 0.849))
    leading = [heel, *opening]
    positions = [-0.08, *(length / lengths[-1] for length in lengths)]
    deck = [
        (0.79, 0.66, 0.775),
        (1.41, 0.66, 0.777),
        (1.83, 0.59, 0.777),
        (2.10, 0.51, 0.797),
        (2.55, 0.35, 0.827),
    ]
    tracks = []
    for rim, t in zip(leading, positions):
        # The inner wall follows the frame. Its fore and aft walls get their
        # own station spacing so they stay ordered where the rim turns back
        # around the lamps. The strut tower and links sit outside this sheet.
        q = (t + 0.08) / 1.16
        wall_z = 0.829 + (2.469 - 0.829) * q
        radial = V((0, rim.y - 0.488, rim.z - z0)).normalized()
        border = rim + radial * 0.005 - V((s * 0.012, 0, 0))
        frame_width, floor = mix_row(wall_z, deck)
        root_x = min(0.496, frame_width - 0.115)
        shroud_x = min(0.542, frame_width - 0.017)
        # Three pressed radii turn the roof into the back wall. The returned
        # bottom edge buries into the boxed chassis, behind the moving links.
        e = max(0.0, min(1.0, 11.5 * q, 11.5 * (1.0 - q)))
        socket = max(0.0, min(1.0, (rim.z - 1.988) / 0.305))
        socket = socket * socket * (3 - 2 * socket)
        # The liner tucks behind the headlight housing. Below the aperture,
        # the pressing turns into the rear face of the bumper beam.
        setback = 0.025 * socket
        guard = V((border.x - s * 0.048, border.y + 0.008 * e, border.z - setback))
        crown = V(
            (
                s * (shroud_x + 0.155),
                rim.y + radial.y * 0.036 * e,
                rim.z * 0.53 + wall_z * 0.47 - 0.79 * setback,
            )
        )
        turn = V(
            (
                s * (shroud_x + 0.043),
                rim.y + 0.011 * e,
                rim.z * 0.17 + wall_z * 0.83 - 0.25 * setback,
            )
        )
        shoulder = V(
            (s * shroud_x, rim.y - min(0.054 * e, (rim.y - floor) * 0.25), wall_z)
        )
        lower = V((s * (root_x + 0.032), floor + 0.037, wall_z))
        seat = V((s * root_x, floor, wall_z))
        tracks.append([rim, border, guard, crown, turn, shoulder, lower, seat])

    cols = ((0, 1, 2, 3, 4, 5, 6, 7), (0, 2, 3, 4, 5, 6, 7), (0, 2, 3, 4, 5, 7))[l]
    for a, b in zip(tracks, tracks[1:]):
        for j, k in zip(cols, cols[1:]):
            well_triangle(p, a[j], b[j], b[k], "liner", s, True)
            well_triangle(p, a[j], b[k], a[k], "liner", s, True)

    # The inner lining and the outer flare both finish on existing bumper
    # edges. These two pressings share the full edge from end[2] to cap[6].
    # The bumper's own end face is visible beneath the joint.
    beam = bumper_sections(s)
    cap = beam[-1]
    end = rows[-1]
    bottom_edge = [ring[6] for ring in reversed(beam[1:])]
    stitch_well_edges(p, [tracks[-1][i] for i in cols], bottom_edge, "liner", s)

    hem = [end[2], end[3], end[4]] if l == 0 else [end[2], end[4]]
    crown = [end[5], end[6], end[7]] if l < 2 else [end[5], end[7]]
    flange = [end[7], end[8], end[9]] if l == 0 else [end[7], end[9]]
    stitch_well_edges(p, hem, [cap[6], cap[5], cap[4], cap[3]], "liner", -s)
    stitch_well_edges(p, end[4:6], [cap[3], cap[2]], "graphite", -s)
    stitch_well_edges(p, crown, [cap[2], cap[1], cap[0]], "rim", -s)
    stitch_well_edges(p, flange, [cap[0], cap[7]], "graphite", -s)

    # The rear of the well turns under the cab toe board at its existing hem.
    aft = rows[0]
    p.face((aft[2], heel, aft[9]), "liner", (s, -0.25, -0.2))
    foot = []
    for j in cols:
        v = tracks[0][j]
        foot.append(V((v.x, min(v.y - 0.014, 0.773 + 0.076 * abs(v.x)),
                       0.801 + 0.039 * abs(v.x))))
    for m, (j, k) in enumerate(zip(cols, cols[1:])):
        p.face((tracks[0][j], tracks[0][k], foot[m + 1], foot[m]), "liner", (0, -0.32, 1))


def wheel_housing(p, l, s, z0, rear):
    rows = arch_rows(z0, l, s, rear)
    # The welded cap, short outboard belt, rolled opening, dark vault and
    # painted body flange are independent surfaces of the same pressing.
    materials = (
        "liner",
        "liner",
        "gasket",
        "graphite",
        "graphite",
        "rim",
        "rim",
        "graphite",
        "paint",
    )
    contours = (range(10), (0, 1, 2, 4, 5, 6, 7, 9), (0, 2, 4, 5, 7, 9))[l]
    if not rear:
        contours = tuple(i for i in contours if i >= 2)
    for a, b in zip(rows, rows[1:]):
        radial = V(
            (0, (a[4].y + b[4].y) * 0.5 - 0.49, (a[4].z + b[4].z) * 0.5 - z0)
        ).normalized()
        for i, j in zip(contours, contours[1:]):
            if not rear and i < 4:
                well_triangle(p, a[i], b[i], b[j], materials[i], -s, i == 2)
                well_triangle(p, a[i], b[j], a[j], materials[i], -s, i == 2)
                continue
            normal = -radial if i < 3 else (s, 0, 0)
            if i >= 5:
                normal = radial + V((s * 0.85, 0, 0))
            p.face((a[i], b[i], b[j], a[j]), materials[i], normal, rear and i in (2, 3, 5))
    ends = [(rows[0], (0, -1, -0.15))]
    if rear:
        ends.append((rows[-1], (0, -1, 0.15)))
    for row, normal in ends:
        # Triangulate the cut face of the folded return at each open end.
        start = 0 if rear else 2
        for i in range(start + 1, len(row) - 1):
            p.face((row[start], row[i], row[i + 1]), "graphite", normal)

    if rear:
        rear_shield(p, l, s, z0, rows)
    else:
        front_tub(p, l, s, z0, rows)
    if l == 0:
        # Flush flanged fasteners follow the local alloy panel normal.
        wanted = (0.12, 0.34, 0.48, 0.64, 0.81, 0.92)
        for k, fraction in enumerate(wanted):
            j = min(len(rows) - 2, round(fraction * (len(rows) - 2)))
            a, b = rows[j : j + 2]
            panel = 6 if k in (1, 2, 3, 5) else 4
            t = 0.67 if k in (2, 5) else 0.45
            point = (
                a[panel].lerp(a[panel + 1], t).lerp(b[panel].lerp(b[panel + 1], t), 0.5)
            )
            norm = (b[panel] - a[panel]).cross(a[panel + 1] - a[panel]).normalized()
            if norm.x * s < 0:
                norm = -norm
            p.tube(
                point - norm * 0.0015,
                point + norm * 0.003,
                0.013,
                "graphite",
                8,
                r2=0.014,
            )
            p.tube(point + norm * 0.003, point + norm * 0.007, 0.008, "steel", 6)
    return rows


# Tooling stations in chassis coordinates: forward, central deck height,
# intake rise, ridge half-width, shoulder width, shoulder height, lower
# hem width, height and seam gauge. The fixed wings meet the lower hem.
# The shallow main draw ends at z=2.607; the last 41 mm is a pressed chamfer.
LID = [
    (0.820, 1.846, 0.000, 0.250, 0.775, 1.834, 0.793, 1.758, 0.775),
    (1.110, 1.846, 0.000, 0.250, 0.775, 1.834, 0.793, 1.758, 0.775),
    (1.370, 1.844, 0.003, 0.265, 0.778, 1.834, 0.796, 1.756, 0.778),
    (1.6655, 1.838, 0.009, 0.261, 0.764, 1.829, 0.785, 1.754, 0.764),
    (1.965, 1.823, 0.019, 0.245, 0.751, 1.815, 0.780, 1.746, 0.755),
    (2.165, 1.811, 0.029, 0.224, 0.724, 1.798, 0.762, 1.730, 0.732),
    (2.350, 1.789, 0.000, 0.210, 0.678, 1.770, 0.728, 1.706, 0.689),
    (2.500, 1.765, 0.000, 0.188, 0.635, 1.747, 0.707, 1.676, 0.653),
    (2.558, 1.754, 0.000, 0.165, 0.601, 1.735, 0.682, 1.656, 0.617),
    (2.607, 1.7436, 0.000, 0.143, 0.553, 1.722, 0.642, 1.628, 0.560),
    (2.648, 1.7136, 0.000, 0.112, 0.485, 1.688, 0.605, 1.586, 0.485),
]


def lid_row(z, side):
    h, rise, r, w, shoulder, foot, bottom, seam_width = mix_row(z, LID)
    # The intake rises from this sheet. At its mouth the deck continues
    # through the recess, falling toward the radiator without a second bulge.
    nose = max(0, min(1, (z - 2.37) / 0.278))
    top = h + rise
    profile = [
        (0, top, 0),
        (r * 0.50, top - 0.001, 0),
        (r - 0.009, top - 0.004, 0),
        (r + 0.012, top - 0.007, 0),
        (r + (w - r) * 0.58, h + (shoulder - h) * 0.57, 0),
        (w - 0.019, shoulder + 0.0025, 0),
        (w - 0.006, shoulder, 0),
        (w, shoulder - 0.006, 0),
        (foot, bottom + 0.007, 0.050),
        (foot - 0.002, bottom, 0.050),
    ]
    # The lower seam uses its original station and width along the length.
    return [
        V(
            (
                side * x,
                y,
                z - nose * nose * (run + 0.003 * x / (seam_width if i >= 8 else w)),
            )
        )
        for i, (x, y, run) in enumerate(profile)
    ]


def bonnet(p, l):
    zrows = (
        (
            1.11,
            1.23,
            1.37,
            1.54,
            1.6655,
            1.82,
            1.965,
            2.165,
            2.35,
            2.50,
            2.558,
            2.607,
            2.648,
        ),
        (1.11, 1.37, 1.6655, 1.965, 2.165, 2.35, 2.50, 2.607, 2.648),
        (1.11, 1.6655, 1.965, 2.165, 2.35, 2.50, 2.607, 2.648),
    )[l]
    for s in (-1, 1):
        top = [lid_row(z, s) for z in zrows]
        idx = (range(10), (0, 2, 3, 5, 6, 7, 8, 9), (0, 2, 5, 6, 7, 9))[l]
        for section, (a, b) in enumerate(zip(top, top[1:])):
            vent_lip = zrows[section] == 2.165
            for i, j in zip(idx, idx[1:]):
                n = (s, 0.16, 0.04) if i >= 7 else (s * 0.16, 1, 0.13)
                if vent_lip and j <= 2:
                    # The centre pressing opens forwards into the lower
                    # bonnet deck. Returns at the sides close the recess.
                    floor_a = a[i] + V((0, -0.029, 0))
                    floor_b = a[j] + V((0, -0.029, 0))
                    hood_a = a[i] + V((0, -0.005, 0.002))
                    hood_b = a[j] + V((0, -0.005, 0.002))
                    p.face((a[i], a[j], hood_b, hood_a), "paint", (0, 0.3, 1))
                    aa = hood_a + V((0, -0.002, -0.026))
                    bb = hood_b + V((0, -0.002, -0.026))
                    fc = floor_a + V((0, 0, -0.026))
                    fd = floor_b + V((0, 0, -0.026))
                    p.face((hood_a, hood_b, bb, aa), "liner", (0, -1, 0))
                    p.face((aa, bb, fd, fc), "grille", (0, 0.1, 1))
                    p.face((fc, fd, floor_b, floor_a), "graphite", (0, 1, 0))
                    p.face((floor_a, floor_b, b[j], b[i]), "paint", (0, 1, 0.1))
                    if j == 2:
                        p.face((hood_b, bb, fd, floor_b), "graphite", (-s, 0, 0))
                        p.face((a[j], floor_b, b[j]), "paint", (-s, 0.1, 0))
                else:
                    # Two deliberately flat tool faces at the shoulder and
                    # leading break; a small adjacent run catches the light.
                    flat = i in (2, 6, 8) or (i < 7 and zrows[section] >= 2.607)
                    p.face((a[i], a[j], b[j], b[i]), "paint", n, not flat)
        # Straight transverse cutoff above the bulkhead. The return remains
        # ahead of the windscreen right down to its lowest visible edge.
        back = [top[0][i] for i in idx]
        fold = [(v.x, v.y - 0.009, v.z - 0.006) for v in back]
        toe = [(v.x, 1.622, v.z + 0.022) for v in back]
        strip(p, back, fold, "paint", (0, 0.4, -1))
        strip(p, fold, toe, "graphite", (0, 0, -1))
        # The fixed scuttle ends on the same under-wing shelf. Its crown
        # stays lower than the lid, and the two outer folds return right down
        # into the fixed cheek so the side view contains no floating lip.
        ledge = []
        for v in back:
            f = abs(v.x) / abs(back[-1].x)
            ledge.append(V((v.x, 1.788 - 0.039 * f**2, 1.115)))
        rear = []
        for v in ledge:
            h = v.y - 0.010
            pane_z = 1.0183 - 0.9562 * (h - 1.800)
            rear.append(V((v.x, h, pane_z + 0.030)))
        strip(p, ledge, rear, "paint", (0, 1, 0))
        seal = [V((v.x, v.y - 0.003, v.z - 0.012)) for v in rear]
        strip(p, rear, seal, "gasket", (0, 1, 0))
        strip(
            p,
            seal,
            [(v.x, v.y - 0.034, v.z + 0.050) for v in seal],
            "liner",
            (0, 0, -1),
        )
        side = [
            rear[-1],
            ledge[-1],
            V((ledge[-1].x, 1.653, ledge[-1].z)),
            V((rear[-1].x, 1.653, rear[-1].z)),
        ]
        p.face(side, "paint", (s, 0, 0))
        # The radiator cap has a straight leading break and one angled
        # return; it terminates on the fixed grille header at a defined seam.
        edge_row = [top[-1][i] for i in idx if i <= 7]
        half_width = LID[-1][4]

        def hem_height(x):
            return 1.660 - 0.003 * (abs(x) / half_width) ** 2

        leading = [V((v.x, v.y - 0.006, v.z + 0.006)) for v in edge_row]
        hem = [V((v.x * 0.995, hem_height(v.x), v.z + 0.012)) for v in edge_row]
        strip(p, edge_row, leading, "paint", (0, 0.82, 0.58))
        strip(p, leading, hem, "paint", (0, 0.13, 1))
        strip(
            p, hem, [(v.x, v.y + 0.002, v.z - 0.038) for v in hem], "gasket", (0, -1, 0)
        )
        side_corner = top[-1]
        p.face(
            (leading[-1], hem[-1], side_corner[9], side_corner[8], side_corner[7]),
            "paint",
            (s * 0.55, 0, 1),
        )
        edge = [row[-1] for row in top]
        strip(
            p,
            edge,
            [(v.x - s * 0.015, v.y - 0.005, v.z) for v in edge],
            "gasket",
            (s * 0.25, -1, 0),
        )


def wing_row(s, z, cursors):
    if z < cursors[0][0]:
        low, x = mix_row(z, [(0.792, 0.936, 1.074), cursors[0]])
    else:
        low, x = mix_row(z, cursors)
    u = max(0, min(1, (z - 1.88) / (cursors[-1][0] - 1.88)))
    # Only the bottom of the sheet tracks the wide arch. Its top turns
    # all the way back into the lamp's outer corner; the arc edge projects
    # forward below that corner, which gives this wing its distinctive wedge.
    t = max(0, min(1, (z - 0.807) / (cursors[-1][0] - 0.807)))
    ref_z = z + (2.648 - cursors[-1][0]) * t * t
    lid = lid_row(ref_z, 1)[-1]
    inner_x = lid.x - 0.012
    crease_x = max(inner_x + 0.1, x - 0.033)
    crease_x += u * u * (1.185 - crease_x)
    edge_z = z + u * u * (2.326 - cursors[-1][0])
    brow = max(
        low + 0.029,
        mix_row(
            z,
            [
                (0.792, 1.494),
                (0.99, 1.475),
                (1.28, 1.609),
                (1.52, 1.70),
                (1.95, 1.703),
                (2.15, 1.695),
                (2.27, 1.681),
                (cursors[-1][0], 1.660),
            ],
        )[0],
    )
    # Along the radiator the shelf spans three separate header supports;
    # the peak above the outer socket never falls into the lamp aperture.
    nrow = [
        V((s * inner_x, lid.y - 0.004, lid.z)),
        V((s * (inner_x + 0.015), lid.y - 0.007, lid.z - 0.002)),
    ]
    outer = V((s * crease_x, brow, edge_z))
    lip = nrow[-1]
    for f in (0.40, 0.94, 1):
        v = lip.lerp(outer, f)
        v.y += 0.012 * math.sin(pi * f)
        nrow.append(v)
    nrow.append(V((s * (crease_x + 0.011 * (1 - u)), brow - 0.007, edge_z - 0.001)))
    nrow.append(V((s * (crease_x + 0.020 * (1 - u)), brow - 0.030, edge_z - 0.002)))
    for f in (0.49, 1):
        nrow.append(nrow[6].lerp(V((s * x, low, z)), f))
    # The outer cheek ends on the socket's vertical rim. Using the same
    # stations on both panels prevents the bezel return from cutting the wing.
    join = u * u * (3 - 2 * u)
    for i, h in ((5, 1.653), (6, 1.630)):
        frac = (h - 1.376) / (1.660 - 1.376)
        rim = outer + V((s * 0.012 * (frac - 1), h - 1.660, 0.007 * (frac - 1)))
        nrow[i] = nrow[i].lerp(rim, join)
    # Follow the two lamp-side bends without dipping below the flare flange.
    shoulder, foot = nrow[6], nrow[8]
    nrow[7] = V((
        shoulder.x + (foot.x - shoulder.x) * (0.49 - 0.385 * join),
        shoulder.y + (foot.y - shoulder.y) * (0.49 + 0.282 * join),
        shoulder.z + (foot.z - shoulder.z) * 0.49 * (1 - join) - 0.006 * join,
    ))
    return cowl_wing_row(nrow, s, z)


def wing_at_scuttle(p, corners, side, normal):
    """End the wing at the windscreen foot and turn its cut edge into the scuttle."""
    # In plan, the cut runs from the fixed bonnet seal to the outboard post.
    # The old rectangular wing extended behind that line into the crash pad.
    def distance(v):
        return v.z - 1.099 + 0.64 * (side * v.x - 0.780)

    kept, cut = [], []
    previous = corners[-1]
    a = distance(previous)
    for current in corners:
        b = distance(current)
        if (a < 0) != (b < 0):
            edge = previous.lerp(current, a / (a - b))
            kept.append(edge)
            cut.append(edge)
        if b >= 0:
            kept.append(current)
        previous, a = current, b
    if len(kept) >= 3:
        p.face(kept, "paint", normal)
    if len(cut) == 2:
        turn = V((0, -0.044, 0.012))
        p.face((cut[0], cut[1], cut[1] + turn, cut[0] + turn),
               "liner", (-side * 0.64, -0.2, -1))


def wings(p, l, s, arch):
    cursors = [(r[-1].z, r[-1].y, abs(r[-1].x)) for r in arch]
    stations = (
        0.792,
        0.823,
        0.862,
        0.95,
        1.08,
        1.096,
        1.099,
        1.102,
        1.105,
        1.20,
        1.37,
        1.6655,
        1.86,
        1.98,
        2.28,
        2.45,
        2.54,
        2.61,
    )
    rows = [
        wing_row(s, z, cursors)
        for z in sorted(
            {v for v in stations if v < cursors[-1][0]} | {q[0] for q in cursors}
        )
    ]
    # Cut the bonnet joint through the shoulder and just down the fixed cheek.
    # It begins at the back edge of the lid and sits ahead of the vent opening.
    for row in rows:
        z = row[8].z
        if 1.0985 < z < 1.1025:
            for i in range(7):
                row[i].y -= 0.0025 if i <= 5 else 0.001
                if i >= 4:
                    row[i].x -= s * 0.0025
    mouth = [V((0, y, z)) for z, y in OPENING]
    aft, fore = min(v.z for v in mouth), max(v.z for v in mouth)
    idx = (range(9), (0, 1, 3, 4, 5, 6, 8), (0, 1, 4, 6, 8))[l]
    def shoulder_joint(row):
        z = row[8].z
        # The bonnet-side return begins at the transverse cowl seam. Its
        # lower fold is let into the skin and dies out into the headlamp brow.
        amount = max(0, min(1, (z - 1.099) / 0.003, (1.86 - z) / 0.13))
        hem = row[7]
        top = hem + (row[6] - hem).normalized() * (0.0025 * amount)
        recess = hem - V((s * 0.0038 * amount, 0, 0))
        bottom = hem + (row[8] - hem).normalized() * (0.0025 * amount)
        return top, recess, bottom

    def lower_return(row):
        # The side sheet stays flat below the mouth before turning into the
        # mounting flange. Its trailing corner folds back into the door jamb.
        lower, upper = row[8], row[7]
        y = max(1.34, lower.y + 0.020)
        t = max(0.1, min(0.65, (y - lower.y) / max(0.001, upper.y - lower.y)))
        point = lower.lerp(upper, t)
        flat = max(0, min(1, (1.37 - lower.z) / 0.15))
        point.x += (s * wing_side_x(point.z, point.y) - point.x) * flat
        return point

    def side_sheet(corners, material, normal):
        if min(v.z for v in corners) <= fore and max(v.z for v in corners) >= aft:
            # The lower flange and the upper crease have different rakes.
            cheek_face(p, (corners[0], corners[1], corners[2]), mouth, material, normal)
            cheek_face(p, (corners[0], corners[2], corners[3]), mouth, material, normal)
        else:
            p.face(corners, material, normal)

    for a, b in zip(rows, rows[1:]):
        short_cowl = a[-1].z < 1.86
        section = tuple(sorted(set(idx) | {7})) if short_cowl or a[-1].z > 1.88 else idx
        in_joint = 1.0985 < a[-1].z < 1.102 and b[-1].z < 1.103
        along_hem = b[-1].z > 1.099 and short_cowl
        if along_hem:
            hem_a, hem_b = shoulder_joint(a), shoulder_joint(b)
            for edge, mat in ((0, "shadow"), (1, "paint")):
                p.face((hem_a[edge], hem_a[edge + 1], hem_b[edge + 1], hem_b[edge]),
                       mat, (s, -0.7 if edge == 0 else 0.7, 0))
        for i, j in zip(section, section[1:]):
            normal = (s * 0.25, 1, 0.12) if i < 5 else (s, 0.20, 0.07)
            corners = (a[i], a[j], b[j], b[i])
            if along_hem and j == 7:
                corners = (a[i], hem_a[0], hem_b[0], b[i])
            elif along_hem and i == 7:
                corners = (hem_a[2], a[j], b[j], hem_b[2])
            material = "gasket" if in_joint and i <= 6 else "paint"
            if i == 7 and a[-1].z < 1.37:
                low_a, low_b = lower_return(a), lower_return(b)
                side_sheet((corners[0], low_a, low_b, corners[3]), material, normal)
                side_sheet((low_a, a[8], b[8], low_b), material, normal)
            elif i >= 6:
                side_sheet(corners, material, normal)
            elif a[-1].z < 1.096 and i < 5:
                wing_at_scuttle(p, corners, s, normal)
            else:
                p.face(corners, material, normal, not short_cowl and i <= 5)
    # Each lamp seats immediately below this shelf. Its upper leading edge
    # sweeps back into the side wing, with an angled rather than round return.
    end = rows[-1]
    top = [end[i] for i in idx if i <= 4]
    landing = [
        (0.557, 1.632, 2.635),
        (0.625, 1.592, 2.598),
        (0.978, 1.651, 2.447),
        (1.185, 1.660, 2.326),
    ]
    hem = []
    for v in top:
        y, z = mix_row(abs(v.x), landing)
        hem.append(V((v.x, y + 0.001, z - 0.009)))
    hem[-1] = top[-1]
    # Turn under-and-aft of the fixed bezel, avoiding a second raised lip
    # crossing the headlight housing. The lower flank falls into the armour.
    strip(p, top, hem, "paint", (s * 0.17, 0.30, 1))
    strip(p, hem, [(v.x, v.y + 0.002, v.z - 0.024) for v in hem], "gasket", (0, -1, 0))
    # The two upper rows already meet the lamp rim. Only the heel below
    # the rim needs a closing triangle between the socket and the flare.
    p.face((end[7], V((s * 1.100, 1.319, 2.417)), end[8]), "paint", (s, -0.2, 0.3))
    # The hinge return follows the actual rear cut of the wing all the way
    # to the foot of the pillar. The door retains its original inner jamb.
    folds = []
    for outer in (rows[0][8], lower_return(rows[0]), rows[0][7], rows[0][6]):
        t = max(0, min(1, (outer.y - 0.936) / 0.668))
        jamb_x = 1.034 + 0.032 * t
        width = abs(outer.x)
        jamb_z = outer.z - 0.003 + 0.22 * (width - jamb_x - 0.020)
        fold = [
            outer,
            V((s * (width - 0.009), outer.y, outer.z - 0.002)),
            V((s * (jamb_x + 0.006), outer.y, jamb_z)),
            V((s * jamb_x, outer.y, jamb_z + 0.032)),
        ]
        folds.append(fold)
    for a, b in zip(folds, folds[1:]):
        for i in range(3):
            p.face((a[i], a[i + 1], b[i + 1], b[i]),
                   "paint" if i < 2 else "liner", (-s * 0.20, 0, -1))
    # Close the short top return at the post. At the bottom it terminates
    # inside the rocker, where the door and wheel tub already close the sill.
    p.face(folds[-1], "paint", (0, 1, 0))
    if l < 2:
        arch_repeater(p, s, arch)


def arch_repeater(p, side, arch):
    # Seat the marker on the unbroken outboard face, just aft of its forward mitre.
    # Width and up follow that plate; lens and seal have the same contact plane.
    rail = sorted((r[5].lerp(r[4], 0.49).z, *r[5].lerp(r[4], 0.49)) for r in arch)
    z = 2.006
    mid = V(mix_row(z, rail))
    u = (V(mix_row(z + 0.055, rail)) - V(mix_row(z - 0.055, rail))).normalized()
    edge = min(arch, key=lambda r: abs(r[4].z - z))
    n = (edge[5] - edge[4]).cross(u).normalized()
    if n.x * side < 0:
        n = -n
    v = (u.cross(n) * side).normalized()
    center = mid + n * 0.010
    port = [
        (-0.0812, 0.0160),
        (-0.0764, 0.0244),
        (0.0447, 0.0167),
        (0.0640, 0.0134),
        (0.0786, 0.0017),
        (0.0694, -0.0191),
        (0.0599, -0.0277),
        (-0.0758, -0.0167),
        (-0.0832, -0.0088),
    ]
    plate = [
        (-0.1177, 0.0307),
        (-0.0936, 0.0502),
        (0.0447, 0.0409),
        (0.0786, 0.0266),
        (0.0957, 0.0081),
        (0.0891, -0.0310),
        (0.0606, -0.0527),
        (-0.1044, -0.0405),
        (-0.1243, -0.0170),
    ]

    def rim(curve, depth):
        return [center + u * (0.94 * x) + v * (0.52 * y) + n * depth for x, y in curve]

    base = rim(plate, -0.014)
    face = rim(plate, -0.006)
    seal = [a.lerp(b, 0.52) + 0.005 * n for a, b in zip(face, rim(port, -0.006))]
    lip = rim(port, -0.003)
    glass = rim(port, 0)
    reveal(p, base, face, "rim", n, False)
    loop_band(p, face, seal, "graphite", n)
    loop_band(p, seal, lip, "gasket", n)
    reveal(p, lip, glass, "amber", n, False)
    p.face(glass, "amber", n)


def fold_cheek_back(p, first, side):
    """Turn the exposed edges of the painted wing behind the headlamp surround."""
    offset = V((-side * 0.014, -0.004, -0.009))
    boundaries = {}
    points = {}

    def point(i):
        if i not in points:
            x, z, y = p.verts[i]
            points[i] = V((x, y, z))
        return points[i]

    # The body is assembled from inside out. The end of the wing is visible
    # from behind on the opposite side of the truck, all the way to the lens
    # surround. Carry its real painted fold behind the arch strike plate.
    for j in range(first, len(p.faces)):
        indices = p.faces[j]
        paint = p.mats[j]
        if paint not in ("paint", "graphite", "gasket"):
            continue
        corners = [point(i) for i in indices]
        if min(v.x * side for v in corners) < 0.95 or max(v.z for v in corners) < 2.11:
            continue
        if min(v.y for v in corners) < 1.18:
            continue
        reverse = (corners[1] - corners[0]).cross(corners[2] - corners[0])
        if reverse.length_squared < 1e-13:
            continue
        p.face([v + offset for v in corners], paint, reverse, p.smooth[j])
        center = avg(corners)
        for a, b in zip(indices, indices[1:] + indices[:1]):
            key = (min(a, b), max(a, b))
            if key in boundaries:
                boundaries[key] = None
            else:
                boundaries[key] = (a, b, center, paint)
    # Join only the perimeter. Shared inside edges within a stamping already
    # meet edge-to-edge and need no geometry between the two sheets.
    for edge in boundaries.values():
        if edge is None:
            continue
        a, b, c, mat = edge
        x, y = point(a), point(b)
        # Opposite travel along an exposed half-edge closes its boundary
        # with consistent winding, even on a strongly raked wing corner.
        normal = -(x - y).cross(x + offset - y)
        p.face((y, x, x + offset, y + offset), mat, normal)


def lamp(p, s, x, y, z, r, l):
    # Two parabolic lamp cans sit behind the dark pocket. A rolled graphite rim
    # keeps the bright reflector visually separate from the surrounding armour.
    axis = V((s * 0.42, 0.035, 1)).normalized()
    right = V((1, 0, -s * 0.42)).normalized()
    up = axis.cross(right).normalized()
    center = V((s * x, y, z))
    count = (20, 12, 8)[l]
    if l:
        # The reflector atlas already contains the reflector facets and bulb.
        # Keep the rolled rim and lens depth as the socket turns away.
        basis = [
            right * cos(2 * pi * i / count) + up * sin(2 * pi * i / count)
            for i in range(count)
        ]
        rim = [center - axis * 0.006 + v * r * 1.09 for v in basis]
        glass = [center - axis * 0.016 + v * r * 0.90 for v in basis]
        if l == 1:
            seat = [center - axis * 0.048 + v * r * 1.05 for v in basis]
            reveal(p, seat, rim, "graphite", axis, False)
        loop_band(p, rim, glass, "steel", axis)
        p.face(
            glass,
            "headlamp",
            axis,
            uv=[
                (
                    0.5 + 0.491 * cos(2 * pi * i / count),
                    0.5 + 0.491 * sin(2 * pi * i / count),
                )
                for i in range(count)
            ],
        )
        return
    rings = []
    for setback, scale in (
        (-0.057, 1.07),
        (-0.021, 1.11),
        (-0.008, 1.09),
        (-0.004, 1.02),
        (-0.011, 0.93),
        (-0.010, 0.88),
    ):
        rings.append(
            [
                center
                + axis * setback
                + (right * cos(2 * pi * j / count) + up * sin(2 * pi * j / count))
                * r
                * scale
                for j in range(count)
            ]
        )
    for j, (a, b) in enumerate(zip(rings, rings[1:])):
        mat = ("graphite", "graphite", "steel", "gasket", "rim")[j]
        for i in range(count):
            k = (i + 1) % count
            radial = ((a[i] + a[k]) * 0.5 - center).normalized()
            p.face(
                [a[i], a[k], b[k], b[i]],
                mat,
                axis + radial * (1 if j < 2 else 0.30),
                j < 2,
            )

    def tex(i):
        a = 2 * pi * i / count
        return (0.5 + 0.491 * cos(a), 0.5 + 0.491 * sin(a))

    for j in range(count):
        k = (j + 1) % count
        p.face(
            [rings[-1][j], rings[-1][k], center + axis * 0.014],
            "headlamp",
            axis,
            True,
            uv=[tex(j), tex(k), (0.5, 0.5)],
        )


def lamps_and_grille(p, l):
    # The lamp pocket is pierced through the same raked cheek that continues
    # the wing. The upper edge is a pressed brow, the lower edge a painted sill.
    # Chassis-space sections are ordered outboard-to-inboard across the brow.
    skin = [
        (1.185, 1.660, 2.326),
        (1.103, 1.660, 2.375),
        (0.978, 1.651, 2.447),
        (0.557, 1.632, 2.635),
        (0.520, 1.584, 2.648),
        (0.579, 1.253, 2.657),
        (0.608, 1.204, 2.649),
        (0.960, 1.286, 2.507),
        (1.100, 1.319, 2.417),
        (1.173, 1.376, 2.319),
    ]
    opening = [
        (1.140, 1.630),
        (1.092, 1.630),
        (0.976, 1.619),
        (0.625, 1.573),
        (0.613, 1.566),
        (0.664, 1.356),
        (0.683, 1.330),
        (0.947, 1.391),
        (1.048, 1.433),
        (1.087, 1.473),
    ]

    def cheek_depth(x, y):
        return 2.646 - 0.423 * (x - 0.51) - 0.065 * (y - 1.53)

    for s in (-1, 1):
        outer = [V((s * x, y, z)) for x, y, z in skin]
        lip = [V((s * x, y, cheek_depth(x, y))) for x, y in opening]
        normal = V((s * 0.423, 0.065, 1)).normalized()
        for i, a in enumerate(lip):
            j = (i + 1) % len(lip)
            p.face((outer[i], outer[j], lip[j], a), "paint", normal)
        # Metal returns behind the adjacent wing, grille and lower valance.
        hidden = [q - V((s * 0.014, 0.005, 0.058)) for q in outer]
        # The wing is the outer wall on the two outboard edges.
        # Return only the exposed edges to avoid a second cheek through it.
        center = avg(outer)
        axis = V(normal).normalized()
        for a in range(8):
            b = a + 1
            face = (outer[a], outer[b], hidden[b], hidden[a])
            radial = avg(face) - center
            p.face(face, "paint", radial - axis * radial.dot(axis))
        # The lamp sill is also the upper edge of the undercut. The skin folds
        # behind the raised bumper across its full width, including the tip.
        sill = outer[5:]
        fold = [v - V((s * 0.008, 0.011, 0.024)) for v in sill]
        pocket = [v - V((s * 0.050, 0.050, 0.106)) for v in sill]
        bottom = [V((v.x - s * 0.012, 1.065, v.z - 0.008)) for v in pocket]
        # At the outboard end the lamp apron lands inside the upper bumper
        # fold. A full-depth vertical return here pierces the wheel well.
        beam = bumper_sections(s)
        pocket[-1] = sill[-1] - V((s * 0.032, 0.050, 0.036))
        for i, ring in ((-2, beam[-3]), (-1, beam[-1])):
            bottom[i] = ring[7].lerp(ring[0], 0.68) + V((0, 0, 0.012))
        strip(p, sill, fold, "paint", (s * 0.24, -0.85, 0.45))
        strip(p, fold, pocket, "graphite", (s * 0.28, -0.83, 0.46))
        strip(p, pocket, bottom, "liner", (s * 0.35, -0.06, 1))
        for k in (0, -1):
            p.face((sill[k], fold[k], pocket[k], bottom[k], (hidden[5] if k == 0 else hidden[-1])),
                   "liner", (s if k == -1 else -s, 0, 0))
        if l == 2:
            p.face(lip, "lamp_pair", normal,
                   uv=[((x - .613) / .527, (y - 1.330) / .300) for x, y in opening])
            continue
        bevel = [q - normal * 0.007 for q in lip]
        well = [
            V(
                (
                    s * (0.866 + (x - 0.866) * 0.954),
                    1.484 + (y - 1.484) * 0.94,
                    cheek_depth(x, y) - 0.109,
                )
            )
            for x, y in opening
        ]
        reveal(p, lip, bevel, "gasket", normal, True)
        reveal(p, bevel, well, "graphite", normal, True)
        p.face(well, "shadow", normal)
        # The inboard reflector is slightly larger. Both follow the aperture plane.
        for x, y, r in ((0.754, 1.485, 0.075), (0.926, 1.509, 0.067)):
            lamp(p, s, x, y, cheek_depth(x, y) - 0.018, r, l)

    # The front returns flare toward the lower corners. The centre rib and
    # grille mesh sit behind one shallow chamfer on the folded outer frame.
    exterior = [
        (-0.552, 1.178),
        (0.552, 1.178),
        (0.578, 1.204),
        (0.564, 1.295),
        (0.502, 1.629),
        (0.475, 1.657),
        (-0.475, 1.657),
        (-0.502, 1.629),
        (-0.564, 1.295),
        (-0.578, 1.204),
    ]
    aperture = [
        (-0.500, 1.215),
        (0.500, 1.215),
        (0.530, 1.229),
        (0.519, 1.294),
        (0.460, 1.602),
        (0.448, 1.613),
        (-0.448, 1.613),
        (-0.460, 1.602),
        (-0.519, 1.294),
        (-0.530, 1.229),
    ]

    def grille(poly, d):
        return [V((x, y, 2.664 - 0.028 * (y - 1.4) + d)) for x, y in poly]

    norm = (0, 0.028, 1)
    border = grille(exterior, 0)
    back = grille(exterior, -0.072)
    lip = grille(aperture, -0.006)
    if l == 2:
        reveal(p, back, border, "graphite", norm, False)
        loop_band(p, border, lip, "paint", norm)
        p.face(lip, "radiator_face", norm,
               uv=[(.5 + x / 1.06, (y - 1.215) / .398) for x, y in aperture])
        p.face([(-.56, 1.19, 2.63), (.56, 1.19, 2.63),
                (.54, 1.02, 2.54), (-.54, 1.02, 2.54)], "graphite", (0, -.3, 1))
        return
    inner = grille(
        [(x * 0.985, 1.414 + (y - 1.414) * 0.97) for x, y in aperture], -0.096
    )
    reveal(p, back, border, "graphite", norm, False)
    loop_band(p, border, lip, "paint", norm)
    reveal(p, lip, inner, "graphite", norm, True)
    for s in (-1, 1):
        half = [
            (0, 1.215),
            (0.500, 1.215),
            (0.530, 1.229),
            (0.519, 1.294),
            (0.460, 1.602),
            (0.448, 1.613),
            (0, 1.613),
        ]
        p.face(
            grille(
                [(s * x * 0.985, 1.414 + (y - 1.414) * 0.97) for x, y in half], -0.096
            ),
            "grille",
            norm,
        )
    # Fold the radiator support back under the grille. Its recessed vertical
    # face closes the sightline to the road above the recovery beam.
    support = []
    for x, height, nose in [
        (-0.575, 1.207, 2.626),
        (-0.535, 1.188, 2.666),
        (-0.458, 1.183, 2.670),
        (0.458, 1.183, 2.670),
        (0.535, 1.188, 2.666),
        (0.575, 1.207, 2.626),
    ]:
        support.append(
            [
                (x, height, nose - 0.145),
                (x, height, nose - 0.004),
                (x, height - 0.008, nose - 0.016),
                (x, height - 0.046, nose - 0.105),
                (x, height - 0.054, nose - 0.116),
                (x, 1.019, nose - 0.122),
                (x, 1.019, nose - 0.167),
            ]
        )
    # This is a concave folded section. Its underside turns inward below the
    # rolled lip, so orient each span from its own cross-section tangent.
    for a, b in zip(support, support[1:]):
        for i, pt in enumerate(a):
            j = (i + 1) % len(a)
            tangent = V(a[j]) - V(pt)
            p.face(
                [pt, a[j], b[j], b[i]],
                "paint" if i < 2 else "graphite",
                (0, tangent.z, -tangent.y),
            )
    p.face(support[0], "graphite", (-1, 0, 0))
    p.face(support[-1], "graphite", (1, 0, 0))

    rows = []
    for y, w, nose in [
        (1.188, 0.115, -0.014),
        (1.220, 0.109, -0.008),
        (1.485, 0.059, -0.027),
        (1.509, 0.080, -0.017),
        (1.597, 0.094, 0.003),
        (1.625, 0.095, 0.002),
    ]:
        z = 2.664 - 0.028 * (y - 1.4) + nose
        rows.append(
            [
                (-w, y, z - 0.064),
                (w, y, z - 0.064),
                (w, y, z - 0.012),
                (w - 0.010, y, z),
                (-w + 0.010, y, z),
                (-w, y, z - 0.012),
            ]
        )
    p.skin(rows, "graphite")
    p.plaque(
        grille(
            [(-0.063, 1.539), (0.063, 1.539), (0.063, 1.594), (-0.063, 1.594)], 0.004
        ),
        norm,
        0.006,
        "badge",
        faceuv=[(0, 0), (1, 0), (1, 1), (0, 1)],
    )


# Beam coordinates in its original fabrication frame. The roller cassette and
# hook stay on the chassis cable axis when the outer bumper is repositioned.
BUMPER_RISE = 0.040
BUMPER_SETBACK = 0.092


def bumper_point(x, y, z):
    return V((x, y + BUMPER_RISE, z - BUMPER_SETBACK))


def bumper_sections(s):
    def section(s, x, top, bottom, lead, depth):
        half = top - bottom
        return [
            (s * x, top, lead - 0.114),
            (s * x, top - 0.036, lead - 0.028),
            (s * x, top - 0.058, lead),
            (s * x, bottom + 0.31 * half, lead - 0.006),
            (s * x, bottom + 0.043, lead - 0.060),
            (s * x, bottom, lead - 0.130),
            (s * x, bottom + 0.023, lead - depth),
            (s * x, top - 0.054, lead - depth),
        ]

    # The top turns at the inboard tow boss and then sweeps back under the
    # lamp. The lower edge climbs farther at the outer corners.
    stations = [
        (0.173, 1.099, 0.737, 2.907, 0.192),
        (0.292, 1.098, 0.739, 2.888, 0.197),
        (0.593, 1.101, 0.730, 2.840, 0.213),
        (0.754, 1.107, 0.741, 2.805, 0.220),
        (0.817, 1.137, 0.768, 2.784, 0.223),
    ]
    rings = [section(s, *v) for v in stations]
    # Under the lamp the bumper turns down the side of the nose. The lower
    # apron backs its side return and the crossmember bolts into the chassis.
    # Both lie forward of the swept front wheel, including full bump and lock.
    for w, h, bot, lead, depth, nx, nz in [
        (1.024, 1.155, 0.836, 2.671, 0.198, 0.430, 0.903),
        (1.155, 1.171, 0.892, 2.562, 0.175, 0.690, 0.724),
        (1.203, 1.181, 0.927, 2.491, 0.151, 0.883, 0.469),
        (1.204, 1.170, 0.925, 2.472, 0.137, 0.960, 0.280),
    ]:
        # Rotate each cross-section with the outer edge. A single skin
        # carries the same chamfers through the front-to-side transition.
        rings.append(
            [
                (s * (w - (lead - z) * nx), y, lead - (lead - z) * nz)
                for _, y, z in section(s, w, h, bot, lead, depth)
            ]
        )
    # At the tight final bend the full-width offset runs past the end cap
    # on the wheel side. Mitre the inner return into the cap, keeping the
    # existing outer edge, mounting height and lower bevel.
    for j in (0, 5, 6, 7):
        a, mid, b = (ring[j] for ring in rings[-3:])
        rings[-2][j] = (a[0] + 0.80 * (b[0] - a[0]), mid[1],
                        a[2] + 0.80 * (b[2] - a[2]))
    return [[bumper_point(*vertex) for vertex in ring] for ring in rings]


def bumper(p, l):
    if l == 2:
        for s in (-1, 1):
            sections = bumper_sections(s)
            rings = [[sections[i][j] for j in (0, 2, 4, 5, 6, 7)] for i in (0, 2, 4, 5, 7, 8)]
            for a, b in zip(rings, rings[1:]):
                for j in range(len(a)):
                    k = (j + 1) % len(a)
                    q = [a[j], a[k], b[k], b[j]]
                    normal = avg(q) - .5 * (avg(a) + avg(b))
                    if j == 1:
                        # Use continuous UVs over the turns of the beam.
                        u0, u1 = [(abs(row[1].x)-.173)/1.04 for row in (a,b)]
                        p.face(q, "bumper_face", normal, uv=[(u0,1),(u0,0),(u1,0),(u1,1)])
                    else:
                        p.face(q, "steel" if j == 0 else "graphite", normal)
            p.face(rings[0], "graphite", (-s,0,0))
            p.face(rings[-1], "graphite", (s,0,-1))
        # Keep the open fairlead and stowed hook between the two beam halves.
        p.block(bumper_point(0,1.074,2.848), (.40,.067,.16), "graphite")
        p.block(bumper_point(0,.808,2.816), (.67,.17,.15), "graphite")
        return
    for s in (-1, 1):
        rings = bumper_sections(s)
        if l == 0:
            p.section(
                [2.461, 2.624 - 0.5 * BUMPER_SETBACK, 2.86 - BUMPER_SETBACK],
                [
                    [
                        (s * 0.494, 0.680),
                        (s * 0.621, 0.680),
                        (s * 0.621, 0.786),
                        (s * 0.494, 0.786),
                    ],
                    [
                        (s * 0.485, 0.699 + 0.5 * BUMPER_RISE),
                        (s * 0.639, 0.699 + 0.5 * BUMPER_RISE),
                        (s * 0.639, 0.838 + 0.5 * BUMPER_RISE),
                        (s * 0.485, 0.838 + 0.5 * BUMPER_RISE),
                    ],
                    [
                        (s * 0.477, 0.724 + BUMPER_RISE),
                        (s * 0.651, 0.724 + BUMPER_RISE),
                        (s * 0.651, 0.841 + BUMPER_RISE),
                        (s * 0.477, 0.841 + BUMPER_RISE),
                    ],
                ],
                "graphite",
            )
        for i, (a, b) in enumerate(zip(rings, rings[1:])):
            for j in range(8):
                k = (j + 1) % 8
                q = [a[j], a[k], b[k], b[j]]
                n = avg(q) - 0.5 * (avg(a) + avg(b))
                n.x += s * (0.013 if i >= 3 else 0)
                if l < 2 and j == 2 and i in (2, 4):
                    # Actual recessed trapezoidal sockets occupy the main face
                    # rather than black paint over a solid plate.
                    cent = avg(q)
                    inset = [cent + (V(pt) - cent) * 0.75 for pt in q]
                    inside = [pt + V((-s * 0.007, 0.002, -0.057)) for pt in inset]
                    loop_band(p, q, inset, "graphite", n)
                    reveal(p, inset, inside, "steel", n, True)
                    p.face(inside, "shadow", n)
                else:
                    p.face(q, "graphite" if j not in (0, 4) else "steel", n)
        p.face(rings[0], "graphite", (-s, 0, 0))
        p.face(rings[-1], "graphite", (0, 0, -1))
        if l < 2:
            # Twin recovery lugs enter the face; their steel D-ring hangs around the crosspin.
            for x in (0.633, 0.716):
                p.tube(
                    bumper_point(s * x, 0.878, 2.780), bumper_point(s * x, 0.877, 2.873),
                    0.037, "graphite", 10
                )
            p.tube(
                bumper_point(s * 0.614, 0.876, 2.855), bumper_point(s * 0.738, 0.876, 2.855),
                0.022, "steel", 10
            )
            path = [
                bumper_point(s * x, y, z - 0.098)
                for x, y, z in [
                    (0.632, 0.882, 2.948),
                    (0.632, 0.861, 2.976),
                    (0.618, 0.828, 2.99),
                    (0.612, 0.801, 2.986),
                    (0.624, 0.774, 2.976),
                    (0.649, 0.761, 2.970),
                    (0.687, 0.761, 2.966),
                    (0.714, 0.779, 2.966),
                    (0.724, 0.808, 2.973),
                    (0.711, 0.854, 2.969),
                    (0.712, 0.882, 2.950),
                ]
            ]
            if l:
                path = [path[j] for j in (0, 2, 3, 5, 6, 8, 10)]
            p.sweep(path, 0.0165, "edge", 9 if l == 0 else 4)
    skid = [
        (-0.55, 0.744, 2.884),
        (0.55, 0.744, 2.884),
        (0.48, 0.733, 2.881),
        (0.369, 0.710, 2.802),
        (-0.369, 0.710, 2.802),
        (-0.48, 0.733, 2.881),
    ]
    p.plaque([bumper_point(*v) for v in skid], (0, -0.47, 1), 0.056, "graphite", "steel")
    # The center skid is recessed under the hook, unlike the faceted outer cheeks.
    lower = [
        (-0.25, 0.717, 2.874),
        (0.25, 0.717, 2.874),
        (0.19, 0.859, 2.879),
        (0.14, 0.880, 2.853),
        (-0.14, 0.880, 2.853),
        (-0.19, 0.859, 2.879),
    ]
    p.plaque([bumper_point(*v) for v in lower], (0, 0.025, 1), 0.199, "graphite")
    for x in (-0.113, 0, 0.113):
        p.plaque(
            [
                bumper_point(x - 0.034, 0.758, 2.882),
                bumper_point(x + 0.034, 0.758, 2.882),
                bumper_point(x + 0.041, 0.793, 2.884),
                bumper_point(x - 0.041, 0.793, 2.884),
            ],
            (0, 0, 1),
            0.009,
            "shadow",
        )
    # Fairlead at the real point of load. A folded guard wraps the roller cage and the stowed jaws.
    for s in (-1, 1):
        p.tube(
            (s * 0.146, 0.899, 2.718),
            (s * 0.146, 1.052, 2.718),
            0.027,
            "steel",
            (12, 8, 6)[l],
        )
        rail = [
            (s * 0.177, 0.873, 2.70),
            (s * 0.166, 0.905, 2.782),
            (s * 0.127, 0.914, 2.909),
            (s * 0.103, 0.918, 2.971),
        ]
        p.sweep(rail, 0.019, "graphite", (8, 6, 4)[l])
        p.block((s * 0.164, 0.969, 2.667), (0.044, 0.189, 0.11), "graphite", 0.011)
    for h in (0.891, 1.054):
        p.tube((-0.142, h, 2.720), (0.142, h, 2.720), 0.023, "edge", (12, 8, 6)[l])
    p.block((0, 0.970, 2.604), (0.303, 0.212, 0.102), "shadow", 0.021)
    # Raised upper bridge joins both wings and clears the stowed jaws while
    # keeping a shadowed gap around the actual exit.
    bridge = []
    for x, h in [
        (-0.284, 1.077),
        (-0.205, 1.092),
        (-0.165, 1.106),
        (0.165, 1.106),
        (0.205, 1.092),
        (0.284, 1.077),
    ]:
        bridge.append(
            [
                (x, h, 2.799),
                (x, h - 0.005, 2.868),
                (x, h - 0.031, 2.916),
                (x, h - 0.046, 2.911),
                (x, h - 0.053, 2.875),
                (x, h - 0.051, 2.801),
            ]
        )
    p.skin([[bumper_point(*v) for v in row] for row in bridge], "graphite")


def front_forms(l, parts):
    p = parts["Body"]
    bonnet(p, l)
    for s in (-1, 1):
        arch = wheel_housing(p, l, s, 1.6655, False)
        cheek_start = len(p.faces)
        wings(p, l, s, arch)
        fold_cheek_back(p, cheek_start, s)
        cowl_cheek(p, l, s)
        wheel_housing(p, l, s, -1.7237, True)
    lamps_and_grille(p, l)
    bumper(p, l)
