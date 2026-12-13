"""Coachbuilt cab and open-deck body for the Thunder pickup, in chassis metres."""

from math import sin, cos, pi
from geometry import V, avg
from cowl_cheek import wing_side_x


# Chassis-up offsets for cab attachments and the flat rear passenger platform.
CAB_RISE = 0.190
BED_RISE = 0.130


def _rounded(corners, radius, steps):
    """Trim and round each polygon corner in its own plane."""
    points = [V(corner) for corner in corners]
    outline = []
    for i, current in enumerate(points):
        previous = points[i - 1] - current
        following = points[(i + 1) % len(points)] - current
        cut = min(radius, 0.24 * previous.length, 0.24 * following.length)
        a = current + previous.normalized() * cut
        b = current + following.normalized() * cut
        for j in range(steps + 1):
            t = j / steps
            outline.append((1 - t) ** 2 * a + 2 * (1 - t) * t * current + t * t * b)
    return outline


def _aperture(p, glass, outside, opening, normal, lod, side=False):
    """Flat armour plate, a folded return and a narrow compressible window seal."""
    n = V(normal).normalized()
    opening = [V(v) for v in opening]
    outside = [V(v) for v in outside]
    centre = avg(opening)
    # Straight saw-cut corners with 12Ã¢â‚¬â€œ24 mm diagonal landings, carried all the
    # way into the reveal. The front elevation is a true four-sided trapezoid.
    perimeter = _rounded(outside, 0.021, 1)
    port = _rounded(opening, 0.021 if side else 0.024, 1)
    depth = 0.051 if side else 0.059
    crown = 0.008
    stations = [
        (0.0, 0.0, 1.0, "paint"),
        (0.081, crown, 1.0, "paint"),
        (0.76, crown, 1.0, "paint"),
        (0.891, -0.002, 1.0, "paint"),
        (1.0, -0.032, 1.0, "graphite"),
        (1.0, -0.039, 0.984, "gasket"),
        (1.0, -depth, 0.984, "gasket"),
    ]
    if lod == 1:
        stations = [stations[j] for j in (0, 1, 2, 4, 5, 6)]
    if lod == 2:
        stations = [stations[j] for j in (0, 2, 4, 6)]
    rows = []
    for t, offset, scale, mat in stations:
        ring = [
            a.lerp(centre + (b - centre) * scale, t) + n * offset
            for a, b in zip(perimeter, port)
        ]
        rows.append((ring, mat))
    lip = rows[-1][0]
    back = [q - n * (depth + 0.038) for q in perimeter]
    inside = [q - n * 0.028 for q in lip]
    for i, q in enumerate(outside):
        a, b = perimeter[i * 2 : i * 2 + 2]
        p.face([q, a, b], "paint", n)
    for i in range(len(lip)):
        k = (i + 1) % len(lip)
        for (outer, _), (inner, mat) in zip(rows, rows[1:]):
            radial = centre - (inner[i] + inner[k]) * 0.5
            p.face(
                [outer[i], outer[k], inner[k], inner[i]],
                mat,
                n + radial.normalized() * 0.6,
            )
        p.face(
            [lip[i], lip[k], inside[k], inside[i]],
            "liner",
            centre - (inside[i] + inside[k]) * 0.5,
        )
        # This inward-facing folded surface is visible through the open
        # window treatment. Close the reveal at every LOD.
        p.face([inside[i], inside[k], back[k], back[i]], "liner", -n)
    pane = [centre + 0.994 * (q - centre) - n * (depth + 0.0015) for q in opening]
    glass.face(
        pane, "glass", n, uv=[(0.02, 0.04), (0.98, 0.04), (0.95, 0.97), (0.05, 0.95)]
    )


def _roof(p, lod):
    # High faceted eaves around the glazed cabin and a recessed flat seating
    # plate inside them. The rear centre reaches the original ring footprint;
    # the outer B-pillar ends further forward at a clipped rear corner.
    rows = []
    for w, back, front, y, foreclip, backclip in (
        (0.916, -0.638, 0.601, 2.096, 0.035, 0.185),
        (0.936, -0.644, 0.588, 2.115, 0.039, 0.190),
        (0.937, -0.644, 0.550, 2.170, 0.042, 0.185),
        (0.923, -0.637, 0.537, 2.186, 0.043, 0.168),
        (0.847, -0.633, 0.516, 2.193, 0.044, 0.124),
        (0.578, -0.629, 0.451, 2.137, 0.047, 0.047),
    ):
        # Each clockwise corner is a short flat chamfer in plan.
        ring = [
            (-w, y, back + backclip),
            (-w + backclip, y, back),
            (w - backclip, y, back),
            (w, y, back + backclip),
            (w, y, front - foreclip),
            (w - foreclip, y, front),
            (-w + foreclip, y, front),
            (-w, y, front - foreclip),
        ]
        rows.append(ring)
    # The eave grows upward, but the exposed inner roof band slopes *down*
    # towards the ring landing. Its normals face up and toward the recess,
    # the opposite of a loft wall's radial normals. Close the roof as one
    # solid with explicit top and underside caps.
    p.skin(rows[:-1], "paint", cap=False)
    crown, landing = rows[-2:]
    for i in range(len(crown)):
        j = (i + 1) % len(crown)
        p.face((crown[i], crown[j], landing[j], landing[i]), "paint", (0, 1, 0))
    p.face(landing, "paint", (0, 1, 0))
    p.face(rows[0], "liner", (0, -1, 0))
    if lod == 0:
        p.block((0, 2.093, -0.025), (1.67, 0.023, 0.966), "liner", 0.009)


