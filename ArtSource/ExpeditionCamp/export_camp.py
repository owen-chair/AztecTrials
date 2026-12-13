"""Serialize the camp as render-ready Unity 2022 meshes. No FBX lightmap UVs or mesh colliders."""
import struct
from collections import defaultdict
from pathlib import Path
import bpy
from mathutils import Matrix, Vector

GROUPS=('Shelter','Shelter distant','Signal station','Furniture','Stores','Water drums','Supply crates','Laptop screen','Receiver LCD','Route map','Aerial map','Wall chart','Radio clipboard','Survey clipboard','ampfan (1)','ampfan (2)')
MOUNTS={'Radio clipboard':'clipboard','Survey clipboard':'clipboard_B','ampfan (1)':'ampfan (1)','ampfan (2)':'ampfan (2)'}

def unit(v):
    return Vector((v.x,v.z,v.y))

def meshdata(group, frames):
    keys={};positions=[];data=bytearray(); subs=defaultdict(list)
    # The animated laptop shader accepts a normal. All other surfaces are baked.
    normal_needed=group=='Laptop screen'
    mount=frames.get(MOUNTS.get(group))
    matrix=Matrix([mount[i:i+4] for i in (0,4,8,12)]) if mount else Matrix.Identity(4)
    inv=matrix.inverted(); norm=matrix.to_3x3().transposed()
    for obj in sorted((o for o in bpy.data.objects if o.get('camp_batch')==group),key=lambda o:o.name):
        mesh=obj.data;mesh.calc_loop_triangles()
        uv=mesh.uv_layers.active.data; color=mesh.color_attributes['Camp light'].data
        model=obj.matrix_world; nmat=model.to_3x3().inverted().transposed()
        for tri in mesh.loop_triangles:
            index=subs[mesh.materials[tri.material_index].name]
            for li in reversed(tri.loops):
                p=inv@unit(model@mesh.vertices[mesh.loops[li].vertex_index].co)
                c=tuple(round(max(0,min(1,v))*255) for v in color[li].color_srgb)
                key=struct.pack('<3f',*p)
                if normal_needed:key+=struct.pack('<3f',*(norm@unit(nmat@tri.normal)).normalized())
                key+=struct.pack('<4B2e',*c,*uv[li].uv)
                i=keys.get(key)
                if i is None:
                    i=len(positions);keys[key]=i;positions.append(tuple(p));data.extend(key)
                index.append(i)
    assert 0<len(keys)<65536,group
    return normal_needed,positions,data,sorted(subs.items(),key=lambda v:(v[0]!='Camp',v[0]))

def xyz(a):
    return '{'+', '.join(k+': '+format(n,'.8g') for k,n in zip('xyz',a))+'}'
def bounds(points,prefix):
    lo,hi=zip(*[(min(axis),max(axis)) for axis in zip(*points)])
    return prefix+'m_Center: '+xyz([(a+b)/2 for a,b in zip(lo,hi)])+'\n'+prefix+'m_Extent: '+xyz([(b-a)/2 for a,b in zip(lo,hi)])+'\n'
def write(output,frames):
    docs=['%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n']
    for ix,name in enumerate(GROUPS):
        needs_n,vertices,stream,subs=meshdata(name,frames); ids=[]
        # Unity displays the first mesh as the main asset in the Project window.
        unity_name='Field camp meshes' if ix==0 else name
        b=f'--- !u!43 &{4300000+ix}\nMesh:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  m_Name: {unity_name}\n  serializedVersion: 11\n  m_SubMeshes:\n'
        for mat,index in subs:
            first,last=min(index),max(index)
            b+=f'  - serializedVersion: 2\n    firstByte: {2*len(ids)}\n    indexCount: {len(index)}\n    topology: 0\n    baseVertex: 0\n    firstVertex: {first}\n    vertexCount: {1+last-first}\n    localAABB:\n'+bounds([vertices[v] for v in set(index)],'      ')
            ids.extend(index)
        b+='  m_Shapes:\n    vertices: []\n    shapes: []\n    channels: []\n    fullWeights: []\n  m_BindPose: []\n  m_BoneNameHashes: \n  m_RootBoneNameHash: 0\n  m_BonesAABB: []\n  m_VariableBoneCountWeights:\n    m_Data: \n  m_MeshCompression: 0\n  m_IsReadable: 0\n  m_KeepVertices: 0\n  m_KeepIndices: 0\n  m_IndexFormat: 0\n'
        b+='  m_IndexBuffer: '+struct.pack('<%dH'%len(ids),*ids).hex()+'\n'
        b+=f'  m_VertexData:\n    serializedVersion: 3\n    m_VertexCount: {len(vertices)}\n    m_Channels:\n'
        channels=[(0,0,0)]*14;channels[0]=(0,0,3); offset=12
        if needs_n:channels[1]=(12,0,3);offset+=12
        channels[3]=(offset,2,4);channels[4]=(offset+4,1,2)
        for off,fmt,num in channels:b+=f'    - stream: 0\n      offset: {off}\n      format: {fmt}\n      dimension: {num}\n'
        b+=f'    m_DataSize: {len(stream)}\n    _typelessdata: {stream.hex()}\n  m_CompressedMesh:\n'
        for field in ('Vertices','UV','Normals','Tangents','Weights','NormalSigns','TangentSigns','FloatColors','BoneIndices','Triangles'):
            b+='    m_'+field+':\n      m_NumItems: 0\n'
            if field in ('Vertices','UV','Normals','Tangents','FloatColors'):b+='      m_Range: 0\n      m_Start: 0\n'
            b+='      m_Data: \n      m_BitSize: 0\n'
        b+='    m_UVInfo: 0\n  m_LocalAABB:\n'+bounds(vertices,'    ')
        b+='  m_MeshUsageFlags: 0\n  m_CookingOptions: 30\n  m_BakedConvexCollisionMesh: \n  m_BakedTriangleCollisionMesh: \n  m_MeshMetrics[0]: 1\n  m_MeshMetrics[1]: 1\n  m_MeshOptimizationFlags: 1\n  m_StreamData:\n    serializedVersion: 2\n    offset: 0\n    size: 0\n    path: \n'
        docs.append(b);print(name,len(vertices),'vertices,',len(ids)//3,'triangles')
    Path(output).write_text(''.join(docs),encoding='utf-8',newline='\n')

if __name__ == '__main__':
    # Export edits made directly in the .blend, using the original moving-part coordinate frames.
    import sys
    source=Path(__file__).resolve().parent
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    destination=Path(args[0]) if args else source.parents[1]/'AztecTrials/Assets/Models/Expedition Camp/Field camp meshes.asset'
    frames={MOUNTS[o['camp_batch']]:list(o['unity_mount']) for o in bpy.data.objects if o.get('camp_batch') in MOUNTS}
    write(destination,frames)
