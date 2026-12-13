"""Crew-compartment trim, combined into one independently visible mesh per LOD.

Coordinates are chassis metres (x right, y up, z forward) after the cab lift.
Moving controls and the printed cluster are mounted separately by the Unity setup.
"""

from geometry import V, cos, pi, sin, unit
from grapple_pod import console_face
from instrument_fascia import CLUSTER_LEFT, console_join, fascia
from console_layout import (
    ACROSS as CONSOLE_ACROSS,
    BRAKE,
    DECK_HEIGHT,
    FOLD_Z,
    GRAPPLE_AXIS,
    PLATE_CORNER,
    PLATE_RECESS,
    RAMP_LENGTH,
    SWITCH_WELL,
    FORWARD as CONSOLE_FORWARD,
    NORMAL as CONSOLE_NORMAL,
    RUN_START,
)

def clipped(a, b, c, d, k):
    return [
        (a + k, c),
        (b - k, c),
        (b, c + k),
        (b, d - k),
        (b - k, d),
        (a + k, d),
        (a, d - k),
        (a, c + k),
    ]


def trim(p, poly, point, normal, depth, face, edge):
    p.plaque([point(a, b) for a, b in poly], normal, depth, face, edge)


def screw(p, origin, u, v, r=0.009):
    u, v = unit(u), unit(v)
    c = V(origin)
    pts, uv = [], []
    for i in range(8):
        a = i * pi / 4
        pts.append(c + r * (cos(a) * u + sin(a) * v))
        uv.append((0.5 + 0.37 * cos(a), 0.5 + 0.37 * sin(a)))
    p.face(pts, "fastener", u.cross(v), uv=uv)


def dash_mount(y):
    return 0.754 + (y - 1.40) * 0.32


def upholstery(p, rows, mat, axis):
    # Authored outward normals follow each crease of this concave cushion.
    # Centroid-derived normals would flip the inner walls of its bolsters.
    for j, (aa, bb) in enumerate(zip(rows, rows[1:])):
        for i in range(len(aa)):
            k = (i + 1) % len(aa)
            a, b, c, d = map(V, (aa[i], aa[k], bb[k], bb[i]))
            e = b - a
            n = V((-e.y, e.x, 0)) if axis == "z" else V((-e.z, 0, e.x))
            p.face((a, b, c, d), mat(j, i), n, True)
    n = V((0, 0, 1)) if axis == "z" else V((0, 1, 0))
    p.face(rows[0], mat(0, 0), -n)
    p.face(rows[-1], mat(len(rows) - 2, 0), n)


def dashboard(p, lod):
    near = lod == 0
    fascia(p, lod)
    # Sections across the truck are swept from the end vent to the printed
    # centre bank and on to the column landing beneath the moulded upper dash.
    stations = (
        (-1.027, 0.013),
        (-0.947, 0),
        (-0.316, 0),
        (-0.270, 0.086),
        (0.219, 0.086),
        (0.273, 0.132),
        (0.747, 0.132),
        (0.784, 0.010),
        (0.950, 0.010),
        (1.026, 0.026),
    )
    stack = []
    for x, retreat in stations:
        end = abs(x) > 0.98
        dy = -0.027 if end else 0
        z0 = dash_mount(1.314) + retreat
        stack.append(
            [
                (x, 1.234 + dy, z0 + 0.079),
                (x, 1.263 + dy, z0 + 0.013),
                (x, 1.302 + dy, z0),
                (x, 1.525 + dy, dash_mount(1.525) + retreat),
                (x, 1.566 + dy, dash_mount(1.55) + retreat + 0.014),
                (x, 1.613 + dy, dash_mount(1.58) + retreat + 0.055),
                (x, 1.637 + dy, max(0.950, dash_mount(1.58) + retreat + 0.065)),
                (x, 1.645 + dy, 1.024),
                (x, 1.549, 1.105),
                (x, 1.245, 1.061),
            ]
        )
    p.skin(
        stack,
        lambda j, i: (
            "liner" if i in (0, 8, 9) else "cab_enamel" if i in (1, 2) else "dash_pad"
        ),
    )
    if lod == 2:
        return
    face = lambda x, y, zoff=0: (x, y, dash_mount(y) + zoff)
    n = (0, 0.32, -1)
    shell = clipped(-0.797, -0.308, 1.304, 1.456, 0.020)
    trim(p, shell, lambda x, y: face(x, y, -0.009), n, 0.014, "gasket", "liner")
    trim(
        p,
        clipped(-0.790, -0.314, 1.311, 1.449, 0.018),
        lambda x, y: face(x, y, -0.015),
        n,
        0.013,
        "panel_lid",
        "cab_enamel",
    )
    trim(
        p,
        clipped(-0.609, -0.551, 1.406, 1.438, 0.005),
        lambda x, y: face(x, y, -0.022),
        n,
        0.011,
        "graphite",
        "gasket",
    )
    trim(
        p,
        clipped(-0.604, -0.556, 1.418, 1.435, 0.003),
        lambda x, y: face(x, y, -0.029),
        n,
        0.008,
        "edge",
        "steel",
    )
    if near:
        # A lip on the lower edge makes the grab-panel and lid separate pressings.
        p.tube(
            face(-0.727, 1.311, -0.020), face(-0.383, 1.311, -0.020), 0.003, "edge", 6
        )
    # Chamfered ochre grab-rail escutcheon and two bolted baluster feet.
    grab_poly = [
        (-0.814, 1.473),
        (-0.790, 1.528),
        (-0.753, 1.566),
        (-0.353, 1.571),
        (-0.305, 1.535),
        (-0.298, 1.483),
        (-0.329, 1.465),
        (-0.779, 1.464),
    ]
    trim(p, grab_poly, lambda x, y: face(x, y, -0.011), n, 0.018, "cab_enamel", "liner")
    pts = [
        face(-0.747, 1.506, -0.012),
        face(-0.741, 1.514, -0.040),
        face(-0.727, 1.516, -0.074),
        face(-0.390, 1.516, -0.074),
        face(-0.378, 1.514, -0.043),
        face(-0.371, 1.506, -0.012),
    ]
    p.sweep(pts, 0.016, "graphite", 10 if near else 7)
    for x in (-0.745, -0.371):
        trim(
            p,
            clipped(x - 0.026, x + 0.026, 1.484, 1.541, 0.009),
            lambda xx, y: face(xx, y, -0.017),
            n,
            0.013,
            "steel",
            "gasket",
        )
        if near:
            for y in (1.491, 1.533):
                screw(p, face(x, y, -0.019), (1, 0, 0), (0, -1, -0.32), 0.0042)
    # A full shadowed throat behind individual angled vanes keeps the ducts
    # legible from an oblique viewpoint at either front station.
    for x in (-0.916, 0.886):
        off = 0.014 if x > 0 else 0.004
        z = lambda xx, y: face(xx, y, off - 0.017)
        outer = clipped(x - 0.077, x + 0.077, 1.419, 1.525, 0.014)
        inner = clipped(x - 0.065, x + 0.065, 1.431, 1.515, 0.009)
        trim(p, outer, z, n, 0.016, "steel", "graphite")
        trim(
            p,
            inner,
            lambda xx, y: face(xx, y, off - 0.022),
            n,
            0.006,
            "shadow",
            "gasket",
        )
        for y in (1.445, 1.469, 1.492):
            blade = [
                (x - 0.058, y - 0.003),
                (x + 0.058, y - 0.003),
                (x + 0.055, y + 0.002),
                (x - 0.055, y + 0.002),
            ]
            trim(
                p,
                blade,
                lambda xx, h: face(xx, h, off - 0.028),
                n,
                0.008,
                "edge",
                "graphite",
            )
        if near:
            trim(
                p,
                clipped(x - 0.015, x + 0.018, 1.461, 1.475, 0.003),
                lambda xx, h: face(xx, h, off - 0.033),
                n,
                0.009,
                "graphite",
                "steel",
            )
    if near:
        for x in (-0.990, -0.814, -0.302, 0.981):
            for y in (1.319, 1.512):
                screw(
                    p,
                    face(x, y, -0.012 if x < 0.92 else 0.004),
                    (1, 0, 0),
                    (0, -1, -0.32),
                    0.0065,
                )


