"""Geometry and daylight baking for the expedition camp. Authoring axes are Unity right, up, forward, in metres."""
import math
import bpy
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from field_atlas import CELLS, SIZE

V=Vector
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
WINDOW_NET='Window net'
CAMOUFLAGE_NET='Camouflage net'
CARGO_NET='Woven cargo net'
PAINT={
 'fly':'c0a276','khaki':'b89969','canvas':'b9a47e','lining':'cbbd9b','stitch':'c4b68c','binding':'655e47',
 'reinforce':'877756','skirt':'736448','strap':'575a43','web':'7e8169','sage':'92957a','olive':'69765e',
 'deepolive':'48594c','case':'6b7666','rim':'566459','slate':'43534e','panel':'505a52','inset':'323e37',
 'rubber':'373c36','black':'29352f','metal':'8c988c','silver':'c4c6ab','brass':'bc9b60','amber':'e1a65b',
 'red':'a45942','signal':'a8c190','linen':'d3c9a0','paper':'e0d7ba','wood':'9a805a','woodedge':'796244',
 'steel':'66756d','mat':'685f4a','clay':'a67b53','white':'fffdf7','ink':'414a3e','tarp':'858d72'}
def color(v):
 h=PAINT.get(v,v);return tuple(int(h[i:i+2],16)/255 for i in (0,2,4))
def B(p):return V((p[0],p[2],p[1]))
def U(p):return V((p[0],p[2],p[1]))
def scale(c,k):return tuple(min(1,max(0,v*k)) for v in c)
def tile_uv(tile,uv):
 a,b,c,d=CELLS[tile];x,y=uv
 return ((a+2+x*(c-a-4))/SIZE,(SIZE-d+2+y*(d-b-4))/SIZE)
def frame(o,u=X,v=Y,w=Z):
 o,u,v,w=map(V,(o,u,v,w))
 return lambda p:o+u*p[0]+v*p[1]+w*p[2]
def yaw(degrees):
 a=math.radians(degrees);return V((math.cos(a),0,-math.sin(a))),V((math.sin(a),0,math.cos(a)))
def material(name):
 m=bpy.data.materials.get(name)
 if m:return m
 m=bpy.data.materials.new(name);m.use_nodes=True
 nodes=m.node_tree.nodes;links=m.node_tree.links
 nodes.clear();out=nodes.new('ShaderNodeOutputMaterial');em=nodes.new('ShaderNodeEmission')
 col=nodes.new('ShaderNodeVertexColor');col.layer_name='Camp light';tex=nodes.new('ShaderNodeTexImage')
 tex.image=settings['images'].get(name);mix=nodes.new('ShaderNodeMixRGB');mix.blend_type='MULTIPLY';mix.inputs[0].default_value=1
 links.new(col.outputs['Color'],mix.inputs[1]);links.new(tex.outputs['Color'],mix.inputs[2]);links.new(mix.outputs[0],em.inputs[0]);links.new(em.outputs[0],out.inputs['Surface'])
 col.location=(-450,140);tex.location=(-450,-90);mix.location=(-100,85);em.location=(100,85);out.location=(300,85)
 if name in settings['backlights']:
  gain=settings['backlights'][name]
  strength=nodes.new('ShaderNodeMath');strength.operation='MULTIPLY_ADD';strength.label='LCD backlight'
  strength.inputs[1].default_value=1-gain;strength.inputs[2].default_value=gain
  links.new(col.outputs['Alpha'],strength.inputs[0]);links.new(strength.outputs[0],em.inputs['Strength'])
  strength.location=(-110,290)
 if name in (WINDOW_NET,CAMOUFLAGE_NET,CARGO_NET):
  test=nodes.new('ShaderNodeMath');test.operation='GREATER_THAN'
  if name==WINDOW_NET:
   # Unity imports alpha from luminance. The Blender colour socket is linear.
   cutoff=settings['net_cutoff']
   test.inputs[1].default_value=((cutoff+.055)/1.055)**2.4 if cutoff>.04045 else cutoff/12.92
   coverage=tex.outputs['Color']
  else:
   test.inputs[1].default_value=settings['alpha_cutoffs'][name]
   coverage=tex.outputs['Alpha']
  transparent=nodes.new('ShaderNodeBsdfTransparent');mask=nodes.new('ShaderNodeMixShader')
  links.new(coverage,test.inputs[0]);links.new(test.outputs[0],mask.inputs[0])
  links.new(transparent.outputs[0],mask.inputs[1]);links.new(em.outputs[0],mask.inputs[2]);links.new(mask.outputs[0],out.inputs['Surface'])
  test.location=(-100,-130);transparent.location=(100,-130);mask.location=(325,85);out.location=(525,85)
  m.use_backface_culling=name==WINDOW_NET
 return m
