"""Rebuild the editable Thunder model and calibrated FBX in Blender 4.5 background mode.
Run blender --background --python make_thunder.py -- <output-directory>.
Place Thunder Atlas.png in that directory first. Chassis forward is +Y in Blender, +Z in Unity.
"""

import bpy, os, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from math import pi
from mathutils import Matrix
from geometry import B, Part
from running_gear import HUBS, equipment, suspension, tyre
from turret_art import build_turret
from coachwork import body
from console_layout import GRAPPLE_OFF, guides as console_guides
from grapple_pod import carriage
import gunner_controls
from cab_and_bed import CAB_RISE

dest = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
dest.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
mat = bpy.data.materials.new("Thunder | painted metal and trim")
mat.use_nodes = True
nodes = mat.node_tree.nodes
bs = nodes.get("Principled BSDF")
tex = nodes.new("ShaderNodeTexImage")
tex.image = bpy.data.images.load(str(dest / "Thunder Atlas.png"))
tex.image.pack()
ao = nodes.new("ShaderNodeVertexColor")
ao.layer_name = "Surface"
sep = nodes.new("ShaderNodeSeparateColor")
mix = nodes.new("ShaderNodeMixRGB")
mix.blend_type = "MULTIPLY"
mix.inputs[0].default_value = 0.62
mat.node_tree.links.new(ao.outputs["Color"], sep.inputs[0])
mat.node_tree.links.new(tex.outputs["Color"], mix.inputs[1])
mat.node_tree.links.new(sep.outputs[0], mix.inputs[2])
mat.node_tree.links.new(mix.outputs[0], bs.inputs["Base Color"])
bs.inputs["Roughness"].default_value = 0.76
mat.use_backface_culling = True
cols = []
source_objects = []
for l in range(3):
    coll = bpy.data.collections.new(
        [
            "Near | coachwork and running gear",
            "Middle | simplified mechanics",
            "Far | silhouette",
        ][l]
    )
    scene.collection.children.link(coll)
    cols.append(coll)
    keys = [
        "Body",
        "FixedGear",
        "Interior",
        "Glass",
        "Wheel",
        "Yaw",
        "Elevation",
        "Barrel",
        "Handwheel",
        "Hook",
        "Pedestal",
    ]
    if l < 2:
        keys += [
            k + str(i)
            for i in range(4)
            for k in ["Lower", "Upper", "Sleeve", "Rod", "Spring"]
        ]
    else:
        keys += ["Spring" + str(i) for i in range(4)]
    if l == 0:
        keys.extend(("GrappleSlider", "GunnerFireCap", "GunnerSightCap"))
    if l == 1:
        keys.append("TreadWheel")
    centers = {
        "GrappleSlider": GRAPPLE_OFF,
        "GunnerFireCap": gunner_controls.FIRE,
        "GunnerSightCap": gunner_controls.SIGHT,
        "Wheel": HUBS[0],
        "TreadWheel": HUBS[0],
        "Barrel": (0, 2.505, -0.10),
        "Elevation": (0, 2.505, -0.10),
        "Yaw": (0, 2.505, -0.10),
        "Pedestal": (0, 2.220, -0.10),
        "Handwheel": (0.510, 1.3495, 0.6002),
        "Hook": (0, 0.9678, 3.1377),
    }
    parts = {k: Part("L" + str(l) + "_" + k, centers.get(k, (0, 0, 0))) for k in keys}
    body(l, parts)
    if l == 0:
        carriage(parts["GrappleSlider"])
        gunner_controls.caps(parts["GunnerFireCap"], parts["GunnerSightCap"])
    tyre(parts["Wheel"], HUBS[0], l)
    if l == 1:
        tyre(parts["TreadWheel"], HUBS[0], l, relief=True)
    suspension(l, parts)
    build_turret(l, parts)
    equipment(l, parts)
    for key, p in parts.items():
        o = p.finish(coll, mat)
        source_objects.append(o)
        if key in ("GunnerFireCap", "GunnerSightCap"):
            # Unity welds tiny FBX-local triangles before the metre calibration is baked.
            # Use larger local coordinates for the small moving caps; assembled dimensions stay in metres.
            o.data.transform(Matrix.Scale(100, 4))
            o.scale *= .01
        # These rigid local meshes keep their calibrated centres; relocate their
        # assembly origins with the raised cabin and the matching Unity pivots.
        if key in ("Handwheel", "Yaw", "Elevation", "Barrel", "Pedestal"):
            o.location.z += CAB_RISE
        if key == "Pedestal":
            o.scale.z = 0.038
        if key == "Wheel":
            for j, h in enumerate(HUBS[1:], 1):
                clone = o.copy()
                clone.data = o.data
                clone.name = "Display_L" + str(l) + "_Wheel" + str(j)
                coll.objects.link(clone)
                clone.location = B(h)
                if j % 2 == 1:
                    clone.rotation_euler.z = pi
markers = bpy.data.collections.new("Export guides | metre axes")
scene.collection.children.link(markers)
for k, pt in {
    "ZERO": (0, 0, 0),
    "X": (1, 0, 0),
    "Y": (0, 1, 0),
    "Z": (0, 0, 1),
    **console_guides(),
    **gunner_controls.guides(),
}.items():
    o = bpy.data.objects.new("Guide_" + k, None)
    markers.objects.link(o)
    o.location = B(pt)
    o.empty_display_size = 0.1
    source_objects.append(o)
bpy.ops.object.select_all(action="DESELECT")
for o in source_objects:
    o.select_set(True)
    if o.name.endswith("_Pedestal"):
        o.scale.z = 1
bpy.context.view_layer.objects.active = source_objects[0]
bpy.ops.export_scene.fbx(
    filepath=str(dest / "Thunder.fbx"),
    use_selection=True,
    object_types={"EMPTY", "MESH"},
    axis_forward="-Z",
    axis_up="Y",
    add_leaf_bones=False,
    bake_anim=False,
    mesh_smooth_type="FACE",
    path_mode="STRIP",
    use_mesh_modifiers=True,
)
for o in source_objects:
    if o.name.endswith("_Pedestal"):
        o.scale.z = 0.038
bpy.ops.object.select_all(action="DESELECT")
# The FBX contains both middle-distance wheels. Show one per hub in Blender.
alternate_wheel = bpy.data.objects["L1_TreadWheel"]
alternate_wheel.hide_render = True
alternate_wheel.hide_set(True)
cols[1].hide_viewport = cols[1].hide_render = True
cols[2].hide_viewport = cols[2].hide_render = True
markers.hide_viewport = True
markers.hide_render = True
from mathutils import Quaternion, Euler
from math import radians

for area in bpy.context.screen.areas:
    if area.type == "VIEW_3D":
        sp = area.spaces.active
        sp.region_3d.view_distance = 8.5
        sp.region_3d.view_location = (0, 0, 1.10)
        sp.region_3d.view_rotation = Euler(
            (radians(70), 0, radians(148))
        ).to_quaternion()
        sp.shading.color_type = "TEXTURE"
        sp.overlay.show_overlays = False
scene.unit_settings.system = "METRIC"
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(dest / "Thunder.blend"), compress=True)
print(
    "THUNDER EXPORTED",
    sum(len(o.data.vertices) for o in source_objects if o.type == "MESH"),
)
