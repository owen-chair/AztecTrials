"""Stamped triangular air extractor below each A-pillar. Chassis space is X/up/forward."""

from math import cos, sin, pi, sqrt
from mathutils import Vector


def _area(edge_a, edge_b, point):
    return (edge_b.z - edge_a.z) * (point.y - edge_a.y) - (edge_b.y - edge_a.y) * (
        point.z - edge_a.z
    )


def _half(poly, a, b, keep_inside):
    out = []
    prev = poly[-1]
    last = _area(a, b, prev) * (1 if keep_inside else -1)
    for cur in poly:
        dist = _area(a, b, cur) * (1 if keep_inside else -1)
        if (dist > 0) != (last > 0):
            out.append(prev.lerp(cur, last / (last - dist)))
        if dist >= 0:
            out.append(cur)
        prev, last = cur, dist
    # Clipping through an existing corner may produce the same point twice.
    return [v for i, v in enumerate(out) if (v - out[i - 1]).length_squared > 1e-13]


def cheek_face(p, corners, mouth, material, normal):
    """Emit the painted sheet around the hole, on either side of the truck."""
    # Work in forward/height coordinates. Both sides use the same template
    # even though Unity needs opposite winding on the left and right skins.
    inside = list(corners)
    kept = []
    for a, b in zip(mouth, mouth[1:] + mouth[:1]):
        if not inside:
            break
        signs = [_area(a, b, point) for point in inside]
        if max(signs) < 0:
            p.face(corners, material, normal)
            return
        if min(signs) < 0:
            outside = _half(inside, a, b, False)
            if len(outside) >= 3:
                kept.append(outside)
            inside = _half(inside, a, b, True)
    for poly in kept:
        p.face(poly, material, normal)


# Two adjacent sheet faces meet just ahead of the intake. Both use the same
# draft angle in height. The crease between them is straight from top to flange.
def wing_side_x(z, y):
    return (1.085 + 0.225 * (min(z, 1.37) - 1.02)
            + 0.020 * max(0.0, z - 1.37) - 0.180 * (y - 1.74))


def cowl_wing_row(row, s, z):
    """Connect the sill below the A-pillar to the wing with planar pressings."""
    if z >= 1.86:
        return row
    # The wing starts at the lower hem of the bonnet. Extend that sheet
    # outwards with a single shallow crossfall past the vent. The height is
    # taken from the bonnet on every section, including behind its rear seam.
    if z < 1.100:
        edge_z = 0.963 + (z - 0.792) * (1.226 - 0.963) / (1.100 - 0.792)
    elif z < 1.37:
        edge_z = 1.226 + (z - 1.100) * (1.370 - 1.226) / (1.370 - 1.100)
    else:
        edge_z = z
    hem = row[1]
    slope = 0.105
    width = wing_side_x(edge_z, hem.y - 0.014) - 0.012 - abs(hem.x)
    h = hem.y - slope * width / (1.0 - 0.180 * slope)
    shoulder = Vector((s * wing_side_x(edge_z, h - 0.014), h - 0.014, edge_z))
    outer = shoulder + Vector((-s * 0.012, 0.014, 0))
    # Run back into the existing headlamp shoulder ahead of the fixed join.
    if z > 1.6655:
        join = (z - 1.6655) / (1.86 - 1.6655)
        outer = outer.lerp(row[4], join)
        shoulder = shoulder.lerp(row[6], join)
    for i, f in ((2, 0.40), (3, 0.94)):
        row[i] = row[1].lerp(outer, f)
    row[4] = outer
    row[5] = shoulder + Vector((-s * 0.004, 0.009, 0))
    row[6] = shoulder
    # Lower edge of the bonnet-side return. The short cross seam between the
    # movable sheet and the fixed vent panel terminates on this rail.
    foot = shoulder.lerp(row[8], min(0.90, 0.073 / max(0.001, shoulder.y - row[8].y)))
    foot.x = s * wing_side_x(foot.z, foot.y)
    row[7] = foot
    return row


# Rounded/chamfered corners of the stamped triangular opening in forward/up
# coordinates. Its lower end follows the folded return into the door cut.
OPENING = (
    (0.9397, 1.4256),
    (0.9487, 1.4220),
    (0.9590, 1.4319),
    (1.1359, 1.6079),
    (1.1545, 1.6322),
    (1.1532, 1.6439),
    (1.1428, 1.6538),
    (1.0269, 1.6655),
    (1.0117, 1.6583),
    (1.0021, 1.6367),
    (0.9390, 1.4517),
)


