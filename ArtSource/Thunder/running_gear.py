"""Rounded flotation tyres, pressed wheel discs and the truck's articulated suspension.

Coordinates use metres in the existing chassis X/up/forward frame. The crown
and all three LODs share the controller's contact radius. One outer wheel is
exported and the prefab instances it four times.
"""

from math import cos, pi, sin
from geometry import V
from wheel_profile import CONTACT_RADIUS, PRESSED_RIM, SECTION_WIDTH, TREAD_PITCHES, tread_sections

HUBS = [
    (-1.249793, 0.4876, 1.6655),
    (1.249793, 0.4876, 1.6655),
    (-1.233298, 0.4876, -1.7237),
    (1.233298, 0.4876, -1.7237),
]


def tyre(p, center, l, relief=False):
    c = V(center)
    sides = 36 if relief else (36, 28, 21)[l]
    raised_tread = l == 0 or relief

    def point(x, radius, angle):
        return c + V((x, radius * cos(angle), radius * sin(angle)))

    def radial(angle):
        return V((0, cos(angle), sin(angle)))

    def shell(profile, segments=sides):
        """Lathe rows run from the outboard bead, over the crown, to the inside."""
        arc = 2 * pi / segments
        for (x0, r0, tile), (x1, r1, _) in zip(profile, profile[1:]):
            for i in range(segments):
                a = i * arc
                pts = [
                    point(x0, r0, a),
                    point(x0, r0, a + arc),
                    point(x1, r1, a + arc),
                    point(x1, r1, a),
                ]
                normal = V((r0 - r1, 0, 0)) + radial(a + arc * 0.5) * (x1 - x0)
                if not raised_tread and min(r0, r1) >= 0.492:
                    # A complete four-pitch print every sector. The UV follows
                    # wheel rotation, continuously across both rounded shoulders.
                    count = segments // 7
                    u0, u1 = (i % count) / count, ((i % count) + 1) / count
                    v0, v1 = 0.5 + x0 / SECTION_WIDTH, 0.5 + x1 / SECTION_WIDTH
                    p.face(pts, "distance_tread", normal, True,
                           [(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
                elif tile == "rubber" and r0 > 0.335 and r1 > 0.335:
                    # Four rows of shoulder lugs share this repeated mould sector.
                    # The UV follows the casing around the axle at every LOD.
                    sector = sides // 7 if l else 4
                    u0 = (i % sector) / sector
                    v0 = min(1, max(0, (r0 - 0.335) / 0.210))
                    v1 = min(1, max(0, (r1 - 0.335) / 0.210))
                    p.face(
                        pts,
                        "sidewall",
                        normal,
                        True,
                        [(u0, v0), (u0 + 1 / sector, v0), (u0 + 1 / sector, v1), (u0, v1)],
                    )
                else:
                    p.face(pts, tile, normal, True)

    # The casing bulges below the shoulder, then rolls around to a gently
    # crowned tread bed. Outside the circumferential ribs the rubber is smooth.
    # The 454 mm section has a broad crown and a rounded sidewall. The bead
    # seats over a 338 mm-radius rim; the inner hub still meets the upright.
    casing = [
        (0.145, 0.309, "gasket"),
        (0.166, 0.318, "rubber"),
        (0.178, 0.341, "rubber"),
        (0.188, 0.360, "rubber"),
        (0.193, 0.366, "gasket"),
        (0.190, 0.372, "rubber"),
        (0.211, 0.401, "rubber"),
        (0.223, 0.435, "rubber"),
        (0.227, 0.463, "rubber"),
        (0.224, 0.492, "rubber"),
        (0.216, 0.520, "rubber"),
        (0.205, 0.543, "sipe"),
        (0.187, 0.566, "sipe"),
        (0.162, 0.584, "sipe"),
        (0.137, 0.595, "sipe"),
        (0.102, 0.603, "sipe"),
        (0.060, 0.606, "sipe"),
        (0.000, 0.607, "sipe"),
    ]
    if relief:
        casing = [casing[i] for i in (0, 1, 2, 3, 6, 8, 10, 12, 13, 15, 17)]
    elif l == 0:
        casing = [casing[i] for i in (0, 1, 2, 3, 6, 7, 8, 10, 11, 12, 13, 15, 17)]
    else:
        indices = (0, 2, 8, 9, 12, 14, 17) if l == 1 else (0, 8, 9, 12, 14, 17)
        casing = [casing[i] for i in indices]
        casing = [
            (x, r + (CONTACT_RADIUS - 0.607) * min(1, max(0, (r - 0.493) / 0.108)), k)
            for x, r, k in casing
        ]
    shell([(-x, r, k) for x, r, k in casing] + list(reversed(casing[:-1])))

    # Shoulder lugs wrap down the sidewall. A section is axial position,
    # radius at the surface, angular offset and half width in tread pitches.
    # The close pitch and shallow grooves preserve a continuous rolling surface.
    if raised_tread:
        pitch = 2 * pi / TREAD_PITCHES

        def block(sign, phase, profile, sections):
            # A low, hard-cut lug with clipped corners. Its top is tessellated
            # where it rolls over the shoulder. The angle changes at each
            # section; the crisp perimeter separates the crown from the cut.
            shape = [profile[k] for k in sections]
            outer, inner = [], []
            for x, r, lead, trail in shape:
                lo = phase + lead * pitch
                hi = phase + trail * pitch
                outer.append((point(sign * x, r, lo), point(sign * x, r, hi)))
                ax = max(0, x - 0.007 * min(1, (x / 0.16) ** 3))
                inner.append(
                    (
                        point(sign * ax, r - 0.024, lo - 0.030 * pitch),
                        point(sign * ax, r - 0.024, hi + 0.030 * pitch),
                    )
                )
            for j in range(len(shape) - 1):
                a, b = outer[j], outer[j + 1]
                ca = phase + (sum(shape[j][2:]) + sum(shape[j + 1][2:])) * pitch * 0.25
                norm = radial(ca) * (shape[j + 1][0] - shape[j][0]) + V(
                    (sign * (shape[j][1] - shape[j + 1][1]), 0, 0)
                )
                p.face(
                    [a[0], b[0], b[1], a[1]],
                    "tread",
                    norm,
                    uv=[
                        (0, sections[j] / len(profile)),
                        (0, sections[j + 1] / len(profile)),
                        (1, sections[j + 1] / len(profile)),
                        (1, sections[j] / len(profile)),
                    ],
                )
                tangent = V((0, -sin(ca), cos(ca)))
                for k in (0, 1):
                    p.face(
                        [a[k], b[k], inner[j + 1][k], inner[j][k]],
                        "sipe",
                        tangent * (2 * k - 1),
                        True,
                    )
            for j in (0, len(shape) - 1):
                p.face(
                    [*outer[j], inner[j][1], inner[j][0]],
                    "sipe",
                    V((sign * (-1 if j == 0 else 1), 0, 0)),
                    True,
                )

        centre_sections = (0, 1, 3) if relief else (0, 1, 2, 3)
        shoulder_sections = (0, 1, 3, 4) if relief else (0, 1, 2, 3, 4)
        for i in range(TREAD_PITCHES):
            for sign in (-1, 1):
                phase = pitch * (i + (0.48 if sign > 0 else 0))
                centre, shoulder = tread_sections(i)
                block(sign, phase, centre, centre_sections)
                block(sign, phase + pitch * 0.49, shoulder, shoulder_sections)

    # Flared flange, deep bead seat and machined inside lip. The dark inside
    # face uses the same recessed barrel as the outside. Its centre is open.
    for sign in (-1, 1):
        rim = [
            (sign * 0.073, 0.274, "rim"),
            (sign * 0.116, 0.300, "rim"),
            (sign * 0.163, 0.313, "rim"),
            (sign * 0.175, 0.322, "edge"),
            (sign * 0.177, 0.334, "rim"),
            (sign * 0.161, 0.338, "rim"),
            (sign * 0.147, 0.327, "shadow"),
            (sign * 0.067, 0.303, "shadow"),
        ]
        if not raised_tread:
            rim = [rim[i] for i in (0, 2, 3, 4, 6)]
        elif sign > 0:
            rim = [rim[i] for i in (0, 2, 4, 5, 6)]
        segments = 16 if (relief and sign > 0) else sides
        shell(rim if sign < 0 else rim[::-1], segments)

    # Every LOD retains the pressed bowl and open vents in front of the brake disc.
    wedge = 2 * pi / 8

    def press_sector(a, pressing):
        for sign in (-1, 1):
            for (r0, x0, w0), (r1, x1, w1) in zip(pressing, pressing[1:]):
                va0 = a + sign * w0 * wedge
                va1 = a + sign * w1 * wedge
                pts = [
                    point(-x0, r0, va0),
                    point(-x0, r0, a + sign * 0.5 * wedge),
                    point(-x1, r1, a + sign * 0.5 * wedge),
                    point(-x1, r1, va1),
                ]
                p.face(
                    pts,
                    "rim",
                    V((-1, 0, 0)) + radial(a) * (x0 - x1) / (0.001 + r1 - r0),
                    True,
                )
                if w0 + w1 > 0:
                    p.face(
                        [
                            pts[0],
                            pts[3],
                            point(-x1 + 0.018, r1, va1),
                            point(-x0 + 0.018, r0, va0),
                        ],
                        "steel",
                        -sign * V((0, -sin(a), cos(a))),
                        True,
                    )

    pressing = PRESSED_RIM if raised_tread else [PRESSED_RIM[i] for i in (0, 1, 3, 4, 6, 7)]
    for j in range(8):
        press_sector(j * wedge, pressing)

    p.tube(point(-0.040, 0, 0), point(-0.054, 0, 0), 0.276, "steel", 32 if raised_tread else 16)
    hub_sides = 24 if raised_tread else 16
    cap_sides = 16 if raised_tread else 10
    if l == 2:
        # At 15 m the eight small nuts fit on the actual front face of the boss.
        shell([(-0.139, 0.105, "rim"), (-0.117, 0.119, "rim")], hub_sides)
        cap_angle = 2 * pi / hub_sides
        for i in range(hub_sides):
            a = i * cap_angle
            ring = [(0.066, a), (0.105, a), (0.105, a + cap_angle), (0.066, a + cap_angle)]
            p.face([point(-0.139, r, angle) for r, angle in ring], "rimface", V((-1, 0, 0)),
                   uv=[(0.5 + 0.49 * r / 0.275 * sin(angle),
                        0.5 + 0.49 * r / 0.275 * cos(angle)) for r, angle in ring])
    else:
        p.tube(point(-0.117, 0, 0), point(-0.139, 0, 0), 0.119, "rim", hub_sides, r2=0.105)
    p.tube(point(-0.139, 0, 0), point(-0.148, 0, 0), 0.066, "graphite", cap_sides)
    p.tube(point(-0.148, 0, 0), point(-0.167, 0, 0), 0.055, "rim", cap_sides, r2=0.048)
    p.tube(point(-0.055, 0, 0), point(0.164, 0, 0), 0.074, "graphite", 16 if raised_tread else 10)
    p.tube(point(0.157, 0, 0), point(0.198, 0, 0), 0.067, "steel", 12 if raised_tread else 8, r2=0.051)
    if l < 2:
        for i in range(8):
            a = (i + 0.5) * wedge
            p.tube(point(-0.124, 0.093, a), point(-0.147, 0.093, a), 0.014, "steel",
                   6 if raised_tread else 4, r2=0.0115)


def suspension_pins(wheel):
    """Chassis pin and wheel-side pin for each rigid arm and the coilover."""
    x, y, z = HUBS[wheel]
    side = 1 if x > 0 else -1
    rear = wheel >= 2
    lower_base = V((side * 0.460, 0.510, z))
    upper_base = V((side * 0.600, 0.833, z))
    # Upright brackets extend out with the wheel track. Each centred shaft
    # still passes through the same part of the hub, independently of steer.
    lower_joint = V((x - side * 0.211, y - 0.045, z))
    upper_joint = V((x - side * 0.201, y + 0.164, z))
    eye = V((side * (0.894 if rear else 0.745), 1.407 if rear else 1.518, z))
    foot_x = side * (0.765 if rear else 0.755)
    lever = (foot_x - lower_base.x) / (lower_joint.x - lower_base.x)
    foot = lower_base.lerp(lower_joint, lever)
    return (lower_base, lower_joint), (upper_base, upper_joint), (eye, foot)


def _shock_head(chassis, eye, side, rear, level):
    up = V((0, 1, 0))
    fore = V((0, 0, 1))
    # This saddle is part of the fixed wheelhouse. Its upper flange laps the
    # structural return at the top of the opening. Two short cheeks cradle
    # the eye pin and leave the body and working turns of the coil exposed.
    height = 0.065 if rear else 0.077
    radial = (12, 9, 6)[level]
    chassis.tube(
        eye + up * 0.034,
        eye + up * (height - 0.012),
        0.054,
        "graphite",
        radial,
        r2=0.079,
    )
    chassis.tube(
        eye + up * (height - 0.013), eye + up * height, 0.081, "steel", radial, r2=0.088
    )
    if level == 2:
        return
    for direction in (-1, 1):
        cheek = [
            eye + V((side * x, y, direction * 0.060))
            for x, y in (
                (-0.050, 0.052),
                (0.042, 0.052),
                (0.045, 0.007),
                (0.030, -0.030),
                (-0.014, -0.037),
                (-0.040, -0.021),
            )
        ]
        chassis.plaque(cheek, (0, 0, direction), 0.013, "steel", "graphite")
    chassis.tube(eye - fore * 0.068, eye + fore * 0.068, 0.023, "edge", radial)
    if level == 0:
        for sign in (-1, 1):
            centre = eye + fore * (sign * 0.070)
            chassis.tube(
                centre - fore * 0.003, centre + fore * 0.003, 0.033, "graphite", 8
            )


def suspension(l, parts):
    chassis = parts["FixedGear"]
    near = l == 0
    z_axis = V((0, 0, 1))
    for i, (x, y, z) in enumerate(HUBS):
        side = 1 if x > 0 else -1
        rear = i >= 2
        (lower_base, lower_joint), (upper_base, upper_joint), (eye, foot) = (
            suspension_pins(i)
        )
        _shock_head(chassis, eye, side, rear, 0 if near else 2)
        if l == 2:
            # The far skin blends each coilover between the chassis and its
            # unsteered hub using the lower wishbone lever fraction.
            axis = (foot - eye).normalized()
            length = (foot - eye).length
            spring = parts["Spring" + str(i)]
            spring.tube(eye, foot, 0.036, "edge", 6)
            spring.tube(
                eye + axis * 0.006, eye + axis * (length * 0.48), 0.057, "steel", 7
            )
            for pos in (eye + axis * 0.058, foot - axis * 0.068):
                spring.tube(
                    pos - axis * 0.014, pos + axis * 0.014, 0.091, "graphite", 7
                )
            _shock_winding(spring, eye, foot, l)
            continue
        if l == 1:
            # Retain both wishbones on their original rig, the sliding chrome
            # rod and the helix. Individual pin caps disappear at this scale.
            for label, base, joint, spread, width in (
                    ("Lower", lower_base, lower_joint, .232, .052),
                    ("Upper", upper_base, upper_joint, .175, .041)):
                arm = parts[label + str(i)]
                for sign in (-1, 1):
                    start = base + sign * spread * z_axis
                    end = joint if label == "Lower" else joint + V((side*.040,-.075,0))
                    elbow = start.lerp(end, .53)
                    elbow.z = z + sign * spread * .13
                    if label == "Upper":
                        elbow.y -= .105
                    arm.sweep((start, elbow, end), width, "steel" if label == "Lower" else "graphite", 5)
                arm.tube(joint, joint + V((side*.19,0,0)), .048, "graphite", 6)
            axis = foot - eye
            parts["Sleeve" + str(i)].tube(eye, eye + axis*.54, .062, "steel", 8)
            parts["Rod" + str(i)].tube(foot, foot - axis*.64, .032, "reflect", 7)
            spring = parts["Spring" + str(i)]
            for t in (.065,.927):
                spring.tube(eye + axis*(t-.01), eye + axis*(t+.01), .094, "graphite", 8)
            _shock_winding(spring, eye, foot, l)
            continue
        for label, base, joint, spread in [
            ("Lower", lower_base, lower_joint, 0.232),
            ("Upper", upper_base, upper_joint, 0.175),
        ]:
            arm = parts[label + str(i)]
            lower = label == "Lower"
            for direction in (-1, 1):
                start = base + direction * spread * z_axis
                end = joint
                axis = (end - start).normalized()
                across = (z_axis - axis * z_axis.dot(axis)).normalized()
                depth = axis.cross(across).normalized()
                if depth.y < 0:
                    depth = -depth
                # Broad pressed box sections with a flared clevis at one end
                # and a short tapered neck where each arm meets the ball joint.
                rows = []
                for t, width, height in [
                    (0, 0.047, 0.032),
                    (0.19, 0.059, 0.036),
                    (0.64, 0.046, 0.031),
                    (0.91, 0.038, 0.027),
                    (1, 0.054, 0.029),
                ]:
                    h = height * (1 if lower else 0.77)
                    w = width * (1 if lower else 0.72) * (1 - 0.38 * min(t * 1.4, 1))
                    p0 = start.lerp(end, t)
                    p0.z = z + direction * spread * (1 - t) ** 5
                    if not lower:
                        p0.y -= 0.144 * sin(pi * t)
                        p0.x += side * 0.040 * t
                        p0.y -= 0.075 * t
                    rows.append(
                        [
                            p0 + across * w * a + depth * h * b
                            for a, b in [
                                (-0.74, -1),
                                (0.76, -1),
                                (1, -0.58),
                                (1, 0.58),
                                (0.7, 1),
                                (-0.7, 1),
                                (-1, 0.58),
                                (-1, -0.58),
                            ]
                        ]
                    )
                arm.skin(rows, "steel" if lower else "graphite")
                arm.tube(
                    start - z_axis * 0.046,
                    start + z_axis * 0.046,
                    0.049 if lower else 0.042,
                    "graphite",
                    10 if near else 8,
                )
                if near:
                    arm.tube(
                        start - z_axis * 0.054,
                        start + z_axis * 0.054,
                        0.028,
                        "steel",
                        8,
                    )
            cap = joint if lower else joint + V((side * 0.040, -0.075, 0))
            arm.tube(cap - V((0, 0.019, 0)), cap + V((0, 0.019, 0)), 0.042, "steel", 10)
        # Integral coilover has a fixed upper cylinder, a polished sliding rod
        # at the lower joint, a pair of spring dishes and a wound steel spring.
        axis = (foot - eye).normalized()
        length = (foot - eye).length
        barrel_length = length * 0.54
        rod_length = length * 0.64
        sh = parts["Sleeve" + str(i)]
        rod = parts["Rod" + str(i)]
        spring = parts["Spring" + str(i)]
        sh.tube(
            eye - z_axis * 0.046,
            eye + z_axis * 0.046,
            0.050,
            "graphite",
            12 if near else 8,
        )
        sh.tube(
            eye + axis * 0.020,
            eye + axis * 0.110,
            0.047,
            "steel",
            12 if near else 8,
            r2=0.065,
        )
        sh.tube(
            eye + axis * 0.108,
            eye + axis * (barrel_length - 0.021),
            0.063,
            "steel",
            14 if near else 9,
            r2=0.059,
        )
        sh.tube(
            eye + axis * (barrel_length - 0.029),
            eye + axis * (barrel_length - 0.008),
            0.066,
            "graphite",
            14 if near else 9,
            r2=0.059,
        )
        sh.tube(
            eye + axis * (barrel_length - 0.009),
            eye + axis * barrel_length,
            0.050,
            "edge",
            12 if near else 8,
            r2=0.041,
        )
        rod.tube(foot, foot - axis * rod_length, 0.032, "reflect", 12 if near else 8)
        rod.tube(
            foot, foot - axis * 0.102, 0.051, "graphite", 12 if near else 8, r2=0.043
        )
        rod.tube(
            foot - z_axis * 0.044,
            foot + z_axis * 0.044,
            0.052,
            "graphite",
            12 if near else 8,
        )
        rod.tube(foot - z_axis * 0.053, foot + z_axis * 0.053, 0.024, "steel", 8)
        # Offset ball joint elbows continue inboard of the rubber shoulder to
        # the back of the hub barrel. These follow the existing lower-arm bone.
        arm = parts["Lower" + str(i)]
        for j in (-1, 1):
            clevis = foot + z_axis * j * 0.052
            arm.tube(
                clevis - V((0, 0.025, 0)), clevis + V((0, 0.018, 0)), 0.035, "steel", 8
            )
        arm.tube(
            lower_joint,
            lower_joint + V((side * 0.060, 0.051, 0)),
            0.057,
            "graphite",
            12 if near else 8,
            r2=0.045,
        )
        for pos, sense in ((eye + axis * 0.058, 1), (foot - axis * 0.068, -1)):
            spring.tube(
                pos - axis * (0.024 * sense),
                pos,
                0.072,
                "graphite",
                16 if near else 10,
                r2=0.101,
            )
            spring.tube(
                pos,
                pos + axis * (0.010 * sense),
                0.101,
                "steel",
                16 if near else 10,
                r2=0.098,
            )
        _shock_winding(spring, eye, foot, l)


def _shock_winding(spring, eye, foot, level):
    axis = (foot - eye).normalized()
    length = (foot - eye).length
    u = axis.cross(V((0, 0, 1))).normalized()
    v = axis.cross(u)
    steps = (80, 37, 23)[level]
    turns = (7.1, 6.75, 5.20)[level]
    path = []
    for j in range(steps + 1):
        t = j / steps
        along = t - 0.53 * sin(2 * pi * t) / (2 * pi)
        angle = 2 * pi * turns * t
        path.append(
            eye
            + axis * (0.066 + (length - 0.142) * along)
            + 0.081 * (u * cos(angle) + v * sin(angle))
        )
    spring.sweep(path, (0.0185, 0.019, 0.021)[level], "coil", (7, 4, 3)[level])


def equipment(l, parts):
    p = parts["Handwheel"]
    c = V((0.510, 1.3495, 0.6002))
    x = V((1, 0, 0))
    y = V((0, 0.93969, 0.34202))
    axis = x.cross(y)
    n = 32 if l == 0 else 20
    r = 0.185
    p.sweep(
        [c + r * (x * cos(i * 2 * pi / n) + y * sin(i * 2 * pi / n)) for i in range(n)],
        0.019,
        "gasket",
        8 if l == 0 else 6,
        True,
    )
    for a in [0.18, pi - 0.18, 1.5 * pi]:
        end = c + r * (x * cos(a) + y * sin(a))
        p.tube(c + axis * 0.012, end, 0.018, "steel", 7)
    p.tube(c - axis * 0.021, c + axis * 0.022, 0.055, "graphite", 12)
    # Centre of the stowed throat, tip and cable eye are the actual original grapple hardpoints.
    h = parts["Hook"]
    h.tube((0, 0.968, 2.708), (0, 0.968, 2.996), 0.044, "steel", 12 if l == 0 else 8)
    h.tube((0, 0.968, 2.987), (0, 0.968, 3.103), 0.087, "graphite", 12, 0.038)
    h.tube((0, 0.968, 3.102), (0, 0.968, 3.138), 0.034, "edge", 10, 0.007)
    for a in [0, 2 * pi / 3, 4 * pi / 3]:
        v = V((cos(a), sin(a), 0))
        back = V((0, 0.968, 2.868))
        tip = V((0, 0.968, 3.073))
        h.sweep(
            [tip + v * 0.034, back + v * 0.112, back + V((0, 0, -0.036)) + v * 0.096],
            0.020,
            "steel",
            7,
        )