def _cab_glazing(p, glass, lod):
    low, high = 1.435, 2.072

    def shell_fit(y, z):
        # Boot fits the proven cowl and sill. Above it the pressed screen frame
        # leans forward towards the higher rim, with a linear plane at the glass.
        foot = max(0.0, min(1.0, (y - 1.327) / (low - 1.327)))
        dy = foot * (0.052 + 0.0115 * (y - low))
        dz = foot * (0.082 + 0.109 * (y - low))
        # Bring the foot of the windshield forward inside the bonnet shoulder.
        # Its lower section is spread between the posts while the upper end
        # must stay below the established rotating mount clearance envelope.
        dy += foot * (0.072 - 0.085 * (y - low))
        dz += foot * max(0.0, 0.018 + 0.087 * (z + 0.620) - 0.146 * (y - low))
        return y + dy, z + dz

    def windshield(x, y):
        up, z = shell_fit(y, 0.903 - (y - 1.453) * 0.781)
        # Lay the top of the front glazing back 29 mm. At 51 degrees of
        # depression the moving front assembly passes directly over this lip.
        setback = 0.029 * max(0.0, (y - low) / (high - low))
        return (x, up, z - setback)

    def backlight(x, y):
        up, z = shell_fit(y, -0.738 + (y - 1.440) * 0.207)
        # The inboard edge of the top reveal passes beneath the aft portion
        # of the unchanged roof ring. Its front-to-rear crown has a short rake.
        return (x, up - 0.013 * max(0.0, (y - low) / (high - low)), z)

    def cross(y, a, b):
        return a + (y - low) / (high - low) * (b - a)

    def breadth(y):
        return cross(y, 1.076, 0.925)

    def front_edge(y):
        return cross(y, 0.774, 0.317)

    def rear_edge(y):
        return cross(y, -0.620, -0.495)

    front_outer = [
        windshield(-0.996, low),
        windshield(0.996, low),
        windshield(0.810, high),
        windshield(-0.810, high),
    ]
    front_open = [
        windshield(-0.945, 1.507),
        windshield(0.945, 1.507),
        windshield(0.758, 2.029),
        windshield(-0.758, 2.029),
    ]
    _aperture(p, glass, front_outer, front_open, (0, 1.006, 1), lod)
    back_outer = [
        backlight(-0.958, low),
        backlight(0.958, low),
        backlight(0.807, high),
        backlight(-0.807, high),
    ]
    back_open = [
        backlight(-0.780, 1.519),
        backlight(0.780, 1.519),
        backlight(0.744, 1.965),
        backlight(-0.744, 1.965),
    ]
    _aperture(p, glass, back_outer, back_open, (0, 0.34, -1), lod)
    for sign in (-1, 1):

        def side(z, y):
            up, fore = shell_fit(y, z)
            return (sign * breadth(y), up, fore)

        panel = [
            side(rear_edge(low), low),
            side(front_edge(low), low),
            side(front_edge(high), high),
            side(rear_edge(high), high),
        ]
        port = [
            side(-0.521, 1.477),
            side(0.686, 1.477),
            side(0.257, 2.000),
            side(-0.410, 2.000),
        ]
        _aperture(p, glass, panel, port, (sign, 0.256, 0), lod, True)
        for fore in (True, False):
            # Folded box with a broad diagonal face between two flat return
            # planes. The edge bevels terminate in the eave; the long web stays
            # straight from the base to the header.
            rows = []
            facing = 1 if fore else -1
            for y, flare in (
                (low - 0.016, -0.006) if fore else (1.327, -0.045),
                (low, 0.0),
                (2.050, 0.0),
                (2.089, -0.004),
            ):
                x = cross(y, 0.996, 0.810) if fore else cross(y, 0.958, 0.807)
                q = V(windshield(sign * x, y) if fore else backlight(sign * x, y))
                end = V(side(front_edge(y) if fore else rear_edge(y), y))
                if y < low and not fore:
                    q.x -= sign * 0.030
                    end.x -= sign * 0.054
                y = q.y
                stage = V((end.x + sign * flare, y, q.z + facing * flare))
                front_lip = q.lerp(stage, 0.20)
                side_lip = end.lerp(stage, 0.20)
                knee_front = q.lerp(stage, 0.62)
                knee_side = end.lerp(stage, 0.62)
                # Short bevels at the corners of a single broad mitred face.
                fore_bevel = knee_front.lerp(knee_side, 0.10)
                side_bevel = knee_side.lerp(knee_front, 0.10)
                endwall = end + V((-sign * 0.098, -0.014, -facing * 0.004))
                inner = V((end.x - sign * 0.127, y - 0.020, q.z - facing * 0.125))
                frontwall = q + V((-sign * 0.006, -0.020, -facing * 0.100))
                rows.append(
                    [
                        q,
                        front_lip,
                        knee_front,
                        fore_bevel,
                        side_bevel,
                        knee_side,
                        side_lip,
                        end,
                        endwall,
                        inner,
                        frontwall,
                    ]
                )
            if fore:
                # Continue the post's flat faces into the cowl. The inner and
                # outer corners meet the sloping sheet at different heights.
                for i, tip in enumerate(rows[0]):
                    lower, upper = rows[1][i], rows[2][i]
                    rows[0][i] = lower.lerp(upper, (tip.y - 0.011 - lower.y) / (upper.y - lower.y))
            indices = (
                range(11)
                if lod == 0
                else (0, 2, 3, 4, 5, 7, 8, 9, 10)
                if lod == 1
                else (0, 2, 5, 7, 8, 9, 10)
            )
            for a, b in zip(rows, rows[1:]):
                for idx, i in enumerate(indices):
                    k = indices[(idx + 1) % len(indices)]
                    # Use the actual face cross-product; only the outward sign is
                    # specified. At no point are broad planar faces smooth-shaded.
                    normal = (
                        (sign * 0.5, 0.08, facing * 0.5)
                        if i < 7
                        else (-sign, -0.12, -facing)
                    )
                    p.face(
                        [a[i], a[k], b[k], b[i]], "paint" if i < 7 else "liner", normal
                    )
            p.face([rows[0][i] for i in indices], "paint", (0, -1, 0))
            p.face([rows[-1][i] for i in indices], "paint", (0, 1, 0))

        if lod == 0:
            # The wipers rest on the deeply set glazing, inboard of the cowl.
            n = V((0, 1.006, 1)).normalized()
            blade = [
                V(windshield(sign * 0.48 + dx, y)) - n * 0.048
                for dx, y in ((-0.173, 1.554), (-0.062, 1.571), (0.170, 1.597))
            ]
            pivot = V(windshield(sign * 0.48 - 0.233, 1.458)) + n * 0.015
            p.tube(pivot - n * 0.015, pivot + n * 0.013, 0.023, "gasket", 8)
            p.sweep(
                [
                    pivot + n * 0.013,
                    pivot + V((0.081, 0.014, -0.008)) + n * 0.016,
                    blade[1] + n * 0.008,
                ],
                0.008,
                "graphite",
                6,
            )
            p.sweep(blade, 0.010, "gasket", 6)
    # The scuttle pan closes the space beneath the glass seat. Its tapered
    # side returns disappear under the wings and into the two boxed post feet.
    rows = []
    for z, w, h in (
        # The fitted cockpit shelf closes this return behind the donor controls.
        (0.923, 1.016, 1.484),
        (1.031, 1.057, 1.533),
        (1.178, 1.024, 1.556),
    ):
        rows.append(
            [
                (-w + 0.032, 1.310, z),
                (w - 0.032, 1.310, z),
                (w, 1.353, z),
                (w - 0.009, h - 0.018, z),
                (w - 0.067, h, z),
                (0, h + 0.009, z),
                (-w + 0.067, h, z),
                (-w + 0.009, h - 0.018, z),
                (-w, 1.353, z),
            ]
        )
    p.skin(rows, lambda j, i: "paint" if 3 <= i <= 6 else "liner")
    # Interior rear bulkhead remains below the rear sight line.
    p.section(
        [-0.731, -0.689, -0.636],
        [
            [(-0.967, 0.759), (0.967, 0.759), (1.023, 1.433), (-1.023, 1.433)],
            [(-0.985, 0.758), (0.985, 0.758), (1.039, 1.469), (-1.039, 1.469)],
            [(-0.951, 0.775), (0.951, 0.775), (0.999, 1.452), (-0.999, 1.452)],
        ],
        lambda j, i: "liner" if j == 1 else "paint",
    )
    p.section(
        [-0.722, -0.685, -0.616, -0.588],
        [
            [(-0.964, 1.408), (0.964, 1.408), (0.970, 1.518), (-0.970, 1.518)],
            [(-1.013, 1.424), (1.013, 1.424), (1.025, 1.548), (-1.025, 1.548)],
            [(-1.010, 1.422), (1.010, 1.422), (1.027, 1.566), (-1.027, 1.566)],
            [(-0.976, 1.426), (0.976, 1.426), (0.989, 1.549), (-0.989, 1.549)],
        ],
        "paint",
    )
    p.block((0, 0.760, 0.01), (1.93, 0.118, 1.405), "liner", 0.032)
    _roof(p, lod)


