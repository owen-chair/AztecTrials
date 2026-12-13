"""Check feature seeds against genuine near LOD mesh edges in the packed Blender asset."""
import bpy, sys, json, math, heapq
from pathlib import Path
from mathutils import Vector
from mathutils.kdtree import KDTree
args=sys.argv[sys.argv.index('--')+1:]
out=Path(args[0]);inputs=list(map(Path,args[1:]))
# Coincident vertices may be split at seams, but an edge is always from a real polygon.
vertices=[];index={};graph=[]
def vid(vec):
 key=tuple(round(float(x),6) for x in vec)
 if key not in index:
  index[key]=len(vertices);vertices.append(Vector(key));graph.append(set())
 return index[key]
for name in ('L0_Body','L0_Glass'):
 o=bpy.data.objects[name];ids=[]
 for v in o.data.vertices:
  pt=o.matrix_world@v.co;ids.append(vid((pt.x,pt.z,pt.y)))
 for e in o.data.edges:
  a,b=(ids[k] for k in e.vertices);graph[a].add(b);graph[b].add(a)
kd=KDTree(len(vertices))
for i,q in enumerate(vertices):kd.insert(q,i)
kd.balance()
def near(a,b):
 axis=b-a;length2=axis.length_squared
 def f(v):
  h=(v-a).dot(axis)/max(length2,1e-10)
  return (v-(a+max(0,min(1,h))*axis)).length
 return f
def linked(start,end,tol):
 if start==end:return [start]
 if end in graph[start]:return [start,end]
 a,b=vertices[start],vertices[end];dev=near(a,b)
 stack=[(0.,start,0.)];best={start:0};parent={}
 while stack:
  _,i,cost=heapq.heappop(stack)
  if i==end:
   trace=[end]
   while trace[-1]!=start:trace.append(parent[trace[-1]])
   return list(reversed(trace))
  if best[i]<cost:continue
  for j in graph[i]:
   p=vertices[j];h=dev(p)
   if h>tol:continue
   length=(vertices[i]-p).length
   trial=cost+length*(1+6*h/max(tol,.001))
   if trial>=best.get(j,1e10):continue
   best[j]=trial;parent[j]=i
   heapq.heappush(stack,(trial+(p-b).length,j,trial))
 return []
source={}
for p in inputs:
 data=json.loads(p.read_text());source.update(data['paths'])
allpaths={};audit={}
for name,g in source.items():
 lines=g if isinstance(g[0][0],list) else [g]
 parts=[];missing=[];farthest=0;largest=0;edges=0
 for line in lines:
  current=[]
  for a,b in zip(line,line[1:]):
   va,ia,ea=kd.find(Vector(a));vb,ib,eb=kd.find(Vector(b));farthest=max(farthest,ea,eb)
   walk=[]
   if max(ea,eb)<.004:
    for width in (.001,.006,.019,.04):
     walk=linked(ia,ib,width)
     if walk:break
   if not walk:
    missing.append((a,b,round(ea,4),round(eb,4)))
    if len(current)>1:parts.append(current)
    current=[];continue
   dev=near(va,vb)
   largest=max(largest,max(dev(vertices[i]) for i in walk))
   if current and current[-1]!=walk[0]:
    if len(current)>1:parts.append(current)
    current=[]
   current.extend(walk[1:] if current else walk);edges+=len(walk)-1
  if len(current)>1:parts.append(current)
 allpaths[name]=[[list(vertices[i]) for i in seg] for seg in parts]
 audit[name]={'edgeCount':edges,'missing':missing,'maxSeedToVertex':farthest,'maxSpanDeviation':largest,'parts':len(parts)}
 if not parts or missing:print('TRACE GAP',name,'missing',len(missing),'out of',sum(len(z)-1 for z in lines),'largest seed error',round(farthest,3),flush=True)
out.parent.mkdir(exist_ok=True);out.write_text(json.dumps({'paths':allpaths},indent=2))
out.with_suffix('.audit.json').write_text(json.dumps(audit,indent=2))
print('TOPOLOGY',sum(v['edgeCount'] for v in audit.values()),'confirmed near mesh edges across',len(allpaths),'contours from',bpy.data.filepath)