settings={'images':{},'mounts':{},'backlights':{},'alpha_cutoffs':{}}; parts=[]

def source_mesh(path):
    previous = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False, use_anim=False)
    imported = set(bpy.data.objects) - previous
    source, = [obj.data for obj in imported if obj.type == 'MESH']
    for obj in imported:
        bpy.data.objects.remove(obj, do_unlink=True)
    return source

def fitted_mesh(group, name, source, surface, rows):
    mesh = source.copy()
    mesh.name = name
    mesh.materials.clear()
    mesh.materials.append(material(surface))
    for polygon in mesh.polygons:
        polygon.material_index = 0
    obj = bpy.data.objects.new(name, mesh)
    group.objects.link(obj)
    obj['camp_batch'] = group.name
    # The scene fittings use Unity right/up/forward; Blender is Z-up.
    obj.matrix_world = Matrix((rows[0], rows[2], rows[1], (0, 0, 0, 1)))
    return obj

class Part:
 def __init__(self,batch,name,xf=None,surface='Camp',backlit=False):
  self.batch=batch;self.name=name;self.xf=xf or (lambda p:V(p));self.surface=surface
  self.backlit=backlit
  self.verts=[];self.index={};self.faces=[];self.uv=[];self.col=[];self.obj=None;parts.append(self)
 def face(self,points,paint,normal=None,tile='plain',uv=None,raw=False):
  pts=[V(p) for p in points]
  if len(pts)<3:return
  if uv is None:
   if len(pts)==4:uv=[(0,0),(1,0),(1,1),(0,1)]
   else:uv=[(.5+.47*math.cos(2*math.pi*i/len(pts)),.5+.47*math.sin(2*math.pi*i/len(pts))) for i in range(len(pts))]
  uv=list(uv)
  if normal is not None and (pts[1]-pts[0]).cross(pts[2]-pts[0]).dot(V(normal))<0:pts.reverse();uv.reverse()
  # Swap Y and Z, then reverse the winding to preserve the exterior normal.
  pts=[B(self.xf(p)) for p in reversed(pts)]; uv=list(reversed(uv))
  ids=[]
  for p in pts:
   key=tuple(round(v,7) for v in p)
   if key not in self.index:self.index[key]=len(self.verts);self.verts.append(key)
   ids.append(self.index[key])
  if len(set(ids))<3:return
  self.faces.append(ids);self.uv.append(uv if raw else [tile_uv(tile,p) for p in uv]);self.col.append(color(paint) if isinstance(paint,str) else paint)
 def finish(self):
  if not self.faces:return
  mesh=bpy.data.meshes.new(self.name);mesh.from_pydata(self.verts,[],self.faces);mesh.update()
  mesh.uv_layers.new(name='Surface');mesh.color_attributes.new(name='Camp light',type='BYTE_COLOR',domain='CORNER')
  uv=mesh.uv_layers['Surface'];colors=mesh.color_attributes['Camp light']
  for f,uvs,clr in zip(mesh.polygons,self.uv,self.col):
   for li,t in zip(f.loop_indices,uvs):
    uv.data[li].uv=t;colors.data[li].color_srgb=(1,1,1,0) if self.backlit else (*clr,1)
  ob=bpy.data.objects.new(self.name,mesh);collection=bpy.data.collections.get(self.batch)
  if not collection:collection=bpy.data.collections.new(self.batch);bpy.context.scene.collection.children.link(collection)
  collection.objects.link(ob);mesh.materials.append(material(self.surface));ob['camp_batch']=self.batch
  if self.batch in settings['mounts']:ob['unity_mount']=settings['mounts'][self.batch]
  self.obj=ob