def _footwell(p, side):
    # Pressed into the firewall only between the tunnel and the wheel housing.
    # Each station pairs the height/forward position on the old outer flange
    # with the position in the new well. Both crowns meet the original pan.
    sections = (
        # flange y,z       inner y,z
        (1.016, 0.303,     1.016, 0.303),
        (1.026, 0.568,     1.022, 0.568),
        (1.065, 0.740,     1.026, 0.805),
        (1.149, 0.876,     1.034, 0.919),
        (1.1582, 0.88044,   1.041, 0.951),
        (1.174, 0.875 + 0.037 * 0.081 / 0.316, 1.058, 0.985),
        (1.205, 0.875 + (1.205 - 1.137) * 0.081 / 0.316, 1.102, 1.047),
        (1.240, 0.875 + (1.240 - 1.137) * 0.081 / 0.316, 1.169, 1.087),
        (1.279, 0.875 + (1.279 - 1.137) * 0.081 / 0.316, 1.231, 1.100),
        (1.331, 0.875 + (1.331 - 1.137) * 0.081 / 0.316, 1.277, 1.066),
        (1.453, 0.956,     1.453, 0.956),
    )
    # Short convex flanges turn into inward-facing cheek walls and a broad,
    # shallow trough. The cabin, not the tyre liner behind it, closes the well.
    cross = ((0.185, 0), (0.218, 0.09), (0.269, 0.88), (0.294, 1),
             (0.742, 1), (0.764, 0.90), (0.846, 0.10), (0.887, 0))
    rows = []
    for y, z, iy, iz in sections:
        if side < 0:
            # The passenger's soles rest on a continuous inclined toe board
            # in the same plane as the driver's pedal pads, with room for shoes.
            iz = min(iz, 0.965 + 0.9 * (iy - 1.154))
        row = [(side * x, y + t * (iy - y), z + t * (iz - z)) for x, t in cross]
        rows.append(row if side > 0 else row[::-1])
    for j, (a, b) in enumerate(zip(rows, rows[1:])):
        for i in range(len(cross) - 1):
            # Cross products follow the floor upward, then the firewall toward
            # the driver, finally down the recessed return under the dash.
            q = (a[i], a[i + 1], b[i + 1], b[i])
            normal = (V(b[i]) - V(a[i])).cross(V(a[i + 1]) - V(a[i]))
            p.face(q, "liner" if j < 6 else "dash_pad", normal)


def _pedals(p, lod):
    # Physical pad faces measured in chassis space. Their upper edges tip into
    # the well; the two small rockers run from their backs to the toe board.
    rise = 0.9  # z per unit y, a 48-degree face above the level heel mat
    normal = (0, rise, -1)
    for x, cy, width, face_length in (
        (0.483, 1.155, 0.106, 0.112),  # brake
        (0.666, 1.153, 0.070, 0.155),  # accelerator
    ):
        half_height = 0.5 * face_length / (1 + rise * rise) ** 0.5
        pad = clipped(x - width / 2, x + width / 2, cy - half_height, cy + half_height, 0.008)
        trim(
            p, pad, lambda xx, y: (xx, y, 0.953 + rise * (y - cy)),
            normal, 0.014, "mat_ribs", "graphite",
        )
        if lod == 0:
            p.sweep(((x, cy + 0.008, 0.970), (x, 1.180, 1.022),
                     (x, 1.219, 1.057), (x, 1.225, 1.100)), 0.011, "steel", 8)


