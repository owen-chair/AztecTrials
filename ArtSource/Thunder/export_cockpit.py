"""Export the mounted meshes in Khepri cockpit.blend for Unity's Rebuild cockpit meshes menu.

blender --background "Khepri cockpit.blend" --python export_cockpit.py -- cockpit.json
"""
import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector


# Stored mesh origins in the original mounting frame (right, up, forward).
# The installation guides in Thunder.fbx set the controls' truck positions.
MOUNTS = {
    "Castings": (.510, 1.520, .8259),
    "Instrument housing": (.510, 1.770, .8530),
    "Handwheel": (.510, 1.5395, .6002),
    "ResetButton": (.0349, 1.410, .7959),
    "ModeButton": (.1579, 1.415, .7959),
    "Brake foot": (.126, 1.091, .122),
    "Handbrake": (.126, 1.091, .122),
}


def swap_axes(v):
    return (v[0], v[2], v[1])


def export_object(source, mount, graph, installed=False):
    obj = source.evaluated_get(graph)
    mesh = obj.to_mesh(preserve_all_data_layers=True, depsgraph=graph)
    try:
        if not mesh.uv_layers.active or "Cavity" not in mesh.color_attributes:
            raise ValueError(f"{source.name} requires its atlas UV map and Cavity vertex colors")
        uv_data = mesh.uv_layers.active.data
        cavity = mesh.color_attributes["Cavity"]
        if cavity.domain not in {"POINT", "CORNER"}:
            raise ValueError(f"{source.name} requires point or corner colors")
        # Moving pieces export in their rest frame. Unity applies their installation
        # via the real input pivots. The fixed switch bank bakes into the column mesh.
        matrix = obj.matrix_local if obj.parent and not installed else obj.matrix_world
        basis = matrix.to_3x3()
        normal_basis = basis.inverted().transposed()
        pivot = Vector(swap_axes(mount))
        vertices = [swap_axes(matrix @ v.co - pivot) for v in mesh.vertices]
        entries = [None] * len(vertices)
        variants = [[] for _ in vertices]
        indices = []
        mesh.calc_loop_triangles()

        for face in mesh.loop_triangles:
            corners = list(face.loops)
            # The Blender Z-up to Unity Y-up conversion changes handedness.
            if basis.determinant() > 0:
                corners.reverse()
            for li in corners:
                vi = mesh.loops[li].vertex_index
                norm = normal_basis @ mesh.corner_normals[li].vector
                norm.normalize()
                normal = swap_axes(norm)
                uv = tuple(uv_data[li].uv)
                value = cavity.data[li if cavity.domain == "CORNER" else vi].color_srgb
                color = tuple(round(component * 255) for component in value)

                # Blender stores custom corner normals in a quantized basis local
                # to each face fan. Tolerate that sub-milliradian rounding across
                # neighbouring triangles, while preserving authored sharp edges.
                idx = None
                for previous in variants[vi]:
                    old_n, old_uv, old_color = entries[previous]
                    if old_uv == uv and old_color == color and all(abs(a-b) < .0004 for a,b in zip(old_n, normal)):
                        idx = previous
                        break
                if idx is None:
                    idx = vi if not variants[vi] else len(vertices)
                    if idx == len(vertices):
                        vertices.append(vertices[vi])
                        entries.append(None)
                    entries[idx] = (normal, uv, color)
                    variants[vi].append(idx)
                indices.append(idx)

        # Exclude loose edit helpers that have no rendered triangles.
        used = [i for i in range(len(entries)) if entries[i] is not None]
        remap = {i: new for new, i in enumerate(used)}
        return {
            "name": source.name,
            "v": [x for i in used for x in vertices[i]],
            "n": [x for i in used for x in entries[i][0]],
            "uv": [x for i in used for x in entries[i][1]],
            "c": [x for i in used for x in entries[i][2]],
            "tri": [remap[i] for i in indices],
        }
    finally:
        obj.to_mesh_clear()


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if len(args) != 1:
        raise ValueError("Supply one output path after --")
    graph = bpy.context.evaluated_depsgraph_get()
    groups = []
    for name, mount in MOUNTS.items():
        obj = bpy.context.scene.objects.get(name)
        if obj is None or obj.type != "MESH":
            raise ValueError(f"Missing cockpit mesh {name}")
        group = export_object(obj, mount, graph)
        if name == "Castings":
            for bank in ("Console reset casting", "Console selector casting"):
                fixed = export_object(bpy.context.scene.objects[bank], mount, graph, installed=True)
                offset = len(group["v"]) // 3
                group["tri"].extend(index + offset for index in fixed["tri"])
                for channel in ("v", "n", "uv", "c"):
                    group[channel].extend(fixed[channel])
        groups.append(group)
    out = Path(args[0]).resolve()
    out.write_text(json.dumps({"version": 1, "groups": groups}, separators=(",", ":")), encoding="utf-8")
    print(f"Exported {len(groups)} cockpit meshes to {out}")


if __name__ == "__main__":
    main()
