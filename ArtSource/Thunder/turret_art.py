"""Visible Thunder roof mount in chassis metres. The turntable and elevation use the existing pivots."""

from itertools import pairwise
from math import cos, pi, radians, sin

from geometry import V, avg

AXIS_Y = 2.505
AXIS_Z = -0.100
TIP_Z = 1.159


def _block(part, level, center, size, material, bevel):
    if level == 0:
        part.block(center, size, material, bevel)
        return
    x, y, z = center
    dx, dy, dz = (length / 2 for length in size)
    rings = [
        [(x + sx * dx, y + sy * dy, z + sz * dz) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for sz in (-1, 1)
    ]
    part.skin(rings, material)


def _sector(part, sign, profile, segments, half_angle, finishes):
    """Turn a rim section about the mount, leaving a fore/aft slot for elevation."""
    rows = []
    for step in range(segments + 1):
        a = radians(half_angle) * (2 * step / segments - 1)
        rows.append([(sign * r * cos(a), h, AXIS_Z + r * sin(a)) for r, h in profile])
    winding = sum(
        r * profile[(j + 1) % len(profile)][1] - h * profile[(j + 1) % len(profile)][0]
        for j, (r, h) in enumerate(profile)
    )
    orientation = 1 if winding > 0 else -1
    for i, (a, b) in enumerate(pairwise(rows)):
        theta = radians(half_angle) * (2 * (i + 0.5) / segments - 1)
        for j, (r, h) in enumerate(profile):
            k = (j + 1) % len(profile)
            dr, dh = profile[k][0] - r, profile[k][1] - h
            normal = V((sign * cos(theta) * dh, -dr, sin(theta) * dh)) * orientation
            part.face((a[j], a[k], b[k], b[j]), finishes[j], normal)
    if half_angle < 180:
        for row, direction in ((rows[0], -1), (rows[-1], 1)):
            a = radians(direction * half_angle)
            part.face(row, "graphite", V((-sign * sin(a), 0, cos(a))) * direction)


def fixed_mount(part, level):
    """Low continuous roof flange with a recessed throat below the split carriage."""
    ring = (
        (0.302, 2.131),
        (0.506, 2.131),
        (0.518, 2.141),
        (0.518, 2.161),
        (0.503, 2.173),
        (0.455, 2.173),
        (0.455, 2.202),
        (0.445, 2.210),
        (0.381, 2.210),
        (0.381, 2.214),
        (0.371, 2.218),
        (0.305, 2.218),
        (0.302, 2.208),
    )
    mats = (
        "shadow",
        "rim",
        "graphite",
        "steel",
        "rim",
        "turret_plate",
        "rim",
        "graphite",
        "rubber",
        "rim",
        "graphite",
        "shadow",
        "shadow",
    )
    keep = (range(13), (0, 1, 2, 3, 4, 5, 6, 8, 9, 11, 12), (0, 2, 3, 5, 6, 8, 9, 11))[level]
    _sector(part, 1, [ring[i] for i in keep], (44, 30, 20)[level], 180, [mats[i] for i in keep])
    if level == 0:
        for i in range(12):
            a = i * pi / 6
            x, z = 0.482 * cos(a), AXIS_Z + 0.482 * sin(a)
            part.tube((x, 2.172, z), (x, 2.180, z), 0.013, "rim", 6, smooth=False)


def _base(level, yaw, pedestal):
    # The lower section extends down from the rotating carriage. Its bottom
    # stays on the fixed roof flange as the existing lift scales from its top.
    top = 2.220
    sleeve = (
        (0.319, top),
        (0.357, top),
        (0.365, top - 0.025),
        (0.365, top - 0.106),
        (0.346, top - 0.120),
        (0.330, top - 0.79),
        (0.353, top - 0.81),
        (0.353, top - 0.95),
        (0.338, top - 1),
        (0.312, top - 1),
    )
    race = (
        (0.324, 2.215),
        (0.402, 2.215),
        (0.410, 2.229),
        (0.410, 2.249),
        (0.393, 2.253),
        (0.393, 2.260),
        (0.416, 2.267),
        (0.416, 2.277),
        (0.402, 2.285),
        (0.317, 2.285),
    )
    sleeve_mats = (
        "rim",
        "steel",
        "graphite",
        "rim",
        "graphite",
        "rim",
        "steel",
        "graphite",
        "rim",
        "shadow",
    )
    race_mats = (
        "shadow",
        "rim",
        "graphite",
        "steel",
        "shadow",
        "graphite",
        "rim",
        "steel",
        "rim",
        "shadow",
    )
    sleeve_steps = (range(10), (0, 1, 3, 5, 7, 8, 9), (0, 2, 8, 9))[level]
    race_steps = (range(10), (0, 1, 3, 4, 6, 8, 9), (0, 1, 3, 8, 9))[level]
    for s in (-1, 1):
        _sector(
            pedestal,
            s,
            [sleeve[i] for i in sleeve_steps],
            (10, 6, 4)[level],
            58,
            [sleeve_mats[i] for i in sleeve_steps],
        )
        _sector(
            yaw,
            s,
            [race[i] for i in race_steps],
            (13, 9, 6)[level],
            62,
            [race_mats[i] for i in race_steps],
        )
        # Saddle castings land on the two arcs; the centre is free over the whole pitch sweep.
        for z in (-0.304, 0.095):
            _block(yaw, level, (s * 0.340, 2.306, z), (0.212, 0.079, 0.175), "graphite", 0.020)


def _spun(part, x, y, profile, n, start_material="graphite", end_material="shadow"):
    """Axial surface of revolution. Profiles can turn back into a recess."""
    rings = []
    for z, radius, material in profile:
        rings.append(
            [
                V((x + radius * cos(2 * pi * j / n), y + radius * sin(2 * pi * j / n), z))
                for j in range(n)
            ]
        )
    for i, (low, high) in enumerate(pairwise(rings)):
        dz = profile[i + 1][0] - profile[i][0]
        dr = profile[i + 1][1] - profile[i][1]
        for j in range(n):
            k = (j + 1) % n
            a = 2 * pi * (j + 0.5) / n
            normal = (dz * cos(a), dz * sin(a), -dr)
            part.face(
                (low[j], low[k], high[k], high[j]),
                profile[i][2],
                normal,
                smooth=abs(dz) > 2 * abs(dr),
            )
    part.face(rings[0], start_material, (0, 0, -1))
    if end_material:
        part.face(rings[-1], end_material, (0, 0, 1))
    return rings[-1]


def _wall_row(sign, base_x, base_z, low, head_x, head_z, high, dx, dz):
    foot, head = V((sign * base_x, low, base_z)), V((sign * head_x, high, head_z))
    inset = V((sign * dx, 0, dz))
    up = V((0, 0.006, 0))
    # Short edge chamfers either side of a 34 mm return. The same eight
    # vertices are shared across the front, corner, flank and rear folds.
    return [
        foot + up,
        head - up,
        head - 0.16 * inset,
        head - 0.84 * inset,
        head - inset - up,
        foot - inset + up,
        foot - 0.84 * inset,
        foot - 0.16 * inset,
    ]


def _window(part, level, start, end, bounds, outward):
    # Map a clipped rectangular hole onto both the outer and inner face.
    u0, v0, u1, v1 = bounds
    corners = [(0, 0), (1, 0), (1, 1), (0, 1)]

    def rectangle(extra):
        x0, y0, x1, y1 = u0 - extra, v0 - extra, u1 + extra, v1 + extra
        du, dv = 0.024, 0.017
        return [
            (x0, y0 + dv),
            (x0 + du, y0),
            (x1 - du, y0),
            (x1, y0 + dv),
            (x1, y1 - dv),
            (x1 - du, y1),
            (x0 + du, y1),
            (x0, y1 - dv),
        ]

    def position(uv, depth):
        u, v = uv
        skin = start[0].lerp(start[1], v).lerp(end[0].lerp(end[1], v), u)
        lining = start[5].lerp(start[4], v).lerp(end[5].lerp(end[4], v), u)
        return skin.lerp(lining, depth)

    if level > 0:
        # At distance the square return remains visible; its two edge bevels do not.
        hole = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
        center = position(((u0 + u1) * 0.5, (v0 + v1) * 0.5), 0.5)
        for j in range(4):
            k = (j + 1) % 4
            outline = [corners[j], corners[k], hole[k], hole[j]]
            for depth, mat, n in ((0, "turret_plate", outward), (1, "rim", -outward)):
                part.face([position(v, depth) for v in outline], mat, n, uv=outline)
            face = [
                position(hole[j], 0),
                position(hole[k], 0),
                position(hole[k], 1),
                position(hole[j], 1),
            ]
            part.face(face, "turret_iron", center - avg(face))
        return
    lip, throat = rectangle(0.010), rectangle(0)
    for depth, inner, normal, finish in (
        (0, 0.16, outward, "turret_plate"),
        (1, 0.83, -outward, "rim"),
    ):
        for i in range(4):
            j = (i + 1) % 4
            for uv in (
                [corners[i], lip[2 * i], lip[2 * i + 1]],
                [corners[i], corners[j], lip[2 * j], lip[2 * i + 1]],
            ):
                part.face([position(a, depth) for a in uv], finish, normal, uv=uv)
        center = position(((u0 + u1) * 0.5, (v0 + v1) * 0.5), 0.5)
        for i, a in enumerate(lip):
            j = (i + 1) % 8
            edge = [
                position(a, depth),
                position(lip[j], depth),
                position(throat[j], inner),
                position(throat[i], inner),
            ]
            inward = (center - avg(edge)).normalized()
            part.face(edge, "rim", normal + inward)
            if depth == 0:
                part.face(
                    (edge[3], edge[2], position(throat[j], 0.83), position(throat[i], 0.83)),
                    "graphite",
                    inward,
                )


def _armour(level, yaw, s):
    # Start beside the central opening and follow the folded skin round
    # the leading corner, along the cheek and onto the rear return.
    dims = (
        (0.175, 0.314, 2.277, 0.191, 0.233, 2.647, 0, 0.035),
        (0.451, 0.319, 2.277, 0.485, 0.228, 2.657, 0.013, 0.035),
        (0.521, 0.173, 2.284, 0.541, 0.092, 2.667, 0.036, 0.010),
        (0.511, 0.120, 2.308, 0.525, 0.059, 2.658, 0.035, 0.005),
        (0.483, 0.074, 2.451, 0.499, 0.037, 2.646, 0.032, 0),
        (0.481, -0.177, 2.451, 0.501, -0.174, 2.631, 0.032, 0),
        (0.495, -0.208, 2.312, 0.512, -0.202, 2.626, 0.035, 0),
        (0.495, -0.443, 2.314, 0.510, -0.452, 2.610, 0.034, -0.026),
        (0.295, -0.457, 2.318, 0.301, -0.464, 2.608, 0, -0.034),
    )
    rows = [_wall_row(s, *station) for station in dims]
    normals = [
        V(n)
        for n in (
            (0, 0.11, 1),
            (s * 0.83, 0.08, 0.54),
            (s, 0.03, -0.2),
            (s, 0.03, -0.16),
            (s, 0.03, 0),
            (s, 0.04, 0.24),
            (s, 0.03, -0.02),
            (0, 0.05, -1),
        )
    ]
    ports = {
        0: (0.18, 0.435, 0.80, 0.845),
        6: (0.13, 0.49, 0.89, 0.84),
        7: (0.22, 0.48, 0.78, 0.81),
    }
    for i, (a, b) in enumerate(pairwise(rows)):
        normal = normals[i]
        if i in ports:
            _window(yaw, level, a, b, ports[i], normal)
        else:
            material = "turret_plate" if i in (1, 2) else "turret_iron"
            yaw.face(
                (a[0], b[0], b[1], a[1]), material, normal, uv=[(0, 0), (1, 0), (1, 1), (0, 1)]
            )
            yaw.face((a[5], b[5], b[4], a[4]), "rim", -normal)
        for j, edge_normal in (
            (1, normal + V((0, 1, 0))),
            (2, V((0, 1, 0))),
            (3, -normal + V((0, 1, 0))),
            (5, -normal + V((0, -1, 0))),
            (6, V((0, -1, 0))),
            (7, normal + V((0, -1, 0))),
        ):
            k = (j + 1) % 8
            yaw.face((a[j], b[j], b[k], a[k]), "rim" if j in (2, 6) else "steel", edge_normal)
        if level == 0 and i in (0, 1, 4, 6):
            for u, v in ((0.12, 0.12), (0.88, 0.12), (0.13, 0.90), (0.88, 0.90)):
                q = a[0].lerp(a[1], v).lerp(b[0].lerp(b[1], v), u)
                yaw.tube(
                    q - normal * 0.001, q + normal * 0.005, 0.0095, "graphite", 6, smooth=False
                )
        if level < 2 and i in (4, 6):
            # Short lapped flanges follow the folded plate above the side openings.
            # Keeping the lower edge in relief makes the joint read at roof height.
            strip = [(0.05, 0.89), (0.89, 0.89), (0.95, 0.93), (0.95, 0.985), (0.05, 0.985)]
            points = [
                a[0].lerp(a[1], v).lerp(b[0].lerp(b[1], v), u) + normal * 0.007 for u, v in strip
            ]
            yaw.plaque(points, normal, 0.009, "graphite", "rim")
    for row, dir_ in ((rows[0], (-s, 0, 0)), (rows[-1], (-s, 0, 0))):
        yaw.face(row, "rim", dir_)

    # Narrow sills and bridges end on the folds; neither spans the pitch slot.
    _block(yaw, level, (s * 0.331, 2.296, -0.086), (0.303, 0.043, 0.681), "graphite", 0.010)
    _block(yaw, level, (s * 0.326, 2.633, -0.078), (0.303, 0.031, 0.353), "graphite", 0.009)
    # Inboard cheeks meet the receiver at the elevation pivot; the side
    # openings reveal their cut-down shape below the trunnion.
    yaw.plaque(
        [
            (s * 0.205, h, z)
            for z, h in (
                (-0.260, 2.295),
                (0.110, 2.295),
                (0.091, 2.330),
                (-0.010, 2.402),
                (-0.041, 2.524),
                (-0.063, 2.548),
                (-0.132, 2.548),
                (-0.158, 2.520),
                (-0.189, 2.400),
                (-0.253, 2.337),
            )
        ],
        (s, 0, 0),
        0.038,
        "turret_iron",
        "rim",
    )
    if level < 2:
        yaw.tube(
            (s * 0.205, AXIS_Y, AXIS_Z),
            (s * 0.214, AXIS_Y, AXIS_Z),
            0.041,
            "rim",
            10 if level == 0 else 8,
        )
    yaw.plaque(
        [
            (s * 0.247, h, z)
            for z, h in (
                (-0.377, 2.302),
                (0.130, 2.302),
                (0.106, 2.340),
                (-0.024, 2.410),
                (-0.133, 2.469),
                (-0.180, 2.452),
                (-0.285, 2.336),
            )
        ],
        (s, 0, 0),
        0.025,
        "rubber",
        "rim",
    )

    # Recessed equipment visible through the near inspection window.
    if s < 0:
        _block(yaw, level, (s * 0.330, 2.392, -0.278), (0.165, 0.156, 0.193), "cab_enamel", 0.014)
        if level < 2:
            _block(yaw, level, (s * 0.330, 2.474, -0.278), (0.178, 0.018, 0.204), "rim", 0.005)
    elif level < 2:
        _block(yaw, level, (0.245, 2.510, 0.158), (0.064, 0.164, 0.035), "shadow", 0.007)
        for j in range(5 if level == 0 else 3):
            y = 2.452 + j * (0.025 if level == 0 else 0.049)
            x = 0.249 + 0.015 * sin(j * 0.64)
            yaw.tube(
                (x - 0.023, y, 0.187),
                (x + 0.023, y + 0.008, 0.187),
                0.009,
                "turret_fittings",
                7 if level == 0 else 5,
            )


def _optic(level, yaw):
    # An opaque lens sits behind the front lip. The shoe is bolted directly to
    # the right bridge, so the optic follows the housing throughout elevation.
    x, y = 0.239, 2.779
    _block(yaw, level, (x, 2.658, -0.051), (0.142, 0.043, 0.190), "rim", 0.010)
    _block(yaw, level, (x, 2.696, -0.041), (0.088, 0.058, 0.126), "graphite", 0.010)
    profile = [
        (-0.324, 0.054, "rim"),
        (-0.316, 0.065, "graphite"),
        (-0.288, 0.065, "rim"),
        (-0.283, 0.069, "graphite"),
        (-0.201, 0.069, "rim"),
        (-0.197, 0.078, "turret_plate"),
        (-0.163, 0.078, "graphite"),
        (-0.159, 0.073, "graphite"),
        (-0.090, 0.073, "rim"),
        (-0.083, 0.086, "graphite"),
        (-0.060, 0.086, "rim"),
        (-0.057, 0.081, "graphite"),
        (0.009, 0.081, "rim"),
        (0.021, 0.076, "rubber"),
        (0.021, 0.063, "shadow"),
        (-0.009, 0.060, "shadow"),
    ]
    if level == 1:
        profile = [profile[i] for i in (0, 1, 3, 4, 5, 7, 8, 9, 11, 12, 13, 14, 15)]
    if level == 2:
        profile = [profile[i] for i in (0, 1, 4, 5, 7, 8, 9, 12, 13, 14, 15)]
    n = (18, 12, 9)[level]
    profile = [(z + 0.123, r, "turret_iron" if mat == "graphite" else mat) for z, r, mat in profile]
    edge = _spun(yaw, x, y, profile, n, end_material=None)
    center = V((x, y, 0.121))
    _block(yaw, level, (x, y + 0.072, 0.105), (0.148, 0.019, 0.086), "rubber", 0.006)
    for side in (-1, 1):
        _block(
            yaw,
            level,
            (x + side * 0.072, y + 0.043, 0.101),
            (0.012, 0.059, 0.080),
            "graphite",
            0.004,
        )
    for j, a in enumerate(edge):
        b = edge[(j + 1) % n]

        def uv(v):
            return (0.5 + (v.x - x) / 0.122, 0.5 + (v.y - y) / 0.122)

        yaw.face((a, b, center), "optic_lens", (0, 0, 1), uv=[uv(a), uv(b), (0.5, 0.5)])


def _elevating_body(level, part, barrel):
    # Chamfered receiver and projecting jacket are built on the original
    # bore axis. The annular front lip terminates at the live effect origin.
    rows = []
    for z, w, bottom, top in (
        (-0.385, 0.084, -0.066, 0.059),
        (-0.369, 0.101, -0.085, 0.076),
        (-0.263, 0.110, -0.092, 0.093),
        (-0.026, 0.110, -0.091, 0.094),
        (0.117, 0.103, -0.075, 0.088),
        (0.180, 0.084, -0.062, 0.073),
    ):
        c = 0.019
        rows.append(
            [
                (x, AXIS_Y + h, z)
                for x, h in (
                    (-w + c, bottom),
                    (w - c, bottom),
                    (w, bottom + c),
                    (w, top - c),
                    (w - c, top),
                    (-w + c, top),
                    (-w, top - c),
                    (-w, bottom + c),
                )
            ]
        )
    part.skin(rows, lambda section, edge: "rim" if edge in (3, 4, 5) else "graphite")
    _block(part, level, (0, 2.602, -0.081), (0.180, 0.030, 0.409), "turret_plate", 0.009)
    profile = [
        (0.151, 0.080, "rim"),
        (0.167, 0.097, "rubber"),
        (0.230, 0.097, "steel"),
        (0.235, 0.102, "rim"),
        (0.265, 0.102, "graphite"),
        (0.274, 0.090, "rim"),
        (0.331, 0.090, "steel"),
        (0.336, 0.095, "rim"),
        (0.362, 0.095, "graphite"),
        (0.374, 0.076, "rim"),
        (0.427, 0.073, "steel"),
        (0.436, 0.062, "rim"),
        (0.507, 0.060, "rubber"),
        (0.521, 0.048, "rim"),
        (0.626, 0.047, "steel"),
        (0.632, 0.051, "rubber"),
        (0.648, 0.051, "rim"),
        (0.653, 0.045, "graphite"),
        (0.942, 0.040, "rim"),
        (0.948, 0.047, "graphite"),
        (0.968, 0.047, "rim"),
        (0.972, 0.036, "rim"),
        (1.018, 0.036, "graphite"),
        (1.028, 0.044, "rim"),
        (1.140, 0.044, "graphite"),
        (TIP_Z, 0.039, "steel"),
        (TIP_Z, 0.025, "shadow"),
        (1.111, 0.023, "shadow"),
    ]
    if level == 1:
        profile = [v for j, v in enumerate(profile) if j not in (6, 7, 14, 15, 16)]
    elif level == 2:
        profile = [profile[i] for i in (0, 1, 4, 5, 8, 9, 11, 13, 18, 22, 23, 24, 25, 26, 27)]
    # The near jacket has distinct shoulders. Narrow the intervening sections
    # towards the long tube; keep the forward lip on the live muzzle datum.
    profile = [
        (
            z,
            r * (0.84 if z < 0.43 else 0.94 if z < 1.015 else 1),
            "turret_iron" if mat == "graphite" else "graphite" if mat == "rim" else mat,
        )
        for z, r, mat in profile
    ]
    _spun(barrel, 0, AXIS_Y, profile, (16, 12, 8)[level])
    if level < 2:
        for s in (-1, 1):
            _block(part, level, (s * 0.106, 2.504, -0.136), (0.020, 0.075, 0.211), "rim", 0.006)
            part.tube(
                (s * 0.111, AXIS_Y, AXIS_Z),
                (s * 0.165, AXIS_Y, AXIS_Z),
                0.047,
                "steel",
                12 if level == 0 else 8,
            )
        _block(part, level, (0, 2.442, 0.360), (0.053, 0.031, 0.330), "graphite", 0.008)
        _block(barrel, level, (0, 2.562, 0.945), (0.020, 0.058, 0.041), "graphite", 0.006)
    if level == 0:
        # The shallow external insets read as dark breaks in the tip sleeve.
        for s in (-1, 1):
            for z in (1.063, 1.109):
                barrel.plaque(
                    [
                        (s * 0.043, AXIS_Y + dy, z + dz)
                        for dy, dz in (
                            (-0.014, -0.008),
                            (-0.007, -0.016),
                            (0.012, -0.012),
                            (0.015, 0.007),
                            (0.005, 0.016),
                            (-0.012, 0.012),
                        )
                    ],
                    (s, 0, 0),
                    0.003,
                    "shadow",
                )


def build_turret(level, parts):
    yaw = parts["Yaw"]
    _base(level, yaw, parts["Pedestal"])
    for sign in (-1, 1):
        _armour(level, yaw, sign)
    _optic(level, yaw)
    yaw.sweep(
        [
            (-0.26, 2.639, -0.215),
            (-0.26, 2.679, -0.198),
            (-0.26, 2.707, -0.154),
            (-0.26, 2.714, -0.103),
            (-0.26, 2.701, -0.060),
            (-0.26, 2.663, -0.018),
            (-0.26, 2.642, -0.014),
        ],
        0.016,
        "graphite",
        7 if level == 0 else 5,
    )
    if level == 0:
        yaw.tube((-0.26, 2.704, -0.159), (-0.26, 2.708, -0.150), 0.018, "turret_fittings", 7)
        yaw.tube((-0.26, 2.708, -0.088), (-0.26, 2.706, -0.079), 0.018, "turret_fittings", 7)
    _elevating_body(level, parts["Elevation"], parts["Barrel"])
