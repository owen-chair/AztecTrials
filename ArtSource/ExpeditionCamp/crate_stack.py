"""Rebuild the timber stores and their fitted, woven cover in the camp authoring frame."""
from math import cos, sin, sqrt
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from camp_mesh import CARGO_NET, fitted_mesh, source_mesh

GROUP = 'Supply crates'
WOOD = 'Crate timber'
NET = CARGO_NET
UP = Vector((0, 0, 1))

# Original crate/collider and cloth transforms, in FBX metres to Unity right/up/forward.
FITTINGS = (
    ('West supply crate', ((-1.857339,-.273400,0,-4.497284),(0,0,1.877353,.932190),(.273400,-1.857339,0,-9.050415))),
    ('North supply crate', ((.215801,-1.864909,0,-4.404480),(0,0,1.877353,.932190),(1.864909,.215801,0,-7.177979))),
    ('Outer supply crate', ((-1.873407,-.121662,0,-6.335236),(0,0,1.877353,.932190),(.121662,-1.873407,0,-7.826660))),
)
COVER = ((-1.872224,-.138688,0,-5.332062),(0,0,1.877353,1.204002),(.138688,-1.872224,0,-8.697754))


def mesh_tree(obj):
    points = [obj.matrix_world @ v.co for v in obj.data.vertices]
    return BVHTree.FromPolygons(points, [tuple(p.vertices) for p in obj.data.polygons])


def prepare_timber(mesh):
    # A sparse grid carries the contact shade beneath the cloth and at ground level.
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.subdivide_edges(bm, edges=list(bm.edges), cuts=1, use_grid_fill=True)
    bm.to_mesh(mesh)
    bm.free()
    for face in mesh.polygons:
        face.use_smooth = False
    # All six original faces use the left half of the original 2:1 wood sheet.
    for loop in mesh.uv_layers.active.data:
        loop.uv.x *= 2
    mesh.update()


def reduce_cover(net):
    modifier = net.modifiers.new('Retain creases and free edges', 'DECIMATE')
    modifier.ratio = .195
    modifier.use_collapse_triangulate = True
    graph = bpy.context.evaluated_depsgraph_get()
    reduced = bpy.data.meshes.new_from_object(net.evaluated_get(graph), depsgraph=graph)
    old = net.data
    net.modifiers.remove(modifier)
    net.data = reduced
    bpy.data.meshes.remove(old)
    reduced.name = net.name
    for face in reduced.polygons:
        face.use_smooth = True


def clear_corner(points, indices, box, axes):
    # A coarse triangle can span both sides of a timber corner with every vertex
    # outside. Find the closest separating plane of this triangle and the box.
    tri = [points[i] for i in indices]
    edges = [b-a for a,b in zip(tri, tri[1:]+tri[:1])]
    directions = [*axes, edges[0].cross(edges[1])]
    directions.extend(edge.cross(axis) for edge in edges for axis in axes)
    nearest = float('inf')
    for direction in directions:
        if direction.length_squared < 1e-12:
            continue
        direction = direction.normalized()
        for n in (direction, -direction):
            limit = max(v.dot(n) for v in box)
            depth = limit - min(v.dot(n) for v in tri)
            if depth < 0:
                return
            if depth < nearest:
                nearest, normal, plane = depth, n, limit
    for idx in indices:
        delta = plane + .003 - points[idx].dot(normal)
        if delta > 0:
            points[idx] += normal * delta