def cabin_tub(p, lod):
    # Old production tread plate is retained under this continuous pan.
    # Vertical toe-board, end caps and outer kick panels overlap by 8â€“18 mm.
    pan = [
        (-0.655, 0.968, 1.015),
        (-0.423, 0.987, 1.014),
        (0.303, 1.003, 1.016),
        (0.568, 1.007, 1.026),
        (0.740, 1.003, 1.065),
        (0.876, 0.980, 1.149),
        (0.944, 0.960, 1.290),
    ]
    for (za, wa, ya), (zb, wb, yb) in zip(pan, pan[1:]):
        # Retain the tunnel and door returns around the two pressed footwells.
        spans = ((-wa, wa, -wb, wb),) if zb <= 0.303 else (
            (-wa, -0.887, -wb, -0.887), (-0.185, 0.185, -0.185, 0.185), (0.887, wa, 0.887, wb)
        )
        for la, ra, lb, rb in spans:
            p.face(
                [(la, ya, za), (ra, ya, za), (rb, yb, zb), (lb, yb, zb)],
                "liner", (0, 1, -0.3),
            )
        for s in (-1, 1):
            # The inward face is visible from the seat and closes the line to
            # front wheels at full lock. The folded lower return faces outward.
            p.face(
                [
                    (s * wa, ya - 0.035, za),
                    (s * wb, yb - 0.035, zb),
                    (s * (wb + 0.015), 1.377, zb),
                    (s * (wa + 0.015), 1.377, za),
                ],
                "dash_pad",
                (-s, 0.05, 0),
            )
    for la, ra, lb, rb in ((-0.978, -0.887, -0.970, -0.887),
                           (-0.185, 0.185, -0.185, 0.185),
                           (0.887, 0.978, 0.887, 0.970)):
        p.face(
            [(la, 1.137, 0.875), (ra, 1.137, 0.875),
             (rb, 1.453, 0.956), (lb, 1.453, 0.956)],
            "dash_pad", (0, 0.24, -1),
        )
    for side in (-1, 1):
        _footwell(p, side)
    p.face(
        [
            (-0.970, 1.443, 0.949),
            (0.970, 1.443, 0.949),
            (0.981, 1.510, 0.988),
            (-0.981, 1.510, 0.988),
        ],
        "liner",
        (0, 0.24, -1),
    )
    if lod == 2:
        return
    for s in (-1, 1):
        # Rubber mat with a raised heel rim, sloping up the toe-board.
        rows = []
        mat_stations = (
            (-0.189, 0.271, 1.021),
            (-0.135, 0.297, 1.022),
            (0.289, 0.295, 1.024),
            (0.550, 0.272, 1.028), (0.716, 0.240, 1.030),
            (0.832, 0.221, 1.033),
        )
        if s > 0:
            mat_stations += ((0.901, 0.205, 1.040),)
        else:
            # Carry the rubber up the passenger toe board to support both feet.
            mat_stations += ((0.854, 0.205, 1.040), (0.912, 0.202, 1.106),
                             (1.016, 0.198, 1.222))
        for z, w, h in mat_stations:
            cx = s * 0.548
            if z > 0.289:
                cx -= s * 0.028 * min(1.0, (z - 0.289) / 0.427)
            rows.append(
                [
                    (cx - w, h + 0.003, z),
                    (cx - w + 0.013, h + 0.011, z),
                    (cx - w + 0.032, h + 0.004, z),
                    (cx + w - 0.032, h + 0.004, z),
                    (cx + w - 0.013, h + 0.011, z),
                    (cx + w, h + 0.003, z),
                ]
            )
        for a, b in zip(rows, rows[1:]):
            for i in range(len(a) - 1):
                quad = [a[i], a[i + 1], b[i + 1], b[i]]
                uv = [
                    (
                        0.045 if k in (0, 3) else 0.955,
                        0.04 + 0.92 * (q[2] + 0.189) / (mat_stations[-1][0] + 0.189),
                    )
                    for k, q in enumerate(quad)
                ]
                p.face(
                    quad,
                    "mat_ribs" if i == 2 else "rubber",
                    (0, 1, 0),
                    uv=uv if i == 2 else None,
                )
    _pedals(p, lod)


# Both front buckets share the same rail position and cushion height.
CAB_SEAT_TRAVEL = 0.235
CAB_SEAT_HEIGHT_OFFSET = -0.045


def _seat_runners(p, cx, travel, drop):
    # Stamped channels support the bucket on the existing sloping cabin floor.
    # The longer floor flanges sit below the rubber mat. Their top lands meet
    # the underside of the cushion at the same rail stations.
    for x in (cx - 0.174, cx + 0.174):
        rows = []
        stations = (
            (-0.243, 1.012, 1.118),
            (-0.160, 1.013, 1.126),
            (0.068, 1.017, 1.126),
            (0.157, 1.021, 1.123),
        )
        for z, floor, pan in stations:
            top = pan + drop
            rows.append(
                [
                    (x - 0.023, floor),
                    (x - 0.023, floor + 0.007),
                    (x - 0.015, floor + 0.010),
                    (x - 0.015, top - 0.006),
                    (x - 0.020, top - 0.004),
                    (x - 0.020, top),
                    (x + 0.020, top),
                    (x + 0.020, top - 0.004),
                    (x + 0.015, top - 0.006),
                    (x + 0.015, floor + 0.010),
                    (x + 0.023, floor + 0.007),
                    (x + 0.023, floor),
                ]
            )
        p.section([z + travel for z, floor, pan in stations], rows, "graphite")


