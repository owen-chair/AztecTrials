"""One-piece crash pad and instrument well, in Thunder chassis metres."""

from math import cos, radians, sin

from geometry import V

# The physical print remains a separate working instrument. U follows its width,
# V its tilted face. Positive depth is towards the seated operator.
DISPLAY = V((0.510, 1.770, 0.8530))
CLUSTER_LEFT = DISPLAY.x - .410
UP = V((0, cos(radians(22)), sin(radians(22))))
NORMAL = V((0, sin(radians(22)), -cos(radians(22))))
GASKET = (
    (-0.214, -0.0885),
    (0.214, -0.0885),
    (0.2295, -0.074),
    (0.226, 0.065),
    (0.207, 0.0885),
    (-0.207, 0.0885),
    (-0.226, 0.065),
    (-0.2295, -0.074),
)


def on_print(u, v, depth):
    return DISPLAY + V((u, 0, 0)) + UP * v + NORMAL * depth


def ring_section(x, z, boost, level):
    """Height along the scuttle from its rolled inside edge to the glass."""
    low = 1.641 + 0.061 * boost
    top = level
    # The bezel has a nearly horizontal brow which turns down before meeting
    # the fixed lower screen seal. Elsewhere the shelf rises gently forwards.
    rise = max(0, min(1, (level - low) / 0.18))
    return (
        V((x, top, z)),
        V((x, top + 0.006 - 0.003 * rise, z + 0.015)),
        V(
            (
                x,
                (1.659 + 0.073 * boost) * (1 - rise) + (top + 0.001) * rise,
                max(z + 0.037, 0.874),
            )
        ),
        V((x, (1.689 + 0.066 * boost) * (1 - rise) + (top - 0.002) * rise, 0.925)),
        V(
            (
                x,
                (1.721 + 0.048 * boost) * (1 - rise) + (1.791 + 0.014 * boost) * rise,
                0.982,
            )
        ),
        V((x, 1.755 + 0.014 * boost, 1.033)),
        V((x, 1.756 + 0.013 * boost, 1.038)),
        V((x, 1.699, 1.070)),
        V((x, 1.529, 1.054)),
    )


def cushion(x):
    # A thick protective return covers each inner wing below the A-pillar.
    stations = (
        (-1.028, 1.0),
        (-0.971, 1.0),
        (-0.907, 0.99),
        (-0.845, 0.94),
        (-0.764, 0.68),
        (-0.693, 0),
        (0.21, 0),
        (0.755, 0.18),
        (0.792, 0.85),
        (0.844, 0.94),
        (0.906, 0.99),
        (0.970, 1.0),
        (1.028, 1.0),
    )
    for (xa, ca), (xb, cb) in zip(stations, stations[1:]):
        if x <= xb:
            return ca + (cb - ca) * max(0, (x - xa) / (xb - xa))
    return 1.0


def sill(x):
    return V((x, 1.547 + 0.022 * cushion(x), 0.751 + 0.012 * (1 - cushion(x))))


def console_join(x):
    # The actual lower edge runs straight from the cluster's outer corner
    # to its lower opening. Meet that mesh edge on the instrument side too.
    if x <= CLUSTER_LEFT:
        return sill(x)
    opening = DISPLAY.x - .200
    return sill(CLUSTER_LEFT).lerp(sill(opening), (x - CLUSTER_LEFT) / (opening - CLUSTER_LEFT))


