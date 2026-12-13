"""Sculpt the truck steering wheel, fix the column casting and rebate the display seal.

Usage: blender -b "Khepri cockpit.blend" --python workshop_wheel.py -- "Thunder Atlas.png" output.blend
The mounted meshes can also be edited directly in Blender, then exported with export_cockpit.py.
"""

import math
import sys
from pathlib import Path

import bpy
import bmesh
from mathutils import Vector


WHEEL = Vector((0.510, 1.5395, 0.6002))
DISPLAY = Vector((0.510, 1.770, 0.853))
CAST = Vector((0.510, 1.520, 0.8259))
DEG = math.pi / 180
TILES = {
    "graphite": 0,
    "rubber": 1,
    "shadow": 5,
    "gasket": 19,
    "cab_enamel": 26,
    "dash_pad": 27,
    "bucket_vinyl": 29,
    "instrument_blank": 37,
}


def blender_coord(p):
    return (p[0], p[2], p[1])


def frame(p, angle):
    x, y, z = p
    a = angle * DEG
    return Vector(
        (x, y * math.cos(a) - z * math.sin(a), y * math.sin(a) + z * math.cos(a))
    )


def polar(r, a, z):
    return Vector((r * math.cos(a), r * math.sin(a), z))


def circle(r, z, n=64):
    return [polar(r, 2 * math.pi * i / n, z) for i in range(n)]


# Measured from the adjoining Thunder dash_pad vertices, clockwise from the
# bottom left. Matching the baked cavity values keeps the removable outer land
# continuous with the mould under warm probes as well as in daylight.
MOULD_CAVITY = (
    (-0.214, -0.0885, 0.757),
    (0.214, -0.0885, 0.718),
    (0.2295, -0.074, 0.737),
    (0.226, 0.065, 0.659),
    (0.207, 0.0885, 0.584),
    (-0.207, 0.0885, 0.616),
    (-0.226, 0.065, 0.690),
    (-0.2295, -0.074, 0.780),
)


def member(colour, point):
    # Thunder's shader stores cavity, polish and edge finish in RGB.
    if colour == "cab_enamel":
        return (0.96, 0.17, 0.06, 1)
    if colour == "dash_pad":
        nearest = min(
            MOULD_CAVITY, key=lambda s: (s[0] - point.x) ** 2 + (s[1] - point.y) ** 2
        )
        return (nearest[2], 0.071, 0, 1)
    if colour == "instrument_blank":
        return (0.74, 0, 0, 1)
    if colour == "graphite":
        return (0.96, 0.10, 0.04, 1)
    if colour == "gasket":
        return (0.76, 0.05, 0.02, 1)
    return (0.95, 0.055, 0.015, 1)