def _lumbar_crown(across, depth):
    # The broad centre upholstery supports the reclined lower spine. Blend
    # into the existing bolster before reaching the moulded bucket edge.
    return depth * min(1.0, max(0.0, (0.79 - abs(across)) / 0.31))


def seat(p, s, lod):
    cx = s * 0.511
    travel = CAB_SEAT_TRAVEL
    drop = CAB_SEAT_HEIGHT_OFFSET
    original_height = p.height_offset
    p.height_offset += drop
    near = lod == 0
    if lod > 0:
        # Further away the one-sided tinted glass screens the cabin. Use closed
        # low-detail forms for the seat outline as viewed through the apertures.
        rows = []
        for z, w, h in (
            (-0.309, 0.232, 1.201),
            (-0.227, 0.282, 1.249),
            (0.131, 0.270, 1.243),
            (0.248, 0.198, 1.200),
        ):
            rows.append(
                [
                    (cx - w, h - 0.089),
                    (cx - w, h - 0.023),
                    (cx - w * 0.80, h),
                    (cx - w * 0.55, h - 0.018),
                    (cx + w * 0.55, h - 0.018),
                    (cx + w * 0.80, h),
                    (cx + w, h - 0.023),
                    (cx + w, h - 0.089),
                ]
            )
        p.section(
            [z + travel for z in (-0.309, -0.227, 0.131, 0.248)],
            rows,
            lambda j, i: "bucket_weave" if i == 3 else "bucket_vinyl",
        )
        rows = []
        back_stations = [
            (1.192, 0.227, -0.200, 0.020), (1.304, 0.275, -0.221, 0.042),
            (1.407, 0.268, -0.249, 0.052), (1.549, 0.245, -0.276, 0.015),
            (1.666, 0.146, -0.307, 0.000),
        ]
        for y, w, z, crown in back_stations:
            rows.append(
                [
                    (cx + w * x, y, z + travel + dz +
                     (_lumbar_crown(x, crown) if dz >= 0 else 0.0))
                    for x, dz in (
                        (-1, 0),
                        (-0.8, 0.059),
                        (-0.5, 0.010),
                        (0.5, 0.010),
                        (0.8, 0.059),
                        (1, 0),
                        (0.89, -0.051),
                        (-0.89, -0.051),
                    )
                ]
            )
        upholstery(
            p, rows, lambda j, i: "bucket_weave" if i == 2 else "bucket_vinyl", "y"
        )
        heads = []
        for y, w, z in (
            (1.683, 0.117, -0.313),
            (1.734, 0.148, -0.324),
            (1.857, 0.113, -0.346),
        ):
            heads.append(
                [
                    (cx + k * w, y, z + travel + dz)
                    for k, dz in (
                        (-0.8, 0.042),
                        (0.8, 0.042),
                        (1, 0),
                        (0.8, -0.047),
                        (-0.8, -0.047),
                        (-1, 0),
                    )
                ]
            )
        upholstery(
            p, heads, lambda j, i: "bucket_weave" if i == 0 else "bucket_vinyl", "y"
        )
        p.height_offset = original_height
        return
    p.height_offset = original_height
    _seat_runners(p, cx, travel, drop)
    p.height_offset += drop
    # One shell per cushion, shaped across the thighs and relieved at the
    # centre. Material boundaries follow seams rather than individual blocks.
    rows = []
    for z, w, base, blend in (
        (-0.326, 0.226, 1.188, 0.38),
        (-0.287, 0.264, 1.208, 0.84),
        (-0.160, 0.286, 1.225, 1.0),
        (0.071, 0.278, 1.225, 1.0),
        (0.181, 0.260, 1.221, 0.89),
        (0.235, 0.223, 1.207, 0.50),
        (0.257, 0.185, 1.184, 0.16),
    ):
        # Taper the pan at its forward overhang, where the toe-board rises.
        # The seated surface and the bolsters keep their original profiles.
        nose_fold = min(1.0, max(0.0, (z - 0.166) / 0.091))
        underside = base - 0.100 + 0.032 * nose_fold
        yz = [
            (-1, base - 0.051),
            (-0.94, base + 0.006),
            (-0.81, base + 0.037 * blend),
            (-0.65, base + 0.024 * blend),
            (-0.57, base + 0.000),
            (-0.49, base - 0.005),
            (0.49, base - 0.005),
            (0.57, base),
            (0.65, base + 0.024 * blend),
            (0.81, base + 0.037 * blend),
            (0.94, base + 0.006),
            (1, base - 0.051),
            (0.90, underside),
            (-0.90, underside),
        ]
        rows.append([(cx + x * w, y, z + travel) for x, y in yz])
    upholstery(
        p, rows, lambda j, i: "bucket_weave" if i in (4, 5, 6) else "bucket_vinyl", "z"
    )
    # Backrest splays at the base, narrows at the shoulder and inclines behind
    # the hips. Its two pale inserts share a seam channel and a darker wrap.
    backs = []
    for y, w, z, bulge, crown in (
        (1.183, 0.217, -0.207, 0.048, 0.016),
        (1.261, 0.265, -0.216, 0.085, 0.035),
        (1.407, 0.273, -0.252, 0.078, 0.052),
        (1.564, 0.249, -0.280, 0.067, 0.014),
        (1.643, 0.187, -0.299, 0.045, 0.000),
        (1.669, 0.140, -0.302, 0.024, 0.000),
    ):
        profile = [
            (-1, 0.005),
            (-0.95, bulge * 0.65),
            (-0.77, bulge),
            (-0.65, bulge * 0.90),
            (-0.54, 0.015),
            (-0.47, 0.009),
            (0.47, 0.009),
            (0.54, 0.015),
            (0.65, bulge * 0.90),
            (0.77, bulge),
            (0.95, bulge * 0.65),
            (1, 0.005),
            (0.93, -0.054),
            (-0.93, -0.054),
        ]
        backs.append([
            (cx + k * w, y, z + travel + dz +
             (_lumbar_crown(k, crown) if dz >= 0 else 0.0))
            for k, dz in profile
        ])
    upholstery(
        p, backs, lambda j, i: "bucket_weave" if i in (4, 5, 6) else "bucket_vinyl", "y"
    )
    for xx in (cx - 0.086, cx + 0.086):
        p.tube(
            (xx, 1.649, -0.303 + travel),
            (xx, 1.732, -0.325 + travel),
            0.009,
            "steel",
            7,
        )
    head = []
    for y, w, z, d in (
        (1.684, 0.117, -0.311, 0.045),
        (1.704, 0.147, -0.320, 0.062),
        (1.802, 0.148, -0.341, 0.062),
        (1.849, 0.130, -0.351, 0.050),
        (1.865, 0.097, -0.350, 0.034),
    ):
        head.append(
            [
                (cx + w * k, y, z + travel + d * f)
                for k, f in (
                    (-0.79, 1),
                    (0.79, 1),
                    (0.99, 0.68),
                    (1, -0.62),
                    (0.82, -1),
                    (-0.82, -1),
                    (-1, -0.62),
                    (-0.99, 0.68),
                )
            ]
        )
    upholstery(p, head, lambda j, i: "bucket_weave" if i == 0 else "bucket_vinyl", "y")
    if near:
        for idx in (3, 8):
            p.sweep(
                [V(row[idx]) + V((0, 0.001, 0)) for row in rows[1:-1]],
                0.0023,
                "belt_web",
                6,
            )
            p.sweep(
                [V(row[idx]) + V((0, 0, 0.001)) for row in backs], 0.0023, "belt_web", 6
            )
        # The central quilting follows the real centre surfaces.
        for a, b in ((rows[1], rows[2]), (rows[2], rows[3]), (rows[3], rows[4])):
            a = V(a[5]).lerp(V(b[5]), 0.68)
            p.sweep(
                [
                    (a.x, a.y + 0.001, a.z),
                    (cx, a.y + 0.001, a.z + 0.001),
                    (2 * cx - a.x, a.y + 0.001, a.z),
                ],
                0.0015,
                "belt_web",
                5,
            )
        for a, b in zip(backs[1:4], backs[2:5]):
            a = V(a[5]).lerp(V(b[5]), 0.68)
            p.sweep(
                [
                    (a.x, a.y, a.z + 0.001),
                    (cx, a.y + 0.001, a.z + 0.001),
                    (2 * cx - a.x, a.y, a.z + 0.001),
                ],
                0.0015,
                "belt_web",
                5,
            )
    p.height_offset = original_height