def fit_cover(net, crates):
    boxes = []
    for crate in crates:
        corners = [crate.matrix_world @ Vector(c) for c in crate.bound_box]
        axes = [axis.normalized() for axis in crate.matrix_world.to_3x3().col]
        boxes.append((mesh_tree(crate), corners, axes))
    mesh = net.data
    faces = [tuple(f.vertices) for f in mesh.polygons]
    points = [net.matrix_world @ v.co for v in mesh.vertices]
    lid = max(v.z for _, corners, _ in boxes for v in corners)
    for p in points:
        # The original simulation left roughly 7 cm above the lids. Settle the
        # supported span while fading the displacement out along the hanging hems.
        t = max(0., min(1., (p.z-.65)/1.02))
        drop = .064*t*t*(3-2*t)
        if p.z > lid-.1:
            for tree, _, _ in boxes:
                hit = tree.ray_cast(Vector((p.x,p.y,lid+.2)), -UP)[0]
                if hit is not None:
                    drop = min(drop, max(0., p.z-hit.z-.006))
        p.z -= drop
    for _ in range(12):
        cloth = BVHTree.FromPolygons(points, faces)
        crossed = False
        for tree, corners, axes in boxes:
            hits = sorted({face for _,face in tree.overlap(cloth)})
            for face in hits:
                clear_corner(points, faces[face], corners, axes)
            crossed |= bool(hits)
        if not crossed:
            break
    cloth = BVHTree.FromPolygons(points, faces)
    if any(tree.overlap(cloth) for tree, _, _ in boxes):
        raise ValueError('The cargo net intersects a crate.')
    to_local = net.matrix_world.inverted()
    for v,p in zip(mesh.vertices,points):
        v.co = to_local @ p
    mesh.update()


def bake(crates, net):
    timber = [mesh_tree(obj) for obj in crates]
    cloth = mesh_tree(net)
    sun = Vector((-.46,-.40,.79)).normalized()
    sky = []
    for i in range(32):
        h = (i+.5)/32
        r = sqrt(1-h*h)
        sky.append(Vector((r*cos(i*2.39996),r*sin(i*2.39996),h)))

    def visibility(origin, direction):
        light = 1.
        for tree in timber:
            distance = tree.ray_cast(origin,direction,2.6)[3]
            if distance is not None:
                light = min(light,.12+.50*distance/2.6)
        cover = cloth.ray_cast(origin,direction,2.6)[3]
        if cover is not None:
            # The loose weave transmits skylight into the covered gaps.
            light *= .56+.16*cover/2.6
        return light

    for obj in [*crates,net]:
        woven = obj == net
        mesh = obj.data
        normal_matrix = obj.matrix_world.to_3x3().inverted().transposed()
        paint = mesh.color_attributes.new(name='Camp light',type='BYTE_COLOR',domain='CORNER')
        cached = {}
        for loop in mesh.loops:
            normal = (normal_matrix @ mesh.corner_normals[loop.index].vector).normalized()
            key = (loop.vertex_index, tuple(round(c,4) for c in normal))
            if key not in cached:
                p = obj.matrix_world @ mesh.vertices[loop.vertex_index].co
                base = p if woven else p+normal*.004
                opening = weight = 0.
                for ray in sky:
                    dot = normal.dot(ray)
                    w = .08+max(0,abs(dot) if woven else dot)
                    opening += w*visibility(base+ray*.008,ray)
                    weight += w
                facing = normal.dot(sun)
                direct = max(0,abs(facing) if woven else facing)*visibility(base+sun*.008,sun)
                ground = .095*max(0,1-p.z/.62)
                shade = .43+.33*opening/weight+.105*max(0,normal.z)+.245*direct-ground
                cached[key] = (min(1,shade*1.045), min(1,shade), min(1,shade*.935), 1.)
            paint.data[loop.index].color_srgb = cached[key]


def build(assets):
    source = Path(assets)/'Models/azec/other/crates and barrel'
    group = bpy.data.collections.new(GROUP)
    bpy.context.scene.collection.children.link(group)
    timber = source_mesh(source/'crate.fbx')
    prepare_timber(timber)
    crates = [fitted_mesh(group,name,timber,WOOD,rows) for name,rows in FITTINGS]
    fabric = source_mesh(source/'crate_cloth.fbx')
    net = fitted_mesh(group,'Fitted cargo net',fabric,NET,COVER)
    bpy.data.meshes.remove(timber)
    bpy.data.meshes.remove(fabric)
    bpy.context.view_layer.update()
    reduce_cover(net)
    fit_cover(net,crates)
    bake(crates,net)
