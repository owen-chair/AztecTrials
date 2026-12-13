"""Export edits from the opened Thunder.blend without rebuilding its geometry.

blender --background Thunder.blend --python export_fbx.py -- <path-to-Thunder.fbx>
"""

from pathlib import Path
import sys
import bpy

output = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
output.parent.mkdir(parents=True, exist_ok=True)
collections = list(bpy.context.scene.collection.children)
hidden = {c: c.hide_viewport for c in collections}
pedestals = {}
hidden_parts = []
try:
    for collection in collections:
        collection.hide_viewport = False
    bpy.ops.object.select_all(action="DESELECT")
    for obj in bpy.context.scene.objects:
        is_mesh = obj.type == "MESH" and obj.name.startswith(("L0_", "L1_", "L2_"))
        is_guide = obj.type == "EMPTY" and obj.name.startswith("Guide_")
        if is_mesh or is_guide:
            if obj.hide_get():
                hidden_parts.append(obj)
                obj.hide_set(False)
            obj.select_set(True)
        if is_mesh and obj.name.endswith("_Pedestal"):
            pedestals[obj] = obj.scale.z
            obj.scale.z = 1.0
    bpy.ops.export_scene.fbx(
        filepath=str(output),
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        axis_forward="-Z",
        axis_up="Y",
        add_leaf_bones=False,
        bake_anim=False,
        mesh_smooth_type="FACE",
        path_mode="STRIP",
        use_mesh_modifiers=True,
    )
finally:
    for obj in hidden_parts:
        obj.hide_set(True)
    for obj, scale in pedestals.items():
        obj.scale.z = scale
    for collection, was_hidden in hidden.items():
        collection.hide_viewport = was_hidden