def door(p, s, lod):
    # Door card and reveal back each other all the way from sill to window
    # ledge. x decreases towards the cabin as the pressed card stands proud.
    panels = []
    for y, x, z0, z1 in (
        (0.999, 0.981, -0.541, 0.695),
        (1.034, 1.007, -0.574, 0.727),
        (1.186, 1.004, -0.590, 0.806),
        (1.488, 1.001, -0.574, 0.881),
        (1.672, 1.000, -0.535, 0.908),
        (1.700, 1.020, -0.529, 0.912),
        (1.740, 1.032, -0.531, 0.922),
    ):
        panels.append(
            [
                (s * x, y, z0),
                (s * x, y, z1),
                (s * (x + 0.047), y, z1),
                (s * (x + 0.047), y, z0),
            ]
        )
    p.skin(panels, lambda j, i: "cab_enamel" if i == 0 and j < 4 else "dash_pad")

    def side(z, y, d=0.0):
        return (s * (0.989 - d), y, z)

    def card(poly, d, depth, mat, edge):
        trim(p, poly, lambda z, y: side(z, y, d), (-s, 0, 0), depth, mat, edge)

    if lod == 2:
        return
    card(
        [
            (-0.528, 1.075),
            (0.655, 1.075),
            (0.797, 1.210),
            (0.841, 1.536),
            (0.777, 1.632),
            (-0.465, 1.637),
            (-0.537, 1.585),
        ],
        0,
        0.025,
        "door_press",
        "graphite",
    )
    card(
        [
            (-0.420, 1.532),
            (-0.370, 1.600),
            (0.228, 1.600),
            (0.310, 1.536),
            (0.258, 1.407),
            (-0.387, 1.409),
        ],
        0.007,
        0.014,
        "cab_enamel",
        "liner",
    )
    # Padded armrest, with an undercut that can be seen from either front seat.
    outline = [
        (-0.418, 1.397),
        (-0.386, 1.422),
        (0.156, 1.436),
        (0.236, 1.407),
        (0.208, 1.360),
        (-0.371, 1.328),
        (-0.418, 1.348),
    ]
    # Round over the pull's upper corners toward its broad stitched pad.
    outer = [(z, y) for z, y in outline]
    center_z = sum(z for z, y in outer) / len(outer)
    center_y = sum(y for z, y in outer) / len(outer)
    shells = []
    for depth, sz, sy in (
        (0.007, 0.99, 0.91),
        (0.034, 1, 1),
        (0.071, 0.995, 0.98),
        (0.078, 0.975, 0.83),
    ):
        shells.append(
            [
                side(
                    center_z + (z - center_z) * sz,
                    center_y + (y - center_y) * sy,
                    depth,
                )
                for z, y in outer
            ]
        )
    p.skin(shells, lambda j, i: "bucket_vinyl" if j < 2 else "dash_pad")
    card(
        [(-0.354, 1.339), (-0.219, 1.354), (-0.178, 1.311), (-0.317, 1.293)],
        0.034,
        0.043,
        "graphite",
        "liner",
    )
    # Latch housing sits in its own dark stamped cup ahead of the arm pad.
    card(
        clipped(0.307, 0.549, 1.474, 1.586, 0.023), 0.012, 0.014, "cab_enamel", "gasket"
    )
    card(clipped(0.324, 0.533, 1.489, 1.575, 0.015), 0.018, 0.008, "shadow", "liner")
    handle = [
        side(0.349, 1.522, 0.029),
        side(0.359, 1.537, 0.044),
        side(0.461, 1.540, 0.053),
        side(0.483, 1.551, 0.031),
    ]
    p.sweep(handle, 0.0105, "steel", 8 if lod == 0 else 6)
    for z in (0.295, 0.540):
        card(
            clipped(z - 0.017, z + 0.017, 1.125, 1.348, 0.007),
            0.019,
            0.016,
            "graphite",
            "gasket",
        )
    card(
        clipped(0.250, 0.651, 1.126, 1.324, 0.014),
        0.022,
        0.019,
        "cargo_net",
        "bucket_vinyl",
    )
    card(
        clipped(0.244, 0.653, 1.313, 1.336, 0.006),
        0.030,
        0.020,
        "bucket_vinyl",
        "graphite",
    )
    if lod == 0:
        for z, y in (
            (-0.489, 1.589),
            (-0.460, 1.133),
            (0.732, 1.569),
            (0.696, 1.179),
            (0.312, 1.567),
            (0.549, 1.497),
            (0.277, 1.307),
            (0.618, 1.145),
        ):
            screw(p, side(z, y, 0.028), (0, 0, -s), (0, -1, 0), 0.0065)