def quad(g,o,u,v,paint,tile='plain'):
 o,u,v=map(V,(o,u,v));g.face([o,o+u,o+u+v,o+v],paint,tile=tile)
def box(g,c,size,paint,tile='metal',bevel=0):
 c=V(c);dx,dy,dz=(v/2 for v in size)
 b=min(bevel,dx*.6,dy*.65,dz*.6) if bevel>=.015 and min(size)>=.025 else 0
 if b:
  poly=[(-dx+b,-dz),(dx-b,-dz),(dx,-dz+b),(dx,dz-b),(dx-b,dz),(-dx+b,dz),(-dx,dz-b),(-dx,-dz+b)]
 else:poly=[(-dx,-dz),(dx,-dz),(dx,dz),(-dx,dz)]
 rings=[]
 levels=((-dy,1),(dy-b*.70,1),(dy,.96)) if b>=.026 else ((-dy,1),(dy,1))
 for y,k in levels:
  # Offset the upper and lower bevels a fixed distance regardless of the box footprint.
  rings.append([c+V((x*(1-(1-k)*min(1,b/dx*12)),y,z*(1-(1-k)*min(1,b/dz*12)))) for x,z in poly])
 g.face(rings[0],paint,-Y,tile);g.face(rings[-1],paint,Y,tile)
 for a,b2 in zip(rings,rings[1:]):
  for j in range(len(poly)):
   k=(j+1)%len(poly);face=[a[j],a[k],b2[k],b2[j]];g.face(face,paint,sum(face,V())/4-c,tile)
def panel(g,c,u,v,w,h,cut,depth,paint,face=None,tile='metal'):
 u,v=V(u).normalized(),V(v).normalized();n=v.cross(u).normalized();c=V(c)
 a,b=w/2,h/2;j=min(cut,a*.35,b*.35)
 xy=[(-a+j,-b),(a-j,-b),(a,-b+j),(a,b-j),(a-j,b),(-a+j,b),(-a,b-j),(-a,-b+j)] if j else [(-a,-b),(a,-b),(a,b),(-a,b)]
 p=[c+u*x+v*y for x,y in xy];q=[x-n*depth for x in p]
 g.face(p,face or paint,n,tile,[(x/w+.5,y/h+.5) for x,y in xy]);g.face(q,paint,-n)
 for i in range(len(p)):
  j=(i+1)%len(p);g.face([q[i],q[j],p[j],p[i]],paint,((p[i]+p[j])/2-c).normalized())
def rod(g,a,b,r,paint,sides=8,r2=None):
 a,b=V(a),V(b);t=(b-a).normalized()
 if not t.length:return
 u=t.cross(Z if abs(t.z)<.85 else Y).normalized();v=t.cross(u);r2=r if r2 is None else r2
 r1=[u*math.cos(i*2*math.pi/sides)+v*math.sin(i*2*math.pi/sides) for i in range(sides)]
 p=[a+r*x for x in r1];q=[b+r2*x for x in r1];g.face(p,paint,-t);g.face(q,paint,t)
 for i in range(sides):
  j=(i+1)%sides;g.face([p[i],p[j],q[j],q[i]],paint,r1[i]+r1[j])
