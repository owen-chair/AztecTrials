"""Fit the original steel drums and their tailored net in the signal camp's authoring frame."""
from math import cos, sin, sqrt
from pathlib import Path

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from camp_mesh import CAMOUFLAGE_NET, fitted_mesh, source_mesh

ENAMEL = 'Barrel enamel'
NET = CAMOUFLAGE_NET
GROUP = 'Water drums'

# FBX mesh-local metres to camp right/up/forward. The pivots are the original
# collider and cloth pivots. The original net was draped over the horizontal drum.
FITTINGS = (
    ('Standing drum', 'barrel', ENAMEL, (
        (-.853320, .521388, 0, -1.473785), (0, 0, 1, .033005), (-.521388, -.853320, 0, -4.931091))),
    ('Drum under net', 'barrel', ENAMEL, (
        (0, .707107, .707107, -2.514404), (1, 0, 0, .357002), (0, -.707107, .707107, -4.925720))),
    ('Draped camouflage net', 'barrel_cloth', NET, (
        (-.463200, -.886253, .001197, -2.508179), (.002584, 0, .999997, .216003),
        (.886250, -.463202, -.002290, -5.068970))),
)


def settle_net(net, barrel):
    vertices = [barrel.matrix_world @ v.co for v in barrel.data.vertices]
    steel_faces = [tuple(p.vertices) for p in barrel.data.polygons]
    steel = BVHTree.FromPolygons(vertices, steel_faces)
    above = max(v.z for v in vertices) + .15
    down = Vector((0, 0, -1))
    to_local = net.matrix_world.inverted()
    original = [net.matrix_world @ v.co for v in net.data.vertices]
    fitted = original.copy()
    for index, p in enumerate(original):
        # Lower the supported crown. Fade to zero above the pooled ground folds.
        t = max(0., min(1., (p.z - .18) / .43))
        if not t:
            continue
        drop = .033 * t*t * (3 - 2*t)
        hit = steel.ray_cast(Vector((p.x, p.y, max(above, p.z+.1))), down)[0]
        if hit is not None:
            # Leave a narrow cloth thickness over the rolled ribs. The free skirt
            # can still drop past the end of the drum.
            drop = min(drop, max(0., p.z - hit.z - .008))
        if drop:
            fitted[index] = p + drop*down
    # A triangle spanning a rolled rib can touch it between the sampled vertices.
    # Back off that patch toward the original drape until its entire face clears.
    faces = [tuple(p.vertices) for p in net.data.polygons]
    clearance = BVHTree.FromPolygons([v - .002*down for v in vertices], steel_faces)
    for fraction in (.5, .5, .5, 0.):
        hits = clearance.overlap(BVHTree.FromPolygons(fitted, faces))
        if not hits:
            break
        for index in {v for _, face in hits for v in faces[face]}:
            fitted[index] = original[index].lerp(fitted[index], fraction)
    if steel.overlap(BVHTree.FromPolygons(fitted, faces)):
        raise ValueError('The fitted camouflage net crosses the drum surface.')
    for vertex, start, end in zip(net.data.vertices, original, fitted):
        if end != start:
            vertex.co = to_local @ end
    net.data.update()


def bake_daylight(objects):
    # The open weave admits sunlight. Only steel blocks the sky rays used for
    # contact shading; the per-corner normals retain the rolled lip highlights.
    vertices, faces = [], []
    for obj in objects:
        if obj.data.materials[0].name == ENAMEL:
            offset = len(vertices)
            vertices.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
            faces.extend(tuple(offset + i for i in face.vertices) for face in obj.data.polygons)
    drums = BVHTree.FromPolygons(vertices, faces)
    sun = Vector((-.46, -.40, .79)).normalized()
    sky = []
    for i in range(20):
        height = (i + .5) / 20
        radius = sqrt(1 - height * height)
        sky.append(Vector((radius*cos(i*2.39996), radius*sin(i*2.39996), height)))
    for obj in objects:
        mesh = obj.data
        cloth = mesh.materials[0].name == NET
        normal_matrix = obj.matrix_world.to_3x3().inverted().transposed()
        colors = mesh.color_attributes.new(name='Camp light', type='BYTE_COLOR', domain='CORNER')
        cache = {}
        for loop in mesh.loops:
            normal = (normal_matrix @ mesh.corner_normals[loop.index].vector).normalized()
            if cloth and normal.z < 0:
                normal.negate()
            key = (loop.vertex_index, tuple(round(c, 3) for c in normal))
            if key not in cache:
                p = obj.matrix_world @ mesh.vertices[loop.vertex_index].co
                start = p + normal * .006
                blocked = weight = 0.
                for ray in sky:
                    contribution = max(.08, normal.dot(ray))
                    if (distance := drums.ray_cast(start, ray, .85)[3]) is not None:
                        blocked += contribution * (1 - distance / .85)
                    weight += contribution
                direct = max(0, normal.dot(sun)) if drums.ray_cast(start, sun, 2)[0] is None else 0.
                shade = .78 + .10*max(0, normal.z) + .15*direct - .22*blocked/weight
                cache[key] = (min(1, shade*1.035), min(1, shade), min(1, shade*.94), 1.)
            colors.data[loop.index].color_srgb = cache[key]


def build(assets):
    directory = Path(assets) / 'Models/azec/other/crates and barrel'
    group = bpy.data.collections.new(GROUP)
    bpy.context.scene.collection.children.link(group)
    meshes = {stem: source_mesh(directory / (stem + '.fbx')) for stem in ('barrel', 'barrel_cloth')}
    objects = []
    for name, stem, surface, rows in FITTINGS:
        objects.append(fitted_mesh(group,name,meshes[stem],surface,rows))
    for mesh in meshes.values():
        bpy.data.meshes.remove(mesh)
    bpy.context.view_layer.update()
    settle_net(group.objects['Draped camouflage net'], group.objects['Drum under net'])
    bake_daylight(objects)