def _perforations(p, edge, point, normal):
    """Cut a staggered hex field. Each cell shares a rim with its neighbours."""
    za = min(v.z for v in edge)
    ya = min(v.y for v in edge)
    zb = max(v.z for v in edge)
    yb = max(v.y for v in edge)
    r = 0.0130
    step = sqrt(3) * r
    tile_area = 1.5 * sqrt(3) * r * r
    for j in range(int((yb - ya) / (1.5 * r)) + 3):
        y = ya + (j - 0.5) * 1.5 * r
        for k in range(int((zb - za) / step) + 4):
            z = za + (k - 1 + 0.5 * (j % 2)) * step
            cell = [
                Vector(
                    (
                        0,
                        y + r * sin(pi / 6 + a * pi / 3),
                        z + r * cos(pi / 6 + a * pi / 3),
                    )
                )
                for a in range(6)
            ]
            for i, a in enumerate(edge):
                cell = _half(cell, a, edge[(i + 1) % len(edge)], True)
                if len(cell) < 3:
                    break
            if len(cell) < 3:
                continue
            area = (
                abs(
                    sum(
                        a.z * b.y - b.z * a.y for a, b in zip(cell, cell[1:] + cell[:1])
                    )
                )
                / 2
            )
            outside = [point(v.z, v.y, 0) for v in cell]
            if area < tile_area * 0.57:
                p.face(outside, "graphite", normal)
                continue
            center = sum(cell, Vector()) / len(cell)
            hole = [center.lerp(v, 0.745) for v in cell]
            inside = [point(v.z, v.y, 0) for v in hole]
            throat = [point(v.z, v.y, -0.004) for v in hole]
            for i, u in enumerate(outside):
                ix = (i + 1) % len(cell)
                p.face((u, outside[ix], inside[ix], inside[i]), "graphite", normal)
                wall_n = (
                    normal * 0.12
                    + (
                        point(center.z, center.y, 0) - (inside[i] + inside[ix]) * 0.5
                    ).normalized()
                )
                p.face((inside[i], inside[ix], throat[ix], throat[i]), "gasket", wall_n)


def cowl_cheek(p, l, s):
    """Stamp the panel and punch the inset grille into both sides of the cowl."""
    # The perforated insert is pressed into the same plane as its parent skin.
    # Position each contour by its actual inset into that face.
    normal = Vector((s, 0.180, -0.225)).normalized()
    cz, cy = 1.0360, 1.5661

    def scaled(scale):
        return [(cz + (z - cz) * scale, cy + (y - cy) * scale) for z, y in OPENING]

    def surface(z, y, depth=0):
        return Vector((s * (wing_side_x(z, y) + depth / abs(normal.x)), y, z))

    def contour(scale, depth):
        return [surface(z, y, depth) for z, y in scaled(scale)]

    def plane(z, y, offset):
        return surface(z, y, -0.015 + offset)

    def bridge(a, b, material, inward=False):
        center = sum(b, Vector()) / len(b)
        for i, u in enumerate(a):
            j = (i + 1) % len(a)
            n = (
                normal
                if not inward
                else normal * 0.18 + (center - (u + a[j]) * 0.5).normalized()
            )
            p.face((u, a[j], b[j], b[i]), material, n)

    edge = contour(1.0, 0.0)
    bevel = contour(0.975, -0.002)
    lip = contour(0.925, -0.005)
    seat = [plane(z, y, 0) for z, y in scaled(0.878)]
    back = [plane(z, y, -0.020) for z, y in scaled(0.889)]
    bridge(edge, bevel, "paint")
    bridge(bevel, lip, "paint")
    bridge(lip, seat, "gasket", True)
    if l == 0:
        _perforations(p, seat, plane, normal)
        bridge(seat, back, "shadow", True)
    # Individual holes are below pixel size at the next LOD. Bake their
    # appearance into the existing atlas but keep the lip and sunk field.
    cover = back if l == 0 else seat
    za, zb = min(v.z for v in cover), max(v.z for v in cover)
    ya, yb = min(v.y for v in cover), max(v.y for v in cover)
    p.face(
        cover,
        "shadow" if l == 0 else "grille",
        normal,
        uv=[
            (0.08 + 0.79 * (v.z - za) / (zb - za), 0.06 + 0.84 * (v.y - ya) / (yb - ya))
            for v in cover
        ],
    )