def pipe(g,points,r,paint,sides=6):
 pts=list(map(V,points));t=(pts[1]-pts[0]).normalized();v=t.cross(Y if abs(t.y)<.9 else X).normalized();rings=[]
 for i,p in enumerate(pts):
  t=(pts[min(len(pts)-1,i+1)]-pts[max(0,i-1)]).normalized();v=(v-t*t.dot(v)).normalized();w=t.cross(v)
  rings.append([p+r*(v*math.cos(j*2*math.pi/sides)+w*math.sin(j*2*math.pi/sides)) for j in range(sides)])
 for i,(a,b) in enumerate(zip(rings,rings[1:])):
  for j in range(sides):
   k=(j+1)%sides;f=[a[j],a[k],b[k],b[j]];g.face(f,paint,sum(f,V())/4-(pts[i]+pts[i+1])/2)
 g.face(rings[0],paint,pts[0]-pts[1]);g.face(rings[-1],paint,pts[-1]-pts[-2])
def ribbon(g,a,b,width,normal,paint,tile='tape'):
 a,b,n=V(a),V(b),V(normal).normalized();side=(b-a).normalized().cross(n).normalized()*width/2
 g.face([a-side,b-side,b+side,a+side],paint,n,tile)
def label(g,center,u,v,w,h,tile,paint='white'):
 center=V(center);u=V(u).normalized()*w;v=V(v).normalized()*h
 o=center-u/2-v/2
 g.face([o,o+u,o+u+v,o+v],paint,v.cross(u),tile)
def bake():
 for part in parts:part.finish()
 def occluders(objects):
  verts=[];faces=[]
  for part in objects:
   if not part.obj or part.surface==WINDOW_NET:continue
   offset=len(verts);verts.extend(part.verts);faces.extend([[v+offset for v in f] for f in part.faces])
  return BVHTree.FromPolygons(verts,faces,all_triangles=False)
 whole=occluders(p for p in parts if not p.batch.endswith(' distant'))
 shell=occluders(p for p in parts if p.batch=='Shelter')
 sky=[B((math.cos(i*2.39996)*math.sqrt(1-y*y),y,math.sin(i*2.39996)*math.sqrt(1-y*y))) for i in range(36) for y in [(i+.5)/36]]
 sun=B((-.46,.79,-.40)).normalized(); entry=B((-.10,.26,-.96)).normalized()
 cache={}
 for part in parts:
  if not part.obj or part.surface==WINDOW_NET or part.backlit:continue
  if hasattr(part,'bake_surface'):
   part.bake_surface()
   continue
  is_shell=part.batch.startswith('Shelter');tree=shell if is_shell else whole
  mesh=part.obj.data;out=mesh.color_attributes['Camp light'].data
  for poly,base in zip(mesh.polygons,part.col):
   n=poly.normal.copy();center=poly.center
   for li in poly.loop_indices:
    vi=mesh.loops[li].vertex_index;p=mesh.vertices[vi].co
    k=(is_shell,tuple(round(x,3) for x in p),tuple(round(x,2) for x in n))
    if k not in cache:
     start=p.lerp(center,.023)+n*.012
     openness=0.;weight=0.;near=0.
     for ray in sky:
      dot=max(.05,(n.dot(ray)+.36)/1.36);hit=tree.ray_cast(start,ray,17)[3];weight+=dot
      if hit is None:openness+=dot
      elif hit<1.20:near+=dot*(1-hit/1.20)
      else:openness+=dot*min(.16,hit*.018)
     openness/=weight;near/=weight
     light=n.dot(sun)
     direct=max(0,light)*(1 if tree.ray_cast(start,sun,25)[0] is None else 0)
     door=max(0,n.dot(entry))*(1 if tree.ray_cast(start,entry,14)[0] is None else 0)
     hemi=.5+.5*n.z
     f=.52+.11*hemi+.245*openness+(.125 if is_shell else .19)*direct+.08*door-.215*near
     if is_shell:f-=.085*max(0,1-p.z/1.85)
     cache[k]=(f*1.035,f*.989,f*(.89+.055*openness))
    val=cache[k];out[li].color_srgb=tuple(min(1,x*y) for x,y in zip(base,val))+(1,)
