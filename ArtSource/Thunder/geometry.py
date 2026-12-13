"""Mesh tools for the Thunder model. All design dimensions are in metres, in chassis X/up/forward axes."""

import bpy
from mathutils import Vector
from math import sin, cos, pi, atan2, sqrt, radians
from pathlib import Path

V = Vector
tiles = "graphite rubber tread steel edge shadow seat olive coil bright grille glass headlamp amber red label liner rim screen gasket dirt sipe reflect badge rimface sidewall".split()


from cabin_atlas import CABIN_TILES
from turret_finish import TURRET_TILES
from lod_atlas import LOD_TILES

tiles.extend(name for name, color in CABIN_TILES)
tiles.extend(TURRET_TILES)
tiles.extend(LOD_TILES)


def B(p):
    return (p[0], p[2], p[1])


def avg(pts):
    return sum((V(p) for p in pts), V((0, 0, 0))) / len(pts)


def unit(v):
    return V(v).normalized()


def uv_tile(k, a, b):
    if k == "sight_print":
        return ((1880 + 158 * a) / 2048, 1 - (152 + 42 * (1 - b)) / 2048)
    if k == "slide_print":
        # Reserved above the existing swatches, 320 x 384 printed pixels.
        return ((1544 + 320 * a) / 2048, 1 - (12 + 384 * (1 - b)) / 2048)
    if k == "slide_red":
        return ((1900 + 112 * a) / 2048, 1 - (12 + 112 * b) / 2048)
    i = tiles.index(k)
    return (
        (1536 + 128 * (i % 4) + 5 + 118 * a) / 2048,
        (128 * (i // 4) + 5 + 118 * b) / 2048,
    )


def ringrect(x0, x1, y, z0, z1, bevel):
    r = min(bevel, (x1 - x0) * 0.27, (z1 - z0) * 0.27)
    return [
        (x0 + r, y, z0),
        (x1 - r, y, z0),
        (x1, y, z0 + r),
        (x1, y, z1 - r),
        (x1 - r, y, z1),
        (x0 + r, y, z1),
        (x0, y, z1 - r),
        (x0, y, z0 + r),
    ]


class Part:
    def __init__(self, label, pivot=(0, 0, 0)):
        self.label = label
        self.height_offset = 0.0
        self.pivot = V(pivot)
        self.verts = []
        self.lookup = {}
        self.faces = []
        self.uv = []
        self.smooth = []
        self.mats = []
        self.distance_exterior = label.startswith(("L1_", "L2_")) and not label.endswith(
            ("_Interior", "_Glass", "_Hook", "_Handwheel", "_Wheel", "_TreadWheel")
        )

    def face(self, points, material, normal, smooth=False, uv=None):
        points = [V(p) for p in points]
        if self.height_offset:
            for point in points:
                point.y += self.height_offset
        normal = V(normal)
        n = (points[1] - points[0]).cross(points[2] - points[0])
        if n.length_squared < 1e-13:
            return
        if uv is None:
            axis = max(range(3), key=lambda a: abs(normal[a]))
            axes = ((2, 1), (2, 0), (0, 1))[axis]
            coords = [(p[axes[0]], p[axes[1]]) for p in points]
            if material == "paint":
                uv = [
                    (
                        0.365 + 0.091 * p.z + 0.037 * p.x,
                        0.384 + 0.171 * p.x + 0.142 * p.y + 0.018 * p.z,
                    )
                    for p in points
                ]
            elif smooth or (self.distance_exterior and material in (
                    "graphite", "steel", "liner", "rim", "edge", "shadow", "coil",
                    "olive", "gasket", "bright", "turret_iron", "rubber")):
                # Continuous two-dimensional coordinates keep adjacent smooth rings welded in the game mesh.
                uv = [
                    uv_tile(
                        material,
                        0.5 + 0.46 * sin((p.z + 0.37 * p.x) * 3.7),
                        0.5 + 0.46 * sin((p.y + 0.67 * p.x + p.z * 0.17) * 4.3),
                    )
                    for p in points
                ]
            else:
                xs = [a for a, b in coords]
                ys = [b for a, b in coords]
                dx = max(0.00001, max(xs) - min(xs))
                dy = max(0.00001, max(ys) - min(ys))
                uv = [
                    uv_tile(material, (a - min(xs)) / dx, (b - min(ys)) / dy)
                    for a, b in coords
                ]
        else:
            uv = [uv_tile(material, a, b) for a, b in uv]
        if n.dot(normal) > 0:
            points.reverse()
            uv.reverse()
        ids = []
        for p in points:
            key = tuple(round(x, 6) for x in p)
            if key not in self.lookup:
                self.lookup[key] = len(self.verts)
                self.verts.append(B(p - self.pivot))
            ids.append(self.lookup[key])
        if len(set(ids)) < 3:
            return
        self.faces.append(ids)
        self.uv.append(uv)
        self.smooth.append(smooth)
        self.mats.append(material)

    def skin(self, rows, material, cap=True):
        rows = [[V(p) for p in row] for row in rows]
        cs = [avg(row) for row in rows]
        for j, (a, b) in enumerate(zip(rows, rows[1:])):
            for i in range(len(a)):
                k = (i + 1) % len(a)
                f = [a[i], a[k], b[k], b[i]]
                self.face(
                    f,
                    material(j, i) if callable(material) else material,
                    avg(f) - (cs[j] + cs[j + 1]) * 0.5,
                )
        if cap:
            self.face(
                rows[0],
                material(0, 0) if callable(material) else material,
                cs[0] - cs[-1],
            )
            self.face(
                rows[-1],
                material(max(0, len(rows) - 2), 0) if callable(material) else material,
                cs[-1] - cs[0],
            )

    def block(self, center, size, mat, b=0.025):
        x, y, z = center
        w, h, l = [n * 0.5 for n in size]
        b = min(b, w * 0.24, h * 0.34, l * 0.25)
        e = b * 0.58
        rows = [
            ringrect(x - w + t, x + w - t, y + yy, z - l + t, z + l - t, max(0.0001, b))
            for t, yy in [(e, -h), (0, -h + e), (0, h - e), (e, h)]
        ]
        self.skin(rows, mat)

    def section(self, section, lines, mat):
        # Each cross-section is an ordered ring in x/y at the specified longitudinal station.
        self.skin(
            [[(x, y, z) for x, y in line] for z, line in zip(section, lines)], mat
        )

    def tube(self, a, b, r, mat, n=10, r2=None, cap=True, smooth=True):
        a, b = V(a), V(b)
        axis = (b - a).normalized()
        if not axis.length_squared:
            return
        e = axis.cross(
            V((0, 1, 0)) if abs(axis.y) < 0.85 else V((0, 0, 1))
        ).normalized()
        v = axis.cross(e)
        circles = [
            [
                p + (e * cos(2 * pi * i / n) + v * sin(2 * pi * i / n)) * rad
                for i in range(n)
            ]
            for p, rad in [(a, r), (b, r if r2 is None else r2)]
        ]
        for i in range(n):
            k = (i + 1) % n
            f = [circles[0][i], circles[0][k], circles[1][k], circles[1][i]]
            self.face(f, mat, avg(f) - (a + b) * 0.5, smooth)
        if cap:
            self.face(circles[0], mat, -axis)
            self.face(circles[1], mat, axis)

    def sweep(self, path, r, mat, n=7, closed=False):
        pts = [V(p) for p in path]
        rows = []
        for i, p in enumerate(pts):
            a = pts[(i - 1) % len(pts)] if closed or i > 0 else p
            b = pts[(i + 1) % len(pts)] if closed or i < len(pts) - 1 else p
            t = (b - a).normalized()
            ref = V((1, 0, 0)) if abs(t.x) < 0.85 else V((0, 0, 1))
            if i == 0:
                e = (ref - t * t.dot(ref)).normalized()
            else:
                e = (e - t * t.dot(e)).normalized()
            v = t.cross(e)
            rows.append(
                [
                    p + r * (e * cos(2 * pi * j / n) + v * sin(2 * pi * j / n))
                    for j in range(n)
                ]
            )
        for i in range(len(pts) if closed else len(pts) - 1):
            k = (i + 1) % len(pts)
            for j in range(n):
                l = (j + 1) % n
                f = [rows[i][j], rows[i][l], rows[k][l], rows[k][j]]
                self.face(f, mat, avg(f) - (pts[i] + pts[k]) * 0.5, True)

    def plaque(self, points, normal, thick, mat, side=None, faceuv=None):
        a = [V(p) for p in points]
        n = unit(normal)
        b = [p - n * thick for p in a]
        self.face(a, mat, n, uv=faceuv)
        self.face(b, side or mat, -n)
        mid = avg(a)
        for i in range(len(a)):
            j = (i + 1) % len(a)
            f = [a[i], a[j], b[j], b[i]]
            self.face(f, side or mat, avg(f) - mid + n * thick * 0.5)

    def finish(self, collection, material):
        mesh = bpy.data.meshes.new(self.label)
        mesh.from_pydata(self.verts, [], self.faces)
        mesh.materials.append(material)
        layer = mesh.uv_layers.new(name="Thunder atlas")
        for poly, uv, smooth in zip(mesh.polygons, self.uv, self.smooth):
            poly.use_smooth = smooth
            for loop, point in zip(poly.loop_indices, uv):
                layer.data[loop].uv = point
        mesh.update()
        # Bake geometric accessibility into vertex colour for the single-sample mobile surface shader.
        from mathutils.bvhtree import BVHTree

        tree = BVHTree.FromPolygons(self.verts, self.faces)
        ao = []
        rays = [
            V(
                (
                    cos(i * 2.39996) * sqrt(1 - t * t),
                    sin(i * 2.39996) * sqrt(1 - t * t),
                    t,
                )
            )
            for i in range(20)
            for t in [(i + 0.5) / 20]
        ]
        for v in mesh.vertices:
            normal = v.normal.normalized()
            tangent = normal.cross(
                V((0, 0, 1)) if abs(normal.z) < 0.87 else V((1, 0, 0))
            ).normalized()
            bit = normal.cross(tangent)
            occ = 0
            for ray in rays:
                ax = tangent * ray.x + bit * ray.y + normal * ray.z
                hit = tree.ray_cast(v.co + normal * 0.008, ax, 0.53)
                if hit[0] is not None:
                    occ += max(0, 1 - hit[3] / 0.53)
            ao.append(max(0.47, 1 - 0.90 * occ / len(rays)))
        color = mesh.color_attributes.new(
            name="Surface", type="BYTE_COLOR", domain="CORNER"
        )
        for poly, k in zip(mesh.polygons, self.mats):
            gloss = (
                0.78
                if k in ("glass", "reflect", "headlamp", "optic_lens")
                else 0.45
                if k in ("edge", "steel", "coil", "bright", "red", "amber", "turret_iron", "slide_red")
                else 0.19
                if k in ("paint", "rim", "graphite", "turret_plate", "turret_fittings")
                else 0.07
            )
            for j in poly.loop_indices:
                idx = mesh.loops[j].vertex_index
                color.data[j].color_srgb = (ao[idx], gloss, 1 if k in ("glass", "optic_lens") else 0, 1)
        if self.distance_exterior or self.label.endswith("_Body"):
            import bmesh
            bm = bmesh.new()
            bm.from_mesh(mesh)
            if self.distance_exterior:
                # Panels around apertures fold back on themselves. Keep those
                # authored spans; only dissolve planar cuts on the running gear.
                if not self.label.endswith("_Body"):
                    angle = radians(2 if self.label.startswith("L1_") else 4)
                    bmesh.ops.dissolve_limit(bm, angle_limit=angle, verts=list(bm.verts),
                                             edges=list(bm.edges), delimit={"UV", "SHARP"})
                for edge in bm.edges:
                    edge.smooth = edge.is_manifold and (
                        all(f.smooth for f in edge.link_faces) or edge.calc_face_angle(0.0) < radians(14))
                for face in bm.faces:
                    face.smooth = True
            # Preserve Blender's tessellation of folded quads and concave
            # openings in the FBX. Unity otherwise drops some complete faces.
            bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3],
                                  quad_method="BEAUTY", ngon_method="BEAUTY")
            bm.to_mesh(mesh)
            bm.free()
            mesh.update()
        o = bpy.data.objects.new(self.label, mesh)
        collection.objects.link(o)
        o.location = B(self.pivot)
        return o
