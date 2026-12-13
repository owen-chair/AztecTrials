"""Prepare the field atlas, shelter canvas, drum and crate textures, then run this in Blender.
Arguments after -- select the Unity project and output .blend. Use --shelter-only, --drums-only
or --crates-only for a partial rebuild. Run export_camp.py to export direct mesh edits.
"""
import argparse
import sys
sys.dont_write_bytecode=True
import re, os
from pathlib import Path
here=Path(__file__).resolve().parent;sys.path.insert(0,str(here))
import bpy
from mathutils import Vector
import camp_mesh, crate_stack, drum_stack, equipment, shelter, stores, export_camp
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('project',nargs='?',type=Path,default=here.parents[1]/'AztecTrials')
parser.add_argument('blend',nargs='?',type=Path,default=here/'Expedition Camp.blend')
partial=parser.add_mutually_exclusive_group()
groups={'shelter':('Shelter','Shelter distant'),'drums':(drum_stack.GROUP,),'crates':(crate_stack.GROUP,)}
for part in groups:
    partial.add_argument('--'+part+'-only',dest='section',action='store_const',const=part)
options=parser.parse_args(args)
section=options.section
project=options.project.resolve()
blend=options.blend.resolve()
assets=project/'Assets';out=assets/'Models/Expedition Camp';out.mkdir(parents=True,exist_ok=True)
if section:
    bpy.ops.wm.open_mainfile(filepath=str(blend))
    for name in groups[section]:
        group=bpy.data.collections[name]
        for obj in list(group.objects):
            mesh=obj.data
            bpy.data.objects.remove(obj,do_unlink=True)
            if mesh.users==0:bpy.data.meshes.remove(mesh)
        bpy.data.collections.remove(group)
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
mats={'Laptop screen':'laptop/laptopmaterial','Receiver LCD':'mil rad/screenmat','Radio clipboard print':'clipboar/clipboardmaterial_radio','Survey clipboard print':'clipboar/clipboardmaterial_notes','Route map':'map/map1tex','Aerial map':'map/map1tex 1'}
paths={k:assets/'Models/azec/other'/(v+'.mat') for k,v in mats.items()}
paths['Wall chart']=assets/'Materials/old assets/lowpwhiteboard/lowpwhiteboard 1.mat'
lace=assets/'Materials/Environment/Fabric_Lace_015'
lace_material=(lace/'Fabric_Lace_015.mat').read_text(encoding='utf-8-sig')
camp_mesh.settings['net_cutoff']=float(re.search(r'(?m)^    - _Cutoff: (\S+)',lace_material)[1])
textures={}
if section is None:
    textures['Camp']=out/'Field details.png'
if section in (None,'shelter'):
    textures['Shelter Canvas']=out/'Shelter canvas.png'
    textures[camp_mesh.WINDOW_NET]=lace/'Fabric_Lace_015_basecolor.jpg'
for part, base, net_name in (('drums',drum_stack.ENAMEL,drum_stack.NET),('crates',crate_stack.WOOD,crate_stack.NET)):
    if section in (None,part):
        for name in (base,net_name):
            textures[name]=out/(name+'.png')
        net=(out/(net_name+'.mat')).read_text(encoding='utf-8-sig')
        camp_mesh.settings['alpha_cutoffs'][net_name]=float(re.search(r'(?m)^    - _Cutoff: (\S+)',net)[1])
for name in ('Camp','Receiver LCD'):
    material_file=out/(name+'.mat')
    if material_file.is_file():
        gain=re.search(r'(?m)^    - _Gain: (\S+)',material_file.read_text(encoding='utf-8-sig'))
        camp_mesh.settings['backlights'][name]=float(gain[1]) if gain else 1.
wanted={}
for name,p in (() if section else paths.items()):
    source=p.read_text(encoding='utf-8-sig')
    match=re.search(r'(?m)^    - _MainTex:\s*\n\s+m_Texture: \{[^}\n]*guid: ([0-9a-f]+)',source)
    if not match:
        match=re.search(r'm_Texture: \{fileID: 2800000, guid: ([0-9a-f]+)',source)
    if match:wanted.setdefault(match[1],[]).append(name)
for directory in (assets/'Models/azec',assets/'Materials/old assets',assets/'Textures'):
    if not directory.is_dir() or not wanted:continue
    for p in directory.rglob('*.meta'):
        if p.name.lower().split('.')[-2] not in ('jpg','png','tga','jpeg','psd','tif','bmp'):continue
        data=p.read_bytes()[:160].decode('utf8',errors='ignore');guid=re.search(r'guid: ([a-f0-9]+)',data)
        if guid and guid[1] in wanted:
            for name in wanted.pop(guid[1]):textures[name]=p.with_suffix('')
        if not wanted:break
for name,p in textures.items():
    img=bpy.data.images.load(str(p),check_existing=True)
    source_asset=here.parents[1]/'AztecTrials'/p.relative_to(project)
    img.filepath='//'+os.path.relpath(source_asset,blend.parent).replace(os.sep,'/')
    camp_mesh.settings['images'][name]=img
    existing=bpy.data.materials.get(name)
    if existing and existing.use_nodes:
        for node in existing.node_tree.nodes:
            if node.type=='TEX_IMAGE':node.image=img
frames=equipment.FITTINGS['mounts']
for group,original in export_camp.MOUNTS.items():camp_mesh.settings['mounts'][group]=frames[original]
if section in (None,'shelter'):
    shelter.make();shelter.make(True)
    if section=='shelter':
        for part in camp_mesh.parts:
            part.finish()
            if part.obj and part.surface!=camp_mesh.WINDOW_NET:part.bake_surface()
    else:
        equipment.build_radios();equipment.laptop();equipment.furniture();equipment.papers();stores.build_stores()
        camp_mesh.bake()
if section in (None,'drums'):
    drum_stack.build(assets)
if section in (None,'crates'):
    crate_stack.build(assets)
bpy.context.view_layer.update()
export_camp.write(out/'Field camp meshes.asset',frames)
scene=bpy.context.scene;scene.view_settings.view_transform='Standard'
bpy.data.collections['Shelter distant'].hide_viewport=True;bpy.data.collections['Shelter distant'].hide_render=True
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            space=area.spaces.active;space.region_3d.view_distance=15;space.region_3d.view_location=(0,0,1.6)
            space.region_3d.view_rotation=Vector((.53,.81,-.29)).to_track_quat('-Z','Y');space.shading.color_type='VERTEX'
bpy.ops.wm.save_as_mainfile(filepath=str(blend),compress=True)