def _sail_section(x, y, nx, ny, rear, front, half_depth):
    """Eight corners of a folded rail in a plane across its path."""
    bevel = 0.005
    profile = (
        (half_depth, rear + bevel), (half_depth, front - bevel),
        (half_depth - bevel, front), (-half_depth + bevel, front),
        (-half_depth, front - bevel), (-half_depth, rear + bevel),
        (-half_depth + bevel, rear), (half_depth - bevel, rear),
    )
    return [V((x + nx * d, y + ny * d, z)) for d, z in profile]


def _sail_lattice(p, opening, point, lod):
    """Clip two runs of diamond wire to the opening. Both ends enter the reveal."""
    height, width, strand = (
        (0.036, 0.052, 0.0050), (0.053, 0.078, 0.0065), (0.089, 0.132, 0.0100)
    )[lod]
    edges = list(zip(opening, opening[1:] + opening[:1]))
    for direction in (-1, 1):
        slope = direction * height / width
        offset = direction * 0.0009
        # Each parallel strand has a constant y - slope * z.
        intercepts = [v.y - slope * v.z for v in opening]
        first = int(min(intercepts) // height)
        last = int(max(intercepts) // height)
        for index in range(first, last + 1):
            intercept = (index + 0.37) * height
            hits = []
            for a, b in edges:
                da = a.y - slope * a.z - intercept
                db = b.y - slope * b.z - intercept
                if (da < 0) != (db < 0):
                    hits.append(a.lerp(b, da / (da - db)))
            if len(hits) != 2 or (hits[1] - hits[0]).length < strand:
                continue
            along = (hits[1] - hits[0]).normalized()
            across = V((0, -along.z, along.y)) * (strand * 0.5)
            rows = []
            overlap = max(0.006, strand * 1.55)
            for end in (hits[0] - along * overlap, hits[1] + along * overlap):
                rows.append([
                    point(end, offset + 0.0016),
                    point(end + across, offset),
                    point(end, offset - 0.0016),
                    point(end - across, offset),
                ])
            p.skin(rows, "rim")


def _sail_window(p, side, low, high, lod):
    """Pierce the two broad faces of the upright and fold their edges into one throat."""
    base_y, top_y = low[0].y, high[0].y
    span = top_y - base_y
    wall = abs(low[0].x - low[5].x) * 0.5
    middle = (abs(low[0].x) + abs(low[5].x)) * 0.5
    rake = (abs(high[0].x) - abs(low[0].x)) / span

    def point(v, depth):
        return V((side * (middle + rake * (v.y - base_y) + depth), v.y, v.z))

    def opening(inset):
        corners = []
        for y, edge, margin in (
            (base_y + 0.044 + inset, 0, 0.034 + inset),
            (base_y + 0.044 + inset, 1, -0.033 - inset),
            (top_y - 0.024 - inset, 1, -0.043 - inset),
            (top_y - 0.024 - inset, 0, 0.040 + inset),
        ):
            z = low[edge].z + (high[edge].z - low[edge].z) * (y - base_y) / span
            corners.append((0, y, z + margin))
        return _rounded(corners, 0.012, 1)

    mouth = opening(0)
    throat = opening(0.004)
    center = avg(mouth)
    for sign, rear, front in ((1, 0, 1), (-1, 5, 4)):
        normal = V((sign * side, 0, 0))
        outer = [low[rear], low[front], high[front], high[rear]]
        lip = [point(v, sign * wall) for v in mouth]
        reveal = [point(v, sign * (wall - 0.004)) for v in throat]
        for i, corner in enumerate(outer):
            j = (i + 1) % 4
            p.face((corner, lip[2*i], lip[2*i+1]), "graphite", normal)
            p.face((corner, outer[j], lip[2*j], lip[2*i+1]), "graphite", normal)
        for i, v in enumerate(mouth):
            j = (i + 1) % len(mouth)
            inward = (center - (v + mouth[j]) * 0.5).normalized()
            p.face((lip[i], lip[j], reveal[j], reveal[i]), "rim", normal + inward)
            if sign == 1:
                opposite = [point(throat[k], -wall + 0.004) for k in (i, j)]
                p.face((reveal[i], reveal[j], opposite[1], opposite[0]), "graphite", inward)

    _sail_lattice(p, throat, point, lod)
    if lod == 0:
        for y, z in ((base_y + 0.022, low[0].z + 0.070), (top_y - 0.019, high[1].z - 0.054)):
            at = V((0, y, z))
            p.tube(point(at, wall - 0.001), point(at, wall + 0.0025), 0.008, "graphite", 8)


def _rear_cab_frame(p, lod):
    # One continuous folded section from one bedside ledge, over the back
    # edge of the roof, to the other. The two openings share the same section
    # vertices as the feet and roof bends. All heights precede CAB_RISE.
    stations = (
        # Centre X/height, outward direction, rear/forward edges, half-depth.
        (0.966, 1.420, 1, 0, -0.891, -0.625, 0.019),
        (0.966, 1.471, 1, 0, -0.910, -0.625, 0.022),
        (0.964, 1.510, 1, 0, -0.902, -0.628, 0.019),
        (0.920, 2.135, 1, 0, -0.592, -0.434, 0.019),
        (0.915, 2.153, 0.969, 0.247, -0.589, -0.434, 0.019),
        (0.903, 2.166, 0.766, 0.643, -0.589, -0.438, 0.020),
        (0.881, 2.177, 0.454, 0.891, -0.590, -0.456, 0.021),
        (0.849, 2.179, 0.105, 0.995, -0.591, -0.490, 0.022),
        (0.806, 2.179, 0, 1, -0.610, -0.534, 0.020),
        (0.744, 2.178, 0, 1, -0.648, -0.585, 0.019),
        (0.688, 2.178, 0, 1, -0.653, -0.600, 0.018),
        # The front lip clears the circular mounting flange at the roof centre.
        (0.254, 2.178, 0, 1, -0.653, -0.600, 0.018),
        (0.102, 2.178, 0, 1, -0.653, -0.622, 0.018),
    )
    if lod == 1:
        stations = [stations[i] for i in (0, 1, 2, 3, 4, 6, 7, 9, 10, 11, 12)]
    elif lod == 2:
        stations = [stations[i] for i in (0, 1, 2, 3, 5, 7, 9, 10, 11, 12)]
    right = [_sail_section(*station) for station in stations]
    left = [[V((-v.x, v.y, v.z)) for v in row] for row in right]
    finish = ("graphite", "rim", "graphite", "rim", "graphite", "rim", "graphite", "rim")
    for side, rows in ((1, right), (-1, left)):
        foot, heel, low, high = rows[:4]
        p.skin((foot, heel, low), lambda section, edge: finish[edge], cap=False)
        p.face(foot, "graphite", (0, -1, 0))
        center = (avg(low) + avg(high)) * 0.5
        for i in (1, 2, 3, 5, 6, 7):
            j = (i + 1) % len(low)
            face = (low[i], low[j], high[j], high[i])
            p.face(face, finish[i], avg(face) - center)
        _sail_window(p, side, low, high, lod)
    roof = right[3:] + list(reversed(left[3:]))
    p.skin(roof, lambda section, edge: finish[edge], cap=False)


def _mirror(p, s, lod):
    original = p.height_offset
    p.height_offset = original + 0.124

    # The bracket is bolted to the *moving door*, aft of the fore shut line.
    # Its lower gasket intersects the door skin; the stud sits in the upper
    # boss below the mirror. The A-post requires no foot or loose gusset here.
    def door_width(y):
        return 1.094 - 0.28 * max(0.0, y - 1.370)

    outline = [
        (0.823, 1.276),
        (0.841, 1.263),
        (0.930, 1.277),
        (0.944, 1.294),
        (0.956, 1.415),
        (0.939, 1.434),
        (0.853, 1.430),
        (0.825, 1.411),
    ]
    rows = []
    for depth, scale in ((-0.015, 0.98), (0.010, 1.0), (0.024, 0.93)):
        rows.append(
            [
                (
                    s * (door_width(y) + depth),
                    1.352 + (y - 1.352) * scale,
                    0.894 + (z - 0.894) * scale,
                )
                for z, y in outline
            ]
        )
    p.skin(rows, lambda j, i: "gasket" if j == 0 else "graphite")
    p.sweep(
        [
            (s * 1.079, 1.403, 0.900),
            (s * 1.104, 1.421, 0.893),
            (s * 1.202, 1.486, 0.823),
            (s * 1.229, 1.557, 0.800),
        ],
        0.026,
        "graphite",
        8 if lod == 0 else 6,
    )
    rows = []
    for z, w, h, shift in (
        (0.514, 0.094, 0.063, 0),
        (0.520, 0.110, 0.078, 0),
        (0.551, 0.119, 0.084, 0.004),
        (0.617, 0.116, 0.084, 0.005),
        (0.659, 0.100, 0.068, 0.002),
    ):
        z += 0.201
        x = 1.218 + shift
        points = [
            (s * (x - w), 1.592 - h + 0.015, z),
            (s * (x - w + 0.013), 1.592 - h, z),
            (s * (x + w - 0.015), 1.592 - h, z),
            (s * (x + w), 1.592 - h + 0.012, z),
            (s * (x + w), 1.592 + h - 0.014, z),
            (s * (x + w - 0.022), 1.592 + h, z),
            (s * (x - w + 0.008), 1.592 + h - 0.009, z),
            (s * (x - w), 1.592 + h - 0.021, z),
        ]
        rows.append(points)
    if lod == 1:
        rows = [rows[i] for i in (0, 1, 2, 4)]
    elif lod == 2:
        rows = [rows[i] for i in (0, 2, 4)]
    p.skin(rows, lambda j, i: "gasket" if j == 0 else "graphite")
    reflection = [(x, y, z - 0.002) for x, y, z in rows[0]]
    p.face(reflection, "glass", (0, 0, -1))
    p.height_offset = original


def _door(p, s, lod):

    # The folded door has one broad planar middle, a short shoulder and a
    # tucked lower return. Its shut line follows the cab taper in plan.
    bands = [
        (0.727, -0.635, 0.594, 1.028),
        (0.749, -0.641, 0.602, 1.049),
        (0.799, -0.644, 0.624, 1.067),
        (1.295, -0.629, 0.792, 1.086),
        (1.379, -0.625, 0.806, 1.098),
        (1.422, -0.622, 0.806, 1.088),
        (1.448, -0.620, 0.805, 1.071),
    ]

    def belt_fit(y, z):
        t = max(0.0, min(1.0, (y - 0.745) / 0.703))
        fore = max(0.0, min(1.0, (z + 0.64) / 1.446))
        return y + 0.124 * t, z + (0.095 + 0.112 * fore) * t

    bands = [
        (belt_fit(y, lo)[0], belt_fit(y, lo)[1], belt_fit(y, hi)[1], w)
        for y, lo, hi, w in bands
    ]
    rows = []
    for y, back, front, w in bands:
        row = [
            (s * (w + dx), y, back + (front - back) * f)
            for dx, f in ((-0.004, 0.0), (0.0, 0.035), (0.0, 0.962), (-0.004, 1.0))
        ]
        rows.append(row)
    trace_belt = rows[4]
    for a, b in zip(rows, rows[1:]):
        for j in range(3):
            p.face([a[j], a[j + 1], b[j + 1], b[j]], "paint", (s, 0, 0))
    edge = (
        rows[0]
        + [r[-1] for r in rows[1:]]
        + list(reversed(rows[-1][:-1]))
        + [r[0] for r in rows[-2:0:-1]]
    )
    centre = avg(edge)
    for a, b in zip(edge, edge[1:] + edge[:1]):
        d = V((s * 0.029, 0, 0))
        p.face([a, b, V(b) - d, V(a) - d], "gasket", (V(a) + V(b)) * 0.5 - centre)
    for fore in (False, True):
        cols = []
        for y, lo, hi, w in bands:
            jamb = hi + 0.011 if fore else lo - 0.011
            stop = (
                (0.946 if y < 1.33 else 1.088)
                if fore
                else (-0.872 if y < 1.33 else -0.757)
            )
            cols.append(
                [
                    (s * (w - 0.011), y, jamb),
                    (s * (w - 0.007), y, stop),
                    (s * 0.970, y, stop),
                    (s * 0.970, y, jamb),
                ]
            )
        p.skin(cols, lambda j, i: "liner" if i == 2 else "paint")
        if fore:
            # The door and wing shut lines diverge in plan below the A-post.
            # Fold an inner jamb from the door into the back of the wider
            # wheel pressing. It closes the seam in overhead and raking views.
            folds = []
            for z, width, height in (
                (0.892, 1.155, 1.177),
                (0.931, 1.144, 1.222),
                (0.958, 1.127, 1.307),
                (0.981, 1.117, 1.353),
                (1.012, 1.102, 1.393),
            ):
                # Keep the inner jamb behind the back of the recessed vent,
                # including where this fold climbs up the side of the cowl.
                upper = height + 0.188
                inner_width = min(1.046, wing_side_x(z, upper + CAB_RISE) - 0.045)
                width = min(width, wing_side_x(z, height + CAB_RISE) - 0.045)
                folds.append(
                    [
                        (s * inner_width, upper, z),
                        (s * width, height, z),
                        (s * (width - 0.006), height - 0.015, z),
                    ]
                )
            for a, b in zip(folds, folds[1:]):
                p.face((a[0], a[1], b[1], b[0]), "liner", (s * 0.76, 1, -0.4))
                p.face((a[1], a[2], b[2], b[1]), "liner", (s, 0, -0.4))

    if lod < 2:
        # Recessed handle cup and a grip bridged between two feet.
        grip = [
            (s * 1.087, 1.305, -0.534),
            (s * 1.094, 1.281, -0.507),
            (s * 1.097, 1.281, -0.335),
            (s * 1.102, 1.315, -0.310),
            (s * 1.103, 1.350, -0.335),
            (s * 1.092, 1.347, -0.516),
        ]
        p.plaque(
            [(x + s * 0.012, y, z) for x, y, z in grip], (s, 0, 0), 0.020, "gasket"
        )
        p.sweep(
            [
                (s * 1.104, 1.324, -0.509),
                (s * 1.129, 1.329, -0.493),
                (s * 1.126, 1.331, -0.354),
                (s * 1.112, 1.323, -0.338),
            ],
            0.018,
            "graphite",
            8,
        )
    else:
        # The shallow press and handle read on one printed face at distance.
        grip = [(s*1.119, 1.349, -.515), (s*1.125, 1.349, -.330),
                (s*1.118, 1.282, -.330), (s*1.110, 1.282, -.515)]
        p.face(grip, "door_grip", (s,0,0), uv=[(0,1),(1,1),(1,0),(0,0)])
    _mirror(p, s, lod)


def _rocker(p, s, lod):
    # The tread folds back under the door into the floor edge. Continue the
    # same pressing into the bedside and the lower heel of the front wing.
    # z, outer tread, foot of riser, base, tread height, top of riser.
    stations = [
        (-0.951, 1.086, 1.057, 0.785, 0.852, 0.955),
        (-0.866, 1.126, 1.060, 0.732, 0.825, 0.938),
        (-0.696, 1.145, 1.040, 0.688, 0.782, 0.932),
        (-0.560, 1.145, 1.033, 0.682, 0.779, 0.927),
        (0.550, 1.145, 1.033, 0.682, 0.779, 0.927),
        (0.695, 1.163, 1.055, 0.709, 0.807, 0.938),
        (0.798, 1.193, 1.115, 0.763, 0.852, 0.949),
        (0.858, 1.197, 1.157, 0.812, 0.887, 0.957),
    ]
    rows = []
    for z, side, riser, base, tread, top in stations:
        outline = (
            (0.941, base + 0.030),
            (side - 0.031, base),
            (side - 0.007, base + 0.014),
            (side, tread - 0.016),
            (side - 0.012, tread),
            (riser + 0.009, tread + 0.005),
            (riser, tread + 0.014),
            (riser - 0.005, top - 0.012),
            (riser - 0.016, top),
            (0.929, top),
            (0.929, base + 0.050),
        )
        rows.append([V((s * x, y, z)) for x, y in outline])

    for a, b in zip(rows, rows[1:]):
        for i in range(len(a)):
            k = (i + 1) % len(a)
            # The tread returns inwards; its underside and upward face both
            # sit below the section centre. Wind from the ordered outline.
            edge = (a[k] - a[i]) + (b[k] - b[i])
            outward = (s * edge.y, -s * edge.x, 0)
            p.face(
                (a[i], a[k], b[k], b[i]),
                "paint" if i in (6, 7) else "graphite",
                outward,
            )
    for row, normal in ((rows[0], (0, 0, -1)), (rows[-1], (0, 0, 1))):
        # Three convex pieces share their diagonals and close the concave end.
        for cut in ((0, 1, 2, 3, 4, 5, 6, 10), (6, 7, 8, 9), (6, 9, 10)):
            p.face([row[i] for i in cut], "graphite", normal)

    # Boxed outriggers meet the outer faces of the ladder rails, with an
    # inclined underside and a flat landing inside the footboard pressing.
    for z in (-0.494, 0.453):
        rails = []
        for x, low, high, half in (
            (0.599, 0.589, 0.659, 0.071),
            (0.674, 0.594, 0.677, 0.071),
            (0.923, 0.695, 0.769, 0.058),
            (1.005, 0.704, 0.772, 0.058),
        ):
            rails.append(
                [
                    (s * x, low, z - half),
                    (s * x, low, z + half),
                    (s * x, high, z + half),
                    (s * x, high, z - half),
                ]
            )
        p.skin(rails, "graphite")
    if lod == 0:
        for z in (-0.47, -0.28, -0.09, 0.10, 0.29, 0.48):
            p.block((s * 1.090, 0.784, z), (0.051, 0.010, 0.038), "liner", 0.002)


def _deck_floor(p, lod):
    # One continuous cargo floor up to the cabin bulkhead. Channels are shallow
    # pressings, with flush strips along the sides for the passengers' feet.
    top = 0.777
    xmin, xmax = -0.959, 0.959
    if lod == 0:
        rib_count = 10
        cross = [(xmin, top)]
        for i in range(rib_count):
            x = -0.790 + (i + 0.5) * 1.58 / rib_count
            cross.extend(
                [
                    (x - 0.040, top),
                    (x - 0.032, top - 0.006),
                    (x + 0.031, top - 0.006),
                    (x + 0.040, top),
                ]
            )
        cross.append((xmax, top))
    else:
        cross = [(xmin, top), (xmax, top)]
    # The pressed bedside covers the outer part of the floor around the
    # rear strut. Turn the concealed floor flange back before the moving
    # coil. The walking surface, bead spacing and end returns keep their
    # original dimensions. Each bead terminates cleanly at the folded edge.
    stations = [
        (-2.685, 0.025, 0.959),
        (-2.635, 0, 0.959),
        (-2.002, 0, 0.959),
        (-1.920, 0, 0.551),
        (-1.502, 0, 0.551),
        (-1.422, 0, 0.959),
        (-0.740, 0, 0.959),
        (-0.714, 0.013, 0.959),
    ]

    def clean_face(points, normal):
        vertices = []
        for pt in points:
            if not vertices or (V(pt) - V(vertices[-1])).length_squared > 1e-14:
                vertices.append(pt)
        if (
            len(vertices) > 2
            and (V(vertices[0]) - V(vertices[-1])).length_squared < 1e-14
        ):
            vertices.pop()
        if len(vertices) >= 3:
            p.face(vertices, "liner", normal)

    def cuts(a, b, xs):
        ts = [0, 1]
        if abs(a[2] - b[2]) > 0.001:
            for x in xs:
                t = (abs(x) - a[2]) / (b[2] - a[2])
                if 0.00001 < t < 0.99999:
                    ts.append(t)
        return [
            (
                a[0] + t * (b[0] - a[0]),
                a[1] + t * (b[1] - a[1]),
                a[2] + t * (b[2] - a[2]),
            )
            for t in sorted(set(ts))
        ]

    def top_point(x, width, shrink, z):
        x = min(width, max(-width, x))
        for (a, h), (b, k) in zip(cross, cross[1:]):
            if x <= b + 0.0000001:
                y = h + (k - h) * (x - a) / (b - a)
                return (x * (1 - shrink), y, z)
        return (x * (1 - shrink), top, z)

    for (xa, ha), (xb, hb) in zip(cross, cross[1:]):
        if max(abs(xa), abs(xb)) < 0.551:
            bands = [stations[i] for i in (0, 1, 6, 7)]
        else:
            bands = stations
        for a, b in zip(bands, bands[1:]):
            steps = cuts(a, b, (xa, xb))
            for v, w in zip(steps, steps[1:]):
                z, q, width = v
                zz, qq, ww = w
                clean_face(
                    (
                        top_point(xa, width, q, z),
                        top_point(xb, width, q, z),
                        top_point(xb, ww, qq, zz),
                        top_point(xa, ww, qq, zz),
                    ),
                    (0, 1, 0),
                )

    for a, b in zip(stations, stations[1:]):
        z, q, w = a
        zz, qq, ww = b
        clean_face(
            (
                (-w * (1 - q), 0.687, z),
                (w * (1 - q), 0.687, z),
                (ww * (1 - qq), 0.687, zz),
                (-ww * (1 - qq), 0.687, zz),
            ),
            (0, -1, 0),
        )
        for k in (-1, 1):
            steps = cuts(a, b, [x for x, h in cross if k * x > 0])
            for v, u in zip(steps, steps[1:]):
                z, q, w = v
                zz, qq, ww = u
                top_a = top_point(k * w, w, q, z)
                top_b = top_point(k * ww, ww, qq, zz)
                clean_face(
                    (top_a, top_b, (top_b[0], 0.687, zz), (top_a[0], 0.687, z)),
                    (k, 0, 0),
                )

    for ix, direction in ((0, -1), (-1, 1)):
        z, q, w = stations[ix]
        pts = [top_point(x, w, q, z) for x, h in cross]
        clean_face(
            pts + [(w * (1 - q), 0.687, z), (-w * (1 - q), 0.687, z)], (0, 0, direction)
        )
    p.section(
        [-2.733, -2.718, -2.638],
        [
            [(-0.985, 0.652), (0.985, 0.652), (0.992, 0.753), (-0.992, 0.753)],
            [(-1.004, 0.641), (1.004, 0.641), (1.011, 0.775), (-1.011, 0.775)],
            [(-0.954, 0.675), (0.954, 0.675), (0.956, 0.775), (-0.956, 0.775)],
        ],
        "graphite",
    )


def _bedside(p, s, lod):
    # Shape the opening at each station rather than punching a rectangular gap
    # out of a box. The bottom of the skin enters the arch's separate outer lip.
    values = [
        (-2.743, 0.774, 1.052, 1.400),
        (-2.732, 0.774, 1.064, 1.404),
        (-2.705, 0.764, 1.074, 1.411),
        (-2.678, 0.759, 1.081, 1.418),
        (-2.641, 0.748, 1.091, 1.425),
        (-2.541, 0.745, 1.118, 1.453),
        (-2.450, 0.828, 1.127, 1.461),
        (-2.351, 1.007, 1.141, 1.465),
        (-2.222, 1.160, 1.151, 1.468),
        (-2.104, 1.246, 1.156, 1.471),
        (-1.965, 1.279, 1.158, 1.473),
        (-1.513, 1.280, 1.158, 1.474),
        (-1.347, 1.251, 1.153, 1.474),
        (-1.197, 1.123, 1.141, 1.471),
        (-1.081, 0.972, 1.131, 1.469),
        (-0.985, 0.790, 1.112, 1.466),
        (-0.899, 0.713, 1.107, 1.464),
        (-0.778, 0.713, 1.078, 1.460),
        (-0.734, 0.774, 1.058, 1.439),
    ]
    # The outer bedside is the mating sheet for the arch flange. Taking this
    # cut directly from the mounting edge keeps paint above the dark opening
    # through every reduction of the wheel housing.
    from front_body import arch_rows, mix_row

    mounting = [row[-1] for row in arch_rows(-1.7237, lod, s, True)]
    sections = (
        values
        if lod < 2
        else [values[i] for i in (0, 1, 2, 3, 5, 7, 9, 11, 13, 15, 17, 18)]
    )
    stations = sorted({row[0] for row in sections} | {float(v.z) for v in mounting})
    cols = []
    for z in stations:
        base, w, top = mix_row(z, values)
        if z < -2.45:
            base += BED_RISE * min(1.0, (-2.45 - z) / 0.175)
        elif z > -0.985:
            base += BED_RISE * min(1.0, (z + 0.985) / 0.19)
        # The rear foot hooks in towards the wheel below the tail lamp.
        # Where that short segment doubles back, the upper intersection
        # defines the cutout in the attached painted panel.
        cut_x = w - 0.051
        for a, b in zip(mounting, mounting[1:]):
            if (
                min(a.z, b.z) - 1e-6 <= z <= max(a.z, b.z) + 1e-6
                and abs(b.z - a.z) > 1e-6
            ):
                q = a.lerp(b, max(0, min(1, (z - a.z) / (b.z - a.z))))
                if q.y - 0.007 > base:
                    base, cut_x = q.y - 0.007, abs(q.x) - 0.001
        top += CAB_RISE
        span = top - base
        cols.append(
            [
                (s * cut_x, base, z),
                (s * (w - 0.018), base + 0.11 * span, z),
                (s * w, base + 0.53 * span, z),
                (s * (w - 0.004), top - 0.055, z),
                (s * (w - 0.021), top - 0.022, z),
                (s * (w - 0.047), top, z),
                (s * 0.942, top - 0.006, z),
                (s * 0.934, top - 0.048, z),
                (s * 0.934, base, z),
            ]
        )
    p.skin(cols, lambda j, i: "liner" if i in (7, 8) else "paint")
    _rear_lamp(p, s, cols, lod)
    _inner_bedside(p, s, lod)
    previous = p.height_offset
    p.height_offset = previous + CAB_RISE
    cap = []
    for z, y, x in (
        (-2.740, 1.401, 0.995),
        (-2.727, 1.406, 1.001),
        (-2.678, 1.418, 1.009),
        (-2.641, 1.425, 1.012),
        (-2.603, 1.436, 1.020),
        (-2.518, 1.470, 1.031),
        (-1.941, 1.484, 1.046),
        (-1.123, 1.484, 1.045),
        (-0.793, 1.477, 1.016),
    ):
        taper = max(0.0, min(1.0, (z + 2.740) / 0.20))
        cap_w = 0.048 + 0.026 * taper
        cap.append(
            [
                (s * (x - 0.066), y - 0.018, z),
                (s * (x + cap_w), y - 0.019, z),
                (s * (x + cap_w - 0.007), y + 0.001, z),
                (s * (x - 0.061), y + 0.002, z),
            ]
        )
    p.skin(cap, "graphite")
    # Two longitudinal grab rails. The back stays entirely open.
    rear, front = -2.515, -0.822
    x = 1.018
    y0, yc = 1.469, 1.558
    rad = 0.102
    path = [(s * x, y0, rear), (s * x, yc, rear)]
    n = 5 if lod == 0 else 3 if lod == 1 else 2
    for j in range(1, n + 1):
        a = pi * 0.5 * j / n
        path.append((s * x, yc + rad * sin(a), rear + rad * (1 - cos(a))))
    path.append((s * x, yc + rad, front - rad))
    for j in range(1, n + 1):
        a = pi * 0.5 * j / n
        path.append((s * x, yc + rad * cos(a), front - rad + rad * sin(a)))
    path.append((s * x, y0, front))
    p.sweep(path, 0.034, "graphite", 10 if lod == 0 else 7 if lod == 1 else 5)
    if lod == 0:
        for z, y in ((rear, 1.465), (-1.68, 1.480), (front, 1.469)):
            p.block((s * x, y + 0.007, z), (0.107, 0.019, 0.118), "steel", 0.018)
    if lod < 2:
        p.tube((s * x, 1.484, -1.68), (s * x, yc + rad, -1.68), 0.026, "graphite", 8)
    p.height_offset = previous


def _inner_bedside(p, s, lod):
    # A single pressing from cap to floor encloses the rear damper tower
    # and upper wishbone. Stations at z=-2.044 and -1.058 keep full depth.
    sections = [
        (-2.667, 0, 0, 1.352),
        (-2.584, 0, 0, 1.430),
        (-2.112, 0, 0, 1.431),
        (-2.041, 0.035, 0.050, 1.431),
        (-2.010, 0.50, 0.35, 1.431),
        (-1.984, 0.95, 0.68, 1.431),
        (-1.960, 1, 0.94, 1.431),
        (-1.922, 1, 1, 1.431),
        (-1.820, 1, 1, 1.431),
        (-1.675, 1, 1, 1.431),
        (-1.615, 1, 0.83, 1.431),
        (-1.535, 1, 0.51, 1.431),
        (-1.484, 0.96, 0.30, 1.431),
        (-1.442, 0.61, 0.17, 1.431),
        (-1.390, 0.13, 0.05, 1.431),
        (-1.292, 0, 0, 1.431),
        (-0.828, 0, 0, 1.431),
        (-0.746, 0, 0, 1.402),
    ]
    rows = []
    returns = []
    if lod == 2:
        sections = [sections[i] for i in (0, 1, 3, 5, 8, 10, 12, 14, 16, 17)]
    profile_indices = (
        list(range(16)) if lod == 0 else [0, 1, 3, 5, 6, 8, 9, 11, 13, 14, 15]
    )
    if lod == 2:
        profile_indices = [0, 1, 3, 6, 9, 13, 14, 15]
    for z, base, shoulder, top in sections:
        blend = (base + shoulder) * 0.5
        # Retain the pressed cargo floor and top rail. Only the shoulder by
        # the axle is drawn further into the bed, clearing the high damper cup.
        u = abs(z + 1.7237)
        pocket = max(0.0, min(1.0, (0.35 - u) / 0.137))
        pocket *= pocket * (3.0 - 2.0 * pocket)
        contour = [
            (0.934, 0.749),
            (0.920 - 0.449 * base, 0.752),
            (0.923 - 0.451 * base, 0.789),
            (0.925 - 0.451 * base, 0.886),
            (0.925 - 0.428 * base, 0.941),
            (0.925 - 0.391 * base, 0.975),
            (0.926 - 0.405 * blend, 1.046),
            (0.927 - 0.357 * shoulder, 1.145),
            (0.928 - 0.305 * shoulder, 1.226),
            (0.928 - 0.207 * shoulder, 1.275),
            (0.929 - 0.120 * shoulder, 1.303),
            (0.929 - 0.056 * shoulder, 1.321),
            (0.931 - 0.014 * shoulder, 1.353),
            (0.929, top - 0.018),
            (0.937, top),
            (0.949, top),
        ]
        row = []
        for i in profile_indices:
            x, y = contour[i]
            # Keep the cover at the damper crown exactly seated on the fixed
            # tower. Ease the inner wall down to the new flat passenger floor and
            # roll its upper panel outward into the higher bedside.
            lower = max(0.0, min(1.0, (1.14 - y) / (1.14 - 0.789)))
            upper = max(0.0, min(1.0, (y - 1.26) / (top - 0.018 - 1.26)))
            height = y + BED_RISE * lower + CAB_RISE * upper
            if i == 0:
                # The wheel-facing return closes the foot inside the bedside,
                # just beyond the cargo-side outer flange, above the cut floor.
                x += ((contour[1][0] + 0.036) - x) * pocket
            if 1 <= i <= 12:
                crest = max(
                    0.0, min(1.0, (height - 1.092) / 0.235, (1.595 - height) / 0.145)
                )
                x -= 0.156 * pocket * crest
            row.append((s * x, height, z))
        # Keep the side of the cargo stamping rising continuously toward its
        # cap, including where the wider cup eases back into the plain bed.
        # A folded-back cross-section would cull a narrow slit at mid LOD.
        for j in range(len(row) - 2, 0, -1):
            if 2 <= profile_indices[j] <= 12 and pocket > 0:
                x, h, depth = row[j]
                top_x, top_h, _ = row[j + 1]
                limit = abs(top_x) - 0.055 * max(0.0, top_h - h)
                row[j] = (s * min(abs(x), limit), h, depth)
        rows.append(row)
        # Return the wheel-facing side around the same stamped pocket. Its
        # closing wall has real depth around the cup instead of screening
        # the shock with the cap-to-floor plane used at the two end stations.
        shell = []
        for ix, v in zip(profile_indices, row):
            if 1 <= ix <= 13:
                t = (v[1] - row[0][1]) / (row[-1][1] - row[0][1])
                flat = 0.934 + (0.949 - 0.934) * t
                shell.append(
                    (s * (flat + (abs(v[0]) + 0.016 - flat) * pocket), v[1], z)
                )
        returns.append([row[0], *shell, row[-1]])
    # Explicit inside winding keeps the sloping, concave reveal visible
    # everywhere under the same backface culling as the rest of the opaque tub.
    for row, following in zip(rows, rows[1:]):
        for i in range(len(row)):
            k = (i + 1) % len(row)
            point = profile_indices[i]
            normal = (
                (0, -1, 0)
                if point == 0
                else (0, 1, 0)
                if point == 14
                else (s, 0, 0)
                if point == 15
                else (-s, 0.02, 0)
            )
            if point == 15:
                continue
            rolled = 1 <= point <= 12
            p.face(
                [row[i], row[k], following[k], following[i]],
                "liner",
                normal,
                smooth=rolled,
            )
    for a, b in zip(returns, returns[1:]):
        for i in range(len(a) - 1):
            p.face((a[i], a[i + 1], b[i + 1], b[i]), "liner", (s, 0, 0), True)
    p.face(rows[0], "liner", (0, 0, -1))
    p.face(rows[-1], "liner", (0, 0, 1))


def _rear_lamp(p, side, bed_rows, lod):
    """A single sealed lens following the actual rear fold and outside skin."""
    # The rear and side portions follow the same chamfer as the bedside.
    # The four-millimetre opaque seal is the deepest projection above the bumper.
    stations = bed_rows[:4]

    def skin_x(row, height):
        for a, b in zip(row[:5], row[1:6]):
            if a[1] <= height <= b[1]:
                t = (height - a[1]) / (b[1] - a[1])
                return side * (a[0] + t * (b[0] - a[0]))
        return side * row[4][0]

    rings = []
    bands = (
        (1.318, "gasket"),
        (1.325, "reflect"),
        (1.352, "gasket"),
        (1.355, "amber"),
        (1.389, "gasket"),
        (1.393, "red"),
        (1.565, "gasket"),
        (1.571, "gasket"),
    )
    # The outer sheet turns inward under the cap. Subdivide the optical
    # face at the real crease heights so its glass stays against that fold.
    # The material divisions are shared across the wrap around the corner.
    creases = {
        round(point[1], 5)
        for row in stations
        for point in row[:6]
        if bands[0][0] < point[1] < bands[-1][0]
    }
    heights = sorted(creases | ({bands[0][0], bands[-1][0]} if lod else {height for height, _ in bands}))
    for height in heights:
        columns = [(skin_x(row, height), row[0][2]) for row in stations]
        x, z = columns[0]
        # The first two points sit directly on the trailing face. The others
        # follow the changing plan width over the shallow mitre into the side.
        support = [(0.947, z), (x - 0.014, z), (x, z)] + columns[1:]
        normals = [(0, -1), (0, -1), (0.78, -0.63)] + [(1, 0)] * 3
        outer = [
            V((side * (w + nx * 0.004), height, depth + nz * 0.004))
            for (w, depth), (nx, nz) in zip(support, normals)
        ]
        if lod:
            rings.append(outer)
            continue
        inner = [
            V((side * (w - nx * 0.002), height, depth - nz * 0.002))
            for (w, depth), (nx, nz) in reversed(list(zip(support, normals)))
        ]
        rings.append(outer + inner)
    wall_normals = (
        (0, 0, -1),
        (side * 0.18, 0, -1),
        (side, 0, -0.7),
        (side, 0, -0.3),
        (side, 0, -0.1),
        (0, 0, 1),
        (-side, 0, 0.1),
        (-side, 0, 0.3),
        (-side, 0, 0.7),
        (-side * 0.18, 0, 1),
        (0, 0, 1),
        (-side, 0, 0),
    )
    if lod:
        for a,b in zip(rings,rings[1:]):
            for j in range(5):
                verts = (a[j],a[j+1],b[j+1],b[j])
                p.face(verts,"tail_lamp",wall_normals[j],uv=[
                    (u,(v.y-1.318)/.253) for u,v in zip((j/5,(j+1)/5,(j+1)/5,j/5),verts)])
        return
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        for j, normal in enumerate(wall_normals):
            k = (j + 1) % len(a)
            tile = "gasket"
            if j < 5:
                tile = next(
                    material
                    for height, material in reversed(bands)
                    if height <= heights[i]
                )
            p.face((a[j], a[k], b[k], b[j]), tile, normal)
    # Tessellate the narrow curved ends as strips. End-cap ngons starting on
    # the straight rear face contain three collinear points.
    for row, normal in ((rings[0], (0, -1, 0)), (rings[-1], (0, 1, 0))):
        for j in range(5):
            p.face((row[j], row[j + 1], row[10 - j], row[11 - j]), "gasket", normal)


def _rear_bumper(p, lod):
    """Closed, swept bumper channel. Its central tread meets the flat bed."""
    # Outside longitudinal position, bottom, top, inset direction and thickness
    # are specified independently at each bend around the quarter panel.
    # Carry the outer cap up over the departure corner while leaving the full
    # central passenger entry at (or just below) the floor line.
    stations = (
        (0.000, -2.780, 0.679, 0.896, 0.000, 1.000, 0.252),
        (0.722, -2.780, 0.679, 0.896, 0.000, 1.000, 0.248),
        (0.858, -2.777, 0.710, 0.896, 0.000, 1.000, 0.222),
        (0.931, -2.774, 0.745, 0.902, -0.040, 1.000, 0.202),
        (0.985, -2.772, 0.872, 1.019, -0.140, 0.990, 0.178),
        (1.043, -2.791, 1.023, 1.219, -0.280, 0.960, 0.148),
        (1.104, -2.790, 1.034, 1.227, -0.364, 0.932, 0.136),
        (1.118, -2.762, 1.030, 1.224, -0.939, 0.343, 0.147),
        (1.124, -2.707, 1.015, 1.222, -1.000, 0.000, 0.151),
        (1.128, -2.673, 0.995, 1.205, -1.000, 0.000, 0.150),
        (1.140, -2.545, 0.929, 1.167, -1.000, 0.000, 0.125),
        (1.126, -2.498, 0.907, 1.150, -1.000, 0.000, 0.100),
    )
    if lod == 1:
        stations = tuple(stations[i] for i in (0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 11))
    elif lod == 2:
        stations = tuple(stations[i] for i in (0, 1, 3, 4, 5, 6, 7, 9, 11))
    folds = ((0, 1, 2, 3, 4, 5, 6), (0, 1, 2, 3, 5, 6), (0, 1, 2, 3, 5, 6))[lod]
    stations = [
        (-x, z, lo, hi, -ix, iz, thick)
        for x, z, lo, hi, ix, iz, thick in reversed(stations[1:])
    ] + list(stations)
    rows = []
    for x, z, lo, hi, ix, iz, thick in stations:
        # First two folds define the rolled top. The lower half tapers inward to
        # a wide underside bearing on the frame. Rear, side and underside faces
        # share their edges right around each corner, including at the mitres.
        # Short outer mitres turn about a shared inner corner. Offsetting each
        # mitre by its own normal would cross the concealed wall at the turn.
        inner = {
            1.043: (0.997, -2.653),
            1.104: (1.000, -2.648),
            1.118: (1.001, -2.641),
            1.124: (1.005, -2.615),
            1.128: (1.011, -2.593),
            1.140: (1.029, -2.507),
            1.126: (1.020, -2.477),
        }.get(abs(x))
        if inner:
            ix = ((inner[0] if x > 0 else -inner[0]) - x) / thick
            iz = (inner[1] - z) / thick
        profile = (
            (thick, hi - 0.006),
            (0.022, hi),
            (0.000, hi - 0.018),
            (0.012, lo + 0.038),
            (0.041, lo + 0.009),
            (0.062, lo),
            (thick, lo + 0.028),
        )
        rows.append([V((x + ix * d, y, z + iz * d)) for d, y in profile])
    for i, (a, b) in enumerate(zip(rows, rows[1:])):
        x, z, lo, hi, ix, iz, thick = stations[i]
        nx, nz = -ix - stations[i + 1][4], -iz - stations[i + 1][5]
        normals = (
            (0, 1, 0),
            (nx, 1, nz),
            (nx, 0, nz),
            (nx, -0.6, nz),
            (nx, -1, nz),
            (0, -1, 0),
            (-nx, 0, -nz),
        )
        for position, j in enumerate(folds):
            k = folds[(position + 1) % len(folds)]
            normal = normals[j]
            p.face([a[j], a[k], b[k], b[j]], "graphite", normal)
    p.face([rows[0][i] for i in folds], "liner", (0, 0, 1))
    p.face([rows[-1][i] for i in folds], "liner", (0, 0, 1))

    # The attached crossmember closes the cavity between the tread, frame tips
    # and load-floor pressing. Its sloping belly is visible below the rear axle.
    cross = (
        (-2.659, 0.778, 0.728, 0.883),
        (-2.604, 0.786, 0.720, 0.858),
        (-2.470, 0.702, 0.690, 0.832),
        (-2.424, 0.660, 0.668, 0.817),
    )
    p.section(
        [z for z, w, lo, hi in cross],
        [
            [
                (-w + 0.065, lo),
                (w - 0.065, lo),
                (w, lo + 0.029),
                (w, hi - 0.015),
                (w - 0.019, hi),
                (-w + 0.019, hi),
                (-w, hi - 0.015),
                (-w, lo + 0.029),
            ]
            for z, w, lo, hi in cross
        ],
        "liner",
    )


def refined_cab(l, parts):
    """Build the cab shell, crew tub and the two open-back sides of the bed."""
    p = parts["Body"]
    glass = parts["Glass"]
    original = p.height_offset
    old_glass = glass.height_offset
    p.height_offset = original + CAB_RISE
    glass.height_offset = old_glass + CAB_RISE
    _cab_glazing(p, glass, l)
    for s in (-1, 1):
        _door(p, s, l)
    _rear_cab_frame(p, l)
    glass.height_offset = old_glass
    p.height_offset = original + BED_RISE
    _deck_floor(p, l)
    p.height_offset = original
    # Cross-member closes the 60 mm rise from cargo deck to cab threshold.
    p.section(
        [-0.772, -0.717, -0.661],
        [
            [(-0.958, 0.877), (0.958, 0.877), (0.957, 0.962), (-0.957, 0.962)],
            [(-0.978, 0.882), (0.978, 0.882), (0.972, 0.998), (-0.972, 0.998)],
            [(-0.937, 0.894), (0.937, 0.894), (0.934, 0.989), (-0.934, 0.989)],
        ],
        "liner",
    )
    for s in (-1, 1):
        _rocker(p, s, l)
        _bedside(p, s, l)
    _rear_bumper(p, l)