def console_switch_well(p, lod, rear):
    # The far edge of this opening is also the fold into the grapple plate.
    left, right, aft, nose = SWITCH_WELL
    corner = PLATE_CORNER
    low, high = rear[-1][0], rear[0][0]

    def point(x, z, depth=0):
        return (x, DECK_HEIGHT - depth, z)

    def olive(points):
        uv = [((z - rear[0][2]) / (nose - rear[0][2]), (x - low) / (high - low))
              for x, _, z in points]
        p.face(points, "cab_enamel", CONSOLE_NORMAL, uv=uv)

    outer = clipped(left, right, aft, nose, corner)
    rim = [point(x, aft) for x in (low, left + corner, right - corner, high)]
    loop = list(reversed(rear)) + list(reversed(rim))
    center = point((low + high) * .5, (rear[0][2] + aft) * .5)
    for a, b in zip(loop, loop[1:] + loop[:1]):
        olive([center, a, b])

    # Trace the two longitudinal sides and their clipped corners.
    for edge, side in ((low, (0, 7, 6, 5)), (high, (1, 2, 3, 4))):
        for i, j in zip(side, side[1:]):
            a, b = outer[i], outer[j]
            olive([point(edge, a[1]), point(*a), point(*b), point(edge, b[1])])

    def ring(inset, depth):
        shape = clipped(
            left + inset, right - inset, aft + inset, nose - inset, corner - 0.5 * inset
        )
        return [point(x, z, depth) for x, z in shape]

    lip = [point(x, z) for x, z in outer]
    seam = ring(0.0035, PLATE_RECESS + 0.0006)
    plate = ring(0.0050, PLATE_RECESS)
    for a, b, mat in ((lip, seam, "cab_enamel"), (seam, plate, "gasket")):
        for i in range(len(a)):
            j = (i + 1) % len(a)
            p.face([a[i], a[j], b[j], b[i]], mat, CONSOLE_NORMAL)
    p.face(plate, "graphite", CONSOLE_NORMAL)

    if lod == 0:
        for x in (left + 0.014, right - 0.014):
            for z in (aft + 0.014, nose - 0.014):
                screw(
                    p, point(x, z, PLATE_RECESS - 0.0005),
                    CONSOLE_ACROSS, CONSOLE_FORWARD, 0.0044,
                )