def fascia(p, lod):
    cx = DISPLAY.x
    left, right = CLUSTER_LEFT, cx + 0.430
    # The shoulder curves flatten gradually into the brow, and into the long
    # horizontal sections of the adjacent dash. The narrowing at the screen
    # corner is moulded into the shell instead of sitting on a pedestal.
    top_y = DISPLAY.y + 0.0915
    top_z = DISPLAY.z + 0.021
    left_crest, right_crest = cx - 0.218, cx + 0.218

    def low_brow(x):
        return V((x, 1.641 + 0.061 * cushion(x), 0.762 + 0.017 * (1 - cushion(x))))

    def crest(x):
        return V((x, top_y, top_z))

    def shoulder(x):
        outer = left if x < cx else right
        inner = left_crest if x < cx else right_crest
        t = max(0, min(1, (x - outer) / (inner - outer)))
        a = low_brow(outer)
        b = crest(inner)
        # Straight central chamfer between two small eased ends.
        blend = t * t * (3 - 2 * t)
        return V((x, a.y + (b.y - a.y) * blend, a.z + (b.z - a.z) * blend))

    # From the left sill clockwise. Sampling only these two shoulders finely
    # preserves long broad panel planes and the clean chamfered transitions.
    outer0 = [
        sill(cx - 0.200),
        sill(cx + 0.200),
        sill(right),
        low_brow(right),
        crest(right_crest),
        crest(left_crest),
        low_brow(left),
        sill(left),
    ]

    def outer_at(i, t):
        a = outer0[i]
        b = outer0[(i + 1) % 8]
        q = a.lerp(b, t)
        if i == 4:
            q.y += 0.0065 * (4 * t * (1 - t))
        if i in (2, 6) and t > 0:
            q.z -= 0.004
        return shoulder(q.x) if i in (3, 5) else q

    corners = []
    for i in range(8):
        ts = (
            (0.0, 0.13, 0.32, 0.62, 0.86)
            if i in (3, 5) and lod < 2
            else (0.0, 0.27, 0.72)
            if i in (3, 5)
            else (0.0,)
        )
        if i == 4:
            ts = (0.0, 0.2, 0.5, 0.8)
        if i == 2:
            ts = (0.0, 0.26)
        if i == 6:
            ts = (0.0, 0.74)
        for t in ts:
            corners.append((i, t))
    outer = [outer_at(i, t) for i, t in corners]
    outline0 = [(u, v) for u, v in GASKET]

    def rim(widths, heights, depths, top_height=None):
        points = []
        for k, ((u, v), mx, my, d) in enumerate(zip(outline0, widths, heights, depths)):
            q = on_print(u * (1 + mx / 0.2295), v * (1 + my / 0.0885), d)
            if top_height is not None and k in (4, 5):
                q.y = top_height
            points.append(q)
        values = []
        for i, t in corners:
            q = points[i].lerp(points[(i + 1) % 8], t)
            if top_height is not None and i == 4:
                q.y += 0.0048 * 4 * t * (1 - t)
            values.append(q)
        return values

    # The 0.7 mm overlap seats the gasket on a flush matte landing. The deepest end is
    # hidden behind the print; a real closed rear wall masks the footwell even
    # when the parked and live display renderers swap.
    rings = [
        outer,
        # The cheek and chin flare away from the instrument; the top lip
        # extends toward the driver and falls at its outer corners, leaving
        # more of the road visible when the occupant leans down and across.
        rim(
            (0.060, 0.060, 0.061, 0.047, 0.030, 0.030, 0.047, 0.061),
            (0.037, 0.037, 0.026, 0.009, 0.009, 0.009, 0.009, 0.026),
            (0.015, 0.015, 0.017, 0.022, 0.032, 0.032, 0.022, 0.017),
            1.8620,
        ),
        # A broad roll, followed by a shallow moulded return. Only the
        # display's own thin rubber edge is visible at the glass.
        rim(
            (0.020, 0.020, 0.023, 0.020, 0.014, 0.014, 0.020, 0.023),
            (0.012, 0.012, 0.010, 0.006, 0.006, 0.006, 0.006, 0.010),
            (0.008, 0.008, 0.009, 0.012, 0.020, 0.020, 0.012, 0.009),
            1.8570,
        ),
        rim(
            (0.009,) * 8,
            (0.007,) * 8,
            (0.005, 0.005, 0.0055, 0.006, 0.012, 0.012, 0.006, 0.0055),
            1.8550,
        ),
        rim((0.0035,) * 8, (0.0035,) * 8, (0.0004,) * 8),
        rim((-0.0007,) * 8, (-0.00035,) * 8, (-0.0013,) * 8),
        rim((-0.0007,) * 8, (-0.00035,) * 8, (-0.019,) * 8),
    ]
    for j, (a, b) in enumerate(zip(rings, rings[1:])):
        for ix, (i, t) in enumerate(corners):
            k = (ix + 1) % len(a)
            # Walk the closed annulus with a single winding. The surface
            # normal rolls through vertical at the hood and shoulder. A fixed
            # direction there can turn individual sun-facing facets inside-out.
            qu = a[k] - a[ix]
            qv = b[k] - a[ix]
            n = qv.cross(qu)
            material = "dash_pad" if j < 5 else "gasket"
            soften = (j in (0, 1) and i in (3, 5)) or j in (2, 3)
            p.face((a[ix], a[k], b[k], b[ix]), material, n, soften)
    p.face(rings[-1], "shadow", NORMAL)
    # Along the upper silhouette to the windscreen, the same vertices are
    # shared by the front of the binnacle and the top of the dash moulding.
    raised = [
        q for (i, t), q in zip(corners, outer) if i in (3, 4, 5) or (i == 6 and t == 0)
    ]
    raised.sort(key=lambda q: q.x)
    side_xs = [
        -1.028,
        -0.971,
        -0.907,
        -0.845,
        -0.764,
        -0.693,
        -0.315,
        -0.15,
        0.05,
        left,
        right,
        0.906,
        0.970,
        1.028,
    ]
    if lod == 2:
        side_xs = [-1.028, -0.907, -0.764, -0.693, -0.20, left, right, 0.906, 1.028]
    tops = [low_brow(x) for x in side_xs if x < left or x > right] + raised
    tops.sort(key=lambda q: q.x)
    sections = [ring_section(q.x, q.z, cushion(q.x), q.y) for q in tops]
    # With light raking across the shell the lower lip picks up a narrow
    # highlight. Normals stay flat at its deliberate face transitions.
    for j, (a, b) in enumerate(zip(sections, sections[1:])):
        for k, normal in enumerate(
            (
                (0, 0.8, -0.2),
                (0, 1, -0.3),
                (0, 1, -0.2),
                (0, 1, 0.2),
                (0, 1, 0.25),
                (0, 1, 0),
                (0, 0.3, 1),
                (0, 0, 1),
            )
        ):
            p.face(
                (a[k], b[k], b[k + 1], a[k + 1]),
                "dash_pad" if k < 7 else "liner",
                normal,
                0 < k < 4 and left < tops[j].x < right,
            )
        qa, qb = tops[j : j + 2]
        sa, sb = sill(qa.x), sill(qb.x)
        if qb.x <= left + 0.00001 or qa.x >= right - 0.00001:
            # Merge the broad top into the underlying olive fascia. The base
            # rolls slightly inwards, and the surrounding ends remain capped.
            lm = sa.lerp(qa, 0.26)
            lm.z -= 0.004
            rm = sb.lerp(qb, 0.26)
            rm.z -= 0.004
            p.face((sa, sb, rm, lm), "dash_pad", NORMAL)
            p.face((lm, rm, qb, qa), "dash_pad", NORMAL)
    # The front sill and rear return have different section counts. Stitch
    # both actual edge runs in increasing X, so the underside is a single
    # watertight surface with no T junctions below the long shoulders.
    bottom = (
        [sill(q.x) for q in tops if q.x < left - 0.00001]
        + [outer0[i] for i in (7, 0, 1, 2)]
        + [sill(q.x) for q in tops if q.x > right + 0.00001]
    )
    rear = [q[-1] for q in sections]
    i = j = 0
    while i + 1 < len(bottom) or j + 1 < len(rear):
        xf = bottom[i + 1].x if i + 1 < len(bottom) else float("inf")
        xr = rear[j + 1].x if j + 1 < len(rear) else float("inf")
        if abs(xf - xr) < 0.00001:
            p.face(
                (bottom[i], bottom[i + 1], rear[j + 1], rear[j]), "liner", (0, -1, 0)
            )
            i += 1
            j += 1
        elif xf < xr:
            p.face((bottom[i], bottom[i + 1], rear[j]), "liner", (0, -1, 0))
            i += 1
        else:
            p.face((bottom[i], rear[j + 1], rear[j]), "liner", (0, -1, 0))
            j += 1
    for j, s in ((0, -1), (-1, 1)):
        start = sill(tops[j].x)
        lower = start.lerp(tops[j], 0.26)
        lower.z -= 0.004
        p.face((start, lower, *sections[j]), "dash_pad", (s, 0, 0))
    if lod == 0:
        # The upper pad’s two passenger demist slots sit on its sloping shelf.
        for x in (-0.58, -0.27, 0.035):
            for z in (0.988, 1.001):
                zz = (z - 0.982) / 0.051
                h = 1.721 + 0.034 * zz + 0.0015
                u = 0.068
                pts = [
                    (x - u, h, z),
                    (x - u + 0.004, h - 0.0015, z - 0.0025),
                    (x + u - 0.004, h - 0.0015, z - 0.0025),
                    (x + u, h, z),
                    (x + u - 0.004, h + 0.0015, z + 0.0025),
                    (x - u + 0.004, h + 0.0015, z + 0.0025),
                ]
                p.plaque(pts, (0, 1, -0.65), 0.0028, "gasket")