class Builder:
    def __init__(self, pivot, center, tilt, body_atlas):
        self.pivot = pivot
        self.center = center
        self.tilt = tilt
        self.body_atlas = body_atlas
        self.v = []
        self.lookup = {}
        self.f = []
        self.smooth = []
        self.uv = []
        self.colors = []

    def face(self, vertices, normal, region, smooth=False):
        pts = [Vector(p) for p in vertices]
        if (pts[1] - pts[0]).cross(pts[2] - pts[0]).dot(Vector(normal)) > 0:
            pts.reverse()
        ids = []
        tex = []
        for p in pts:
            # Smooth shared faces keep one position and vertex finish per region.
            key = (*[round(k, 7) for k in p], region)
            if key not in self.lookup:
                self.lookup[key] = len(self.v)
                self.v.append(
                    blender_coord(self.center + frame(p, self.tilt) - self.pivot)
                )
                self.colors.append(
                    member(region, p) if self.body_atlas else (0.78, 0.78, 0.78, 1)
                )
            ids.append(self.lookup[key])
            # Continuous coordinates across the grip and spokes retain the atlas grain.
            if self.body_atlas:
                idx = TILES[region]
                u = 0.5 + 0.41 * math.sin((p.x + 0.64 * p.z) * 16.0)
                v = 0.5 + 0.41 * math.sin((p.y + 0.54 * p.z) * 16.0)
                tex.append(
                    (
                        (1536 + 128 * (idx % 4) + 5 + 118 * u) / 2048,
                        (128 * (idx // 4) + 5 + 118 * v) / 2048,
                    )
                )
            else:
                # Unpolished charcoal strip in the donor atlas. Keep every UV in
                # the strip; neighbouring decorative paint has much higher polish.
                v0 = {"ink": 0.043, "seam": 0.113, "outer": 0.203}[region]
                tex.append(
                    (
                        0.521 + 0.008 * math.sin(p.x * 24 + 0.6 * p.z),
                        v0 + 0.012 * math.sin(p.y * 22 + 3 * p.z),
                    )
                )
        if len(set(ids)) < 3:
            return
        self.f.append(ids)
        self.uv.append(tex)
        self.smooth.append(smooth)

    def bridge(self, a, b, region, normal, smooth=False):
        for i in range(len(a)):
            j = (i + 1) % len(a)
            q = [a[i], a[j], b[j], b[i]]
            self.face(q, normal(i, q), region, smooth)

    def mesh(self, name):
        m = bpy.data.meshes.new(name)
        m.from_pydata(self.v, [], self.f)
        m.update()
        uv = m.uv_layers.new(name="Khepri atlas")
        col = m.color_attributes.new(name="Cavity", type="BYTE_COLOR", domain="POINT")
        for i, k in enumerate(self.colors):
            col.data[i].color_srgb = k
        for f, values, smooth in zip(m.polygons, self.uv, self.smooth):
            f.use_smooth = smooth
            for li, point in zip(f.loop_indices, values):
                uv.data[li].uv = point
        return m


def lathe(p, profile, n=32):
    """Each pair of outside profile stations describes a radial and axial chamfer."""
    for i in range(len(profile) - 1):
        r0, z0, mat = profile[i]
        r1, z1, _ = profile[i + 1]
        a, b = circle(r0, z0, n), circle(r1, z1, n)
        if r0 < 1e-8 or r1 < 1e-8:
            rim, c = (b, a[0]) if r0 < 1e-8 else (a, b[0])
            normal = (0, 0, -1 if r1 > r0 else 1)
            for j in range(n):
                p.face([rim[j], rim[(j + 1) % n], c], normal, mat, True)
        else:

            def normal(j, q):
                t = (j + 0.5) * 2 * math.pi / n
                return ((z1 - z0) * math.cos(t), (z1 - z0) * math.sin(t), r0 - r1)

            p.bridge(a, b, mat, normal, True)


def grip(p):
    # 386mm overall. A softly oval black overmould and understated inner palm
    # swell provide continuous highlights without a red alignment stripe.
    rings = []
    steps = 64
    section = 10
    for k in range(section):
        f = k * 2 * math.pi / section
        ring = []
        for i in range(steps):
            a = 2 * math.pi * i / steps
            inner = max(0, -math.cos(f))
            palm = (max(0, math.cos(2 * a)) ** 5) * inner * 0.0018
            r = 0.173 + 0.020 * math.cos(f) - palm
            z = 0.0005 + 0.019 * math.sin(f)
            ring.append(polar(r, a, z))
        rings.append(ring)
    for k, ring in enumerate(rings):
        f = (k + 0.5) * 2 * math.pi / section

        def norm(i, q):
            a = (i + 0.5) * 2 * math.pi / steps
            return (math.cos(f) * math.cos(a), math.cos(f) * math.sin(a), math.sin(f))

        p.bridge(ring, rings[(k + 1) % section], "rubber", norm, True)


def spoke(p, a, down=False):
    d = Vector((math.cos(a), math.sin(a), 0))
    tangent = Vector((-d.y, d.x, 0))
    rings = []
    for r, w, front, back, edge in [
        (0.037, 0.022, -0.017, 0.007, 0.003),
        (0.062, 0.0245, -0.019, 0.009, 0.0035),
        (0.121, 0.022 if down else 0.024, -0.014, 0.009, 0.0033),
        (0.158, 0.022 if down else 0.026, -0.011, 0.014, 0.0038),
        (0.175, 0.022 if down else 0.024, -0.009, 0.011, 0.0032),
    ]:
        cs = [
            (-w + edge, front),
            (w - edge, front),
            (w, front + edge),
            (w, back - edge),
            (w - edge, back),
            (-w + edge, back),
            (-w, back - edge),
            (-w, front + edge),
        ]
        rings.append([d * r + tangent * u + Vector((0, 0, v)) for u, v in cs])
    for r, s in zip(rings, rings[1:]):

        def normal(i, q):
            c = sum(q, Vector()) / 4
            return tangent * c.dot(tangent) + Vector((0, 0, c.z + 0.002))

        p.bridge(r, s, "graphite", normal, False)


def hub(p):
    # Closed olive button, recessed in the scalloped black surround.
    lathe(
        p,
        [
            (0, -0.042, "cab_enamel"),
            (0.024, -0.0415, "cab_enamel"),
            (0.034, -0.0395, "cab_enamel"),
            (0.036, -0.0378, "cab_enamel"),
            (0.0368, -0.035, "gasket"),
            (0.0375, -0.033, "gasket"),
            (0.040, -0.034, "graphite"),
        ],
    )
    # The black ring around the button is pierced, so each hex recess is real.
    for s in range(8):
        base = (s + 0.5) * math.pi / 4
        angles = [base + (k / 4 - 0.5) * math.pi / 4 for k in range(5)]
        contour = [polar(0.060, a, -0.032) for a in angles] + [
            polar(0.040, a, -0.034) for a in reversed(angles)
        ]
        c = polar(0.051, base, -0.033)
        inner = []
        for pos in contour:
            v = pos - c
            v.z = 0
            v.normalize()
            inner.append(c + v * 0.0041)
        p.bridge(contour, inner, "graphite", lambda i, q: (0, 0, -1))
        wall = [Vector((v.x, v.y, v.z + 0.0018)) for v in inner]
        p.bridge(inner, wall, "gasket", lambda i, q: c - sum(q, Vector()) / 4, True)
        p.face(wall, (0, 0, -1), "rubber")
        # Subdued machine screw and the tiny dark centre slot lie below the lip.
        t = Vector((math.cos(base), math.sin(base), 0))
        u = Vector((-t.y, t.x, 0))
        cc = c + Vector((0, 0, 0.00108))
        hex_top = [cc + polar(0.0029, base + i * math.pi / 3, 0) for i in range(6)]
        hex_seat = [
            cc + polar(0.0032, base + i * math.pi / 3, 0.0006) for i in range(6)
        ]
        p.bridge(hex_top, hex_seat, "graphite", lambda i, q: (0, 0, -1))
        p.face(hex_top, (0, 0, -1), "graphite")
        cc.z -= 0.0001
        p.face(
            [
                cc + t * a + u * b
                for a, b in [
                    (-0.00235, -0.00048),
                    (0.00235, -0.00048),
                    (0.00235, 0.00048),
                    (-0.00235, 0.00048),
                ]
            ],
            (0, 0, -1),
            "gasket",
        )
    lathe(
        p,
        [
            (0.060, -0.032, "graphite"),
            (0.063, -0.029, "graphite"),
            (0.0645, -0.024, "graphite"),
            (0.0645, -0.011, "graphite"),
            (0.060, 0.006, "graphite"),
            (0.048, 0.015, "gasket"),
            (0.028, 0.020, "graphite"),
            (0.028, 0.037, "graphite"),
            (0.026, 0.042, "graphite"),
            (0, 0.042, "graphite"),
        ],
    )


def box_ring(rx, ry, z, r):
    pts = []
    for sx, sy, lo in [(1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)]:
        for j in range(5):
            a = (lo + j * 22.5) * DEG
            pts.append(
                Vector(
                    (
                        sx * (rx - r) + r * math.cos(a),
                        sy * (ry - r) + r * math.sin(a),
                        z,
                    )
                )
            )
    return pts


def column(p):
    # A fixed two-piece injection-moulded cowl. The narrow throat clears the
    # spinning boss while the widest flange disappears into the olive dashboard.
    profiles = [
        (0.0305, 0.0305, 0.028, 0.029, "seam"),
        (0.037, 0.036, 0.029, 0.032, "outer"),
        (0.044, 0.041, 0.037, 0.035, "outer"),
        (0.045, 0.042, 0.059, 0.034, "seam"),
        (0.048, 0.045, 0.062, 0.035, "outer"),
        (0.067, 0.055, 0.108, 0.032, "outer"),
        (0.076, 0.060, 0.175, 0.032, "seam"),
        (0.074, 0.059, 0.177, 0.031, "outer"),
        (0.077, 0.061, 0.181, 0.032, "outer"),
        (0.082, 0.063, 0.257, 0.028, "outer"),
        (0.087, 0.066, 0.288, 0.024, "seam"),
        (0.094, 0.070, 0.293, 0.023, "outer"),
        (0.103, 0.076, 0.319, 0.022, "outer"),
        (0.103, 0.076, 0.387, 0.022, "outer"),
    ]
    rows = [box_ring(rx, ry, z, r) for rx, ry, z, r, mat in profiles]
    for a, b, info in zip(rows, rows[1:], profiles):
        # Side normals with the axial taper physically follow each section.
        def normal(i, q):
            j = (i + 1) % len(a)
            n = (a[j] - a[i]).cross(b[i] - a[i])
            return n

        p.bridge(a, b, info[4], normal, True)
    opening = box_ring(0.031, 0.031, 0.045, 0.030)
    p.bridge(
        rows[0],
        opening,
        "seam",
        lambda i, q: Vector((0, 0, 0.035)) - sum(q, Vector()) / 4,
    )
    p.face(opening, (0, 0, -1), "seam")
    p.face(rows[-1], (0, 0, 1), "outer")


def gasket(p):
    # Inner edge overlaps only the clear margin of the actual printed octagon.
    outside = [(0.214, -0.0885), (0.2295, -0.074), (0.226, 0.065), (0.207, 0.0885)]
    inside = [(0.211, -0.0784), (0.2194, -0.0700), (0.2174, 0.0375), (0.177, 0.0784)]

    def ring(side, z):
        xy = side + [(-x, y) for x, y in reversed(side)]
        return [Vector((x, y, z)) for x, y in xy]

    def scale(poly, s, sy=None):
        return [(x * s, y * (s if sy is None else sy)) for x, y in poly]

    # The donor print has particularly long 45° cuts at the top. These corners
    # seat on a black backing just below the face, inside the rectangular gasket.
    backing_edge = [(0.211, -0.0824), (0.224, -0.0700), (0.221, 0.063), (0.204, 0.0824)]
    loops = [
        ring(scale(inside, 0.997), 0.0033),
        ring(scale(inside, 0.997), 0.0012),
        ring(backing_edge, 0.0012),
        ring(scale(backing_edge, 1.003, 1.009), -0.0015),
        ring(scale(backing_edge, 1.011, 1.024), 0.0001),
        ring(outside, 0.0024),
        ring(outside, 0.016),
    ]
    for i, (a, b) in enumerate(zip(loops, loops[1:])):

        def normal(j, q):
            c = sum(q, Vector()) / 4
            return (
                (0, 0, -1)
                if i in (1, 2, 3, 4)
                else (-c.x, -c.y, 0)
                if i == 0
                else (c.x, c.y, 0)
            )

        p.bridge(
            a,
            b,
            (
                "instrument_blank",
                "instrument_blank",
                "gasket",
                "gasket",
                "dash_pad",
                "dash_pad",
            )[i],
            normal,
            False,
        )
    p.bridge(loops[-1], loops[0], "shadow", lambda i, q: (0, 0, 1))


def replace_mesh(obj, new, material):
    old = obj.data
    obj.data = new
    new.materials.append(material)
    if not old.users:
        bpy.data.meshes.remove(old)
    new.name = obj.name


def main():
    args = sys.argv[sys.argv.index("--") + 1 :]
    atlas, output = map(Path, args)
    scene = bpy.context.scene
    wheel = scene.objects["Handwheel"]
    gasket_obj = scene.objects["Instrument housing"]
    cast = scene.objects["Castings"]
    donor = cast.data.materials[0]
    material = bpy.data.materials.get("Thunder cab finish") or bpy.data.materials.new(
        "Thunder cab finish"
    )
    material.use_nodes = True
    nodes = material.node_tree.nodes
    image_node = next((n for n in nodes if n.type == "TEX_IMAGE"), None) or nodes.new(
        "ShaderNodeTexImage"
    )
    # Reuse the packed artwork on an unchanged rebuild. An updated atlas can
    # replace it in place without keeping orphan copies in the authoring blend.
    packed = image_node.image
    if (
        not packed
        or not packed.packed_file
        or packed.packed_file.data != atlas.read_bytes()
    ):
        replacement = bpy.data.images.load(str(atlas.resolve()), check_existing=False)
        replacement.pack()
        image_node.image = replacement
        if packed and not packed.users:
            bpy.data.images.remove(packed)
        replacement.name = "Thunder cockpit atlas"
        replacement.filepath = "//Thunder Atlas.png"
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    material.node_tree.links.new(
        image_node.outputs["Color"], shader.inputs["Base Color"]
    )
    shader.inputs["Roughness"].default_value = 0.76
    w = Builder(WHEEL, WHEEL, 20, True)
    grip(w)
    for a in (7, 173, -90):
        spoke(w, a * DEG, a < 0)
    hub(w)
    replace_mesh(wheel, w.mesh("Wheel refined"), material)
    g = Builder(DISPLAY, DISPLAY, 22, True)
    gasket(g)
    replace_mesh(gasket_obj, g.mesh("Recessed display seal"), material)
    gasket_obj.location = blender_coord(DISPLAY)
    # Preserve every part on the switch bank, including labels and their UVs.
    # This is the empty gap between that bank (max x .237) and the steering shaft.
    old = cast.data
    bm = bmesh.new()
    bm.from_mesh(old)
    bmesh.ops.delete(
        bm,
        geom=[v for v in bm.verts if (cast.matrix_world @ v.co).x > 0.30],
        context="VERTS",
    )
    bm.to_mesh(old)
    bm.free()
    old.update()
    sh = Builder(CAST, WHEEL, 20, False)
    column(sh)
    piece = bpy.data.objects.new("Column shell", sh.mesh("Column shell"))
    scene.collection.objects.link(piece)
    piece.location = cast.location
    piece.data.materials.append(donor)
    bpy.ops.object.select_all(action="DESELECT")
    cast.select_set(True)
    piece.select_set(True)
    bpy.context.view_layer.objects.active = cast
    bpy.ops.object.join()
    for obj in (wheel, gasket_obj, cast):
        obj["source assembly"] = (
            "Aztec Thunder utility wheel, recessed cluster and cast control bank"
        )
    # Both images are packed. Their fallback paths resolve inside the shipped
    # repository for artists who choose to unpack the material artwork.
    asset_folder = "//../../AztecTrials/Assets/Models/AztecThunder/"
    image_node.image.filepath = asset_folder + "Thunder Atlas.png"
    for node in donor.node_tree.nodes:
        if node.type == "TEX_IMAGE" and node.image:
            node.image.filepath = asset_folder + "Khepri/Sand rail finish.png"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(output.resolve()), compress=True, relative_remap=False
    )


if __name__ == "__main__":
    main()