def tunnel(p, lod):
    # The rear saddle carries the recessed lever. The switches sit in the forward deck.
    stations = [
        (-0.323, 0.154, 1.293, 0),
        (-0.296, 0.185, 1.325, 0),
        (-0.173, 0.198, 1.329, 0),
    ]
    for z, depth in (
        (-0.151, 0),
        (-0.061, 0),
        (-0.048, 0.031),
        (-0.027, 0.065),
        (0.008, 0.074),
        (0.222, 0.054),
        (0.287, 0.046),
        (0.307, 0.025),
        (RUN_START, 0),
    ):
        stations.append((z, 0.214, DECK_HEIGHT, depth))

    switch_span = len(stations) - 1
    ramp_end = FOLD_Z + GRAPPLE_AXIS.z * RAMP_LENGTH
    ramp_height = DECK_HEIGHT + GRAPPLE_AXIS.y * RAMP_LENGTH
    sill = console_join(0)
    # Both outside walls and their chamfered top edges rise with the ramp.
    # Its short charcoal return eases into the existing crash pad's lower edge.
    stations.extend((
        (FOLD_Z, .214, DECK_HEIGHT, 0),
        (ramp_end, .214, ramp_height, 0),
        (ramp_end + .010, .214, ramp_height + .007, 0),
        (sill.z, .214, sill.y, 0),
        (.906, .214, sill.y + .012, 0),
    ))
    def crown(section, x, drop=0):
        z, _, h, _ = section
        if z == sill.z:
            edge = console_join(x)
            return (x, edge.y - drop, edge.z)
        return (x, h - drop, z)

    rows = []
    for section in stations:
        z, w, h, depth = section
        land = w - (0.014 if z > -0.16 else 0.023)

        def deck(x, drop=0):
            return crown(section, x, drop)

        # These four rails make a real tapered opening along the driver's edge.
        left = (BRAKE.x - 0.039) * land / 0.200
        right = (BRAKE.x + 0.039) * land / 0.200
        rows.append(
            [
                (-w + 0.016, 1.008, z),
                (w - 0.016, 1.008, z),
                (w, 1.026, z),
                deck(w - 0.005, 0.018),
                deck(land),
                deck(right),
                deck(right - 0.009, depth),
                deck(left + 0.009, depth),
                deck(left),
                deck(-land),
                deck(-w + 0.005, 0.018),
                (-w, 1.026, z),
            ]
        )
    normals = [
        (0, -1, 0),
        (1, -0.4, 0),
        (1, 0, 0),
        (1, 1, 0),
        (0, 1, 0),
        (-0.7, 1, 0),
        (0, 1, 0),
        (0.7, 1, 0),
        (0, 1, 0),
        (-1, 1, 0),
        (-1, 0, 0),
        (-1, -0.4, 0),
    ]
    for n, (a, b) in enumerate(zip(rows, rows[1:])):
        trough = stations[n][3] or stations[n + 1][3]
        for j, normal in enumerate(normals):
            if n >= switch_span and 4 <= j <= 8:
                continue  # The two openings and the return share these edges below.
            k = (j + 1) % len(a)
            mat = (
                "liner"
                if j in (0, 1, 11)
                else (
                    "rubber"
                    if trough and j == 6
                    else "graphite" if trough and j in (5, 7) else "cab_enamel"
                )
            )
            if n >= switch_span + 2 and j in (3, 9):
                mat = "dash_pad"
            p.face((a[j], a[k], b[k], b[j]), mat, normal)
    # Each end is convex with a straight deck. Use its corner outline for the cap.
    for row, normal in ((rows[0], (0, 0, -1)), (rows[-1], (0, 0, 1))):
        p.face([row[k] for k in (0, 1, 2, 3, 4, 9, 10, 11)], "cab_enamel", normal)

    rear = rows[switch_span][4:10]
    console_switch_well(p, lod, rear)
    left, right = rear[-1][0], rear[0][0]
    console_face(p, lod, left, right)

    # At the upper end, stitch to the same corner positions as the plate.
    # Unlike a cap on a pod, this return spans the whole console width.
    xs = [left, SWITCH_WELL[0] + PLATE_CORNER, SWITCH_WELL[1] - PLATE_CORNER, right]
    for index in range(switch_span + 2, len(stations) - 1):
        a, b = stations[index:index+2]
        for x0, x1 in zip(xs, xs[1:]):
            # Introduce the instrument sill's existing change of direction
            # in the return, without dividing the straight plate edge below.
            cuts = [x0, x1]
            if x0 < CLUSTER_LEFT < x1:
                cuts.insert(1, CLUSTER_LEFT)
            if len(cuts) == 3 and index == switch_span + 2:
                middle = crown(b, CLUSTER_LEFT)
                p.face((crown(a, x0), crown(a, x1), middle), "dash_pad", (0, 1, -.4))
                p.face((crown(a, x0), middle, crown(b, x0)), "dash_pad", (0, 1, -.4))
                p.face((crown(a, x1), crown(b, x1), middle), "dash_pad", (0, 1, -.4))
            else:
                for lo, hi in zip(cuts, cuts[1:]):
                    face = (crown(a, lo), crown(a, hi), crown(b, hi), crown(b, lo))
                    p.face(face, "dash_pad", (0, 1, -.4))

    # A low saddle encloses the fixed hinge and leaves the rotating link clear.
    # The donor clevis is inside the channel. Its two flush ends read as pivot caps.
    for s in (-1, 1):
        x = BRAKE.x + s * 0.027
        cheek = [
            (-0.034, -0.034),
            (-0.033, 0),
            (-0.018, 0.021),
            (0.009, 0.028),
            (0.027, 0.019),
            (0.060, -0.020),
            (0.070, -0.036),
        ]
        p.plaque(
            [(x, BRAKE.y + dy, BRAKE.z + dz) for dz, dy in cheek],
            (s, 0, 0),
            0.006,
            "graphite",
            "rubber",
        )
        if lod == 0:
            p.tube(
                (x, BRAKE.y, BRAKE.z),
                (x + s * 0.0025, BRAKE.y, BRAKE.z),
                0.011,
                "steel",
                10,
            )
    pad = clipped(-0.142, 0.150, -0.302, -0.157, 0.021)
    p.skin(
        [
            [(x, 1.320, z) for x, z in pad],
            [(x, 1.337, z) for x, z in pad],
            [(x * 0.972, 1.354, -0.230 + (z + 0.230) * 0.938) for x, z in pad],
        ],
        lambda j, k: "rubber" if j == 0 else "bucket_vinyl",
    )
    if lod == 0:
        p.sweep(
            [(x * 0.977, 1.350, -0.230 + (z + 0.230) * 0.951) for x, z in pad],
            0.0015,
            "belt_web",
            5,
            True,
        )


def rear_storage(p, lod):
    # A stationary two-bay cabinet lies behind the seat runners and below
    # the backlight. Its lids are fixed cosmetic assemblies.
    # Each bay reaches under its seatback. A shallow central setback leaves
    # the end of the console and its pad clear between the two compartments.
    for side in (-1, 1):

        def outline(inset):
            return [
                (side * x, z)
                for x, z in (
                    (0.003 + inset, -0.612 + inset),
                    (0.025 + inset, -0.632 + inset),
                    (0.808 - inset, -0.632 + inset),
                    (0.855 - inset, -0.585 + inset),
                    (0.855 - inset, -0.206 - inset),
                    (0.814 - inset, -0.165 - inset),
                    (0.278 + inset, -0.165 - inset),
                    (0.244 + inset, -0.188 - inset),
                    (0.211 + inset, -0.326 - inset),
                    (0.192 + inset, -0.345 - inset),
                    (0.024 + inset, -0.345 - inset),
                    (0.003 + inset, -0.365 - inset),
                )
            ]

        def shell(layers, face_finish, edge_finish):
            rings = [(y, outline(inset)) for y, inset in layers]
            for (y0, r0), (y1, r1) in zip(rings, rings[1:]):
                for j, (x0, z0) in enumerate(r0):
                    k = (j + 1) % len(r0)
                    x1, z1 = r0[k]
                    p.face(
                        [
                            (x0, y0, z0),
                            (x1, y0, z1),
                            (r1[k][0], y1, r1[k][1]),
                            (r1[j][0], y1, r1[j][1]),
                        ],
                        edge_finish,
                        (side * (z1 - z0), 0, side * (x0 - x1)),
                    )
            for (y, ring), normal in ((rings[0], -1), (rings[-1], 1)):
                p.face([(x, y, z) for x, z in ring], face_finish, (0, normal, 0))

        shell(
            [(1.017, 0.015), (1.045, 0), (1.303, 0), (1.322, 0.006)],
            "cab_enamel",
            "cab_enamel",
        )
        shell([(1.319, 0.012), (1.331, 0.012)], "graphite", "gasket")
        shell([(1.328, 0.019), (1.335, 0.019)], "dash_pad", "graphite")
        xc = side * 0.536
        if lod < 2:
            trim(
                p,
                clipped(-0.052, 0.052, -0.292, -0.229, 0.007),
                lambda x, z: (xc + x, 1.337, z),
                (0, 1, 0),
                0.005,
                "steel",
                "gasket",
            )
            trim(
                p,
                clipped(-0.043, 0.043, -0.284, -0.236, 0.005),
                lambda x, z: (xc + x, 1.3385, z),
                (0, 1, 0),
                0.003,
                "shadow",
                "liner",
            )
            p.block((xc, 1.342, -0.246), (0.079, 0.008, 0.011), "edge", 0.002)
        if lod == 0:
            for x, z in (
                (0.052, -0.577),
                (0.786, -0.577),
                (0.775, -0.225),
                (0.285, -0.232),
                (0.058, -0.394),
            ):
                screw(p, (side * x, 1.3358, z), (1, 0, 0), (0, 0, -1), 0.0046)

    if lod == 2:
        return
    # The mounting rail sits on the sloping rear bulkhead below the glass.
    p.block((0, 1.519, -0.632), (0.827, 0.057, 0.039), "graphite", 0.008)
    for side in (-1, 1):
        cx = side * 0.178
        # Tucked gussets, a rolled flap and central web keeper give the pouches
        # depth without any separate cloth renderers or moving parts.
        rows = []
        for y, w, z0, z1, k in (
            (1.413, 0.109, -0.621, -0.557, 0.014),
            (1.424, 0.131, -0.630, -0.538, 0.019),
            (1.520, 0.137, -0.630, -0.527, 0.016),
            (1.573, 0.130, -0.627, -0.536, 0.020),
            (1.593, 0.110, -0.613, -0.545, 0.013),
        ):
            rows.append([(cx + x, y, z) for x, z in clipped(-w, w, z0, z1, k)])
        p.skin(rows, "bucket_weave")
        flap = [
            (-0.126, 1.571, -0.537),
            (-0.131, 1.585, -0.557),
            (-0.122, 1.601, -0.590),
            (-0.114, 1.601, -0.614),
        ]
        for a, b in zip(flap, flap[1:]):
            p.face(
                [
                    (cx + a[0], a[1], a[2]),
                    (cx - a[0], a[1], a[2]),
                    (cx - b[0], b[1], b[2]),
                    (cx + b[0], b[1], b[2]),
                ],
                "bucket_weave",
                (0, 1, 0.6),
            )
        trim(
            p,
            clipped(-0.125, 0.125, 1.497, 1.576, 0.015),
            lambda x, y: (cx + x, y, -0.521 - (y - 1.50) * 0.161),
            (0, 0.16, 1),
            0.009,
            "bucket_weave",
            "panel_lid",
        )
        trim(
            p,
            clipped(-0.015, 0.015, 1.449, 1.538, 0.003),
            lambda x, y: (cx + x, y, -0.517 - (y - 1.50) * 0.12),
            (0, 0.12, 1),
            0.007,
            "belt_web",
            "rubber",
        )
        p.block((cx, 1.502, -0.513), (0.041, 0.025, 0.012), "graphite", 0.004)
        if lod == 0:
            p.block((cx, 1.503, -0.506), (0.025, 0.009, 0.003), "steel", 0.001)


def cabin(lod, p):
    if p.height_offset:
        raise ValueError("Cabin trim expects final chassis coordinates")
    dashboard(p, lod)
    cabin_tub(p, lod)
    tunnel(p, lod)
    from gunner_controls import fittings
    fittings(p, lod)
    rear_storage(p, lod)
    for s in (-1, 1):
        seat(p, s, lod)
        door(p, s, lod)
