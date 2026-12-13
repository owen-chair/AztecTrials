"""Bake the canyon temple's eroded ashlar, exposed core and fallen stones.

Run with Python (NumPy, SciPy, Shapely 2.1+ and Embreex). The Unity Exterior menu can recapture the shell
guide from the original model. Recreate the finish atlas separately with bake_surface.py.
"""
from pathlib import Path
import math
import struct
import numpy as np
from scipy.spatial import Delaunay, cKDTree
from shadows import TempleIrradiance
from functools import lru_cache
from fractures import trim, bands, exposed_facets, missing, SITES, SITE_IDS
from walls import Wall
from bonds import split
from arrises import round_crown

SRC = Path(__file__).resolve().parent
OUT = SRC.parents[1] / "AztecTrials/Assets/Models/azec/temple/Weathered exterior"
SCALE = np.array([37.82353, 2.0060267, 37.82353])
UP = np.array([0., 1., 0.])


def smooth(a, b, v):
    t = np.clip((v-a)/(b-a), 0, 1)
    return t*t*(3-2*t)


def unit(v):
    return v / np.maximum(np.linalg.norm(v,axis=-1,keepdims=True),1e-12)


def load_guide():
    with (SRC/"Shell guide.bin").open("rb") as f:
        n, subs = struct.unpack("<ii",f.read(8))
        p = np.frombuffer(f.read(12*n),"<f4").astype(float).reshape(-1,3)*SCALE
        uv, light = [np.frombuffer(f.read(8*n),"<f4").reshape(-1,2) for _ in range(2)]
        tris, slots = [], []
        for s in range(subs):
            count, = struct.unpack("<i",f.read(4))
            if count <= 0 or count%3: raise ValueError("Invalid guide triangle count")
            table=np.frombuffer(f.read(4*count),"<i4").reshape(-1,3)
            tris.extend(table); slots.extend([s]*len(table))
        if f.read(1): raise ValueError("Unexpected guide data")
    return p, uv, light, np.array(tris), np.array(slots)


@lru_cache(maxsize=1)
def damaged_edges():
    # Only rock exposed inside the actual temple can weather its neighbours.
    # Sampling each face and its perimeter keeps the field continuous at course joins.
    samples=[]
    for _,poly,_ in SCARS:
        center=poly.mean(axis=0)
        samples.extend([center,*poly,*((poly+np.roll(poly,1,axis=0))*.5),*((poly+center)*.5)])
    return cKDTree(samples)

def wear_at(points):
    distance=damaged_edges().query(points)[0]
    x,y,z=points.T
    band=.19*np.sin(.81*x+.48*z+1.25*y)+.12*np.sin(.38*z-.92*x-.45*y)
    return 1-smooth(.16,3.65,distance+band)

# Small colonies start in protected lip joints. The position is shared by both faces of a corner.
COLONIES=np.array([
    [32.6,8.3,23.4,2.8,1.4], [32.8,8.2,-14.5,2.4,1.6], [28.0,16.1,10.9,2.0,1.3],
    [26.2,24.5,-18.7,2.6,1.5], [22.8,33.2,17.2,2.1,1.6], [12.3,24.4,26.1,2.3,1.6],
    [-24,8.3,32.5,2.9,1.8], [-27.9,15.9,-22,2.8,1.4], [16.3,34.1,-12.4,2.0,1.5],
    [36.9,1.0,20.7,3.4,1.3], [36.9,1.2,-11.2,3.0,1.4], [23.0,1.1,37.2,3.4,1.4],
])

def lichen(p):
    result=np.zeros(len(p))
    for x,y,z,width,height in COLONIES:
        q=(p[:,0]-x)**2+(p[:,2]-z)**2
        d=q/(width*width)+((p[:,1]-y)/height)**2
        result=np.maximum(result,1-smooth(.12,1.22,d))
    return result


def shadow_boundary(points,normal):
    if not len(points):return np.zeros(0,dtype=bool)
    # Keep more vertices only in a real penumbra or a contact gradient. Measuring
    # in the surface plane prevents a long original FBX diagonal becoming a shadow.
    first=unit(np.cross(normal, UP if abs(normal[1])<.85 else np.array([1.,0.,0.])))
    second=np.cross(normal,first)
    rays=[SUN.cached(points+delta,normal)@[.2126,.7152,.0722] for delta in
          (first*.83,-first*.83,second*.83,-second*.83)]
    return (np.ptp(rays,axis=0)>.17) | (damaged_edges().query(points)[0]<1.20) | (lichen(points)>.045)


def tessellate(v):
    # Common metre-space planes give both sides of a UV seam the same edge samples.
    # Contact shadows, local weathering and broken edges get the denser grid.
    coarse=4.8
    detail=1.06
    normal=np.cross(v[1]-v[0],v[2]-v[0])
    dims=sorted(np.argsort(abs(normal))[:2])
    face_normal=unit(normal)
    proj=v[:,dims]
    basis=(proj[1:]-proj[0]).T
    if abs(np.linalg.det(basis))<1e-7:return None
    inv=np.linalg.inv(basis)
    points=[np.eye(3)]
    for step, fine in ((coarse,False),(detail,True)):
        for a,b in ((0,1),(1,2),(2,0)):
            delta=v[b]-v[a]
            ts=[]
            for ax in range(3):
                if abs(delta[ax])<.01:continue
                # Use the same clipping lines on horizontal and vertical faces.
                low,high=sorted((v[a,ax],v[b,ax]))
                lines=np.arange(math.floor(low/step)+1,math.ceil(high/step))*step
                ts.extend((lines-v[a,ax])/delta[ax])
            t=np.asarray(ts);t=t[(t>1e-5)&(t<1-1e-5)]
            if fine and len(t):t=t[shadow_boundary(v[a]+t[:,None]*delta,face_normal)]
            if len(t):
                ws=np.zeros((len(t),3));ws[:,a]=1-t;ws[:,b]=t;points.append(ws)
        lines=[np.arange(math.floor(v[:,ax].min()/step)+1,math.ceil(v[:,ax].max()/step))*step for ax in dims]
        if not len(lines[0]) or not len(lines[1]):continue
        xy=np.stack(np.meshgrid(*lines),axis=-1).reshape(-1,2)
        t=(xy-proj[0])@inv.T
        ws=np.c_[1-t.sum(axis=1),t]
        ws=ws[ws.min(axis=1)>1e-5]
        if fine and len(ws):ws=ws[shadow_boundary(ws@v,face_normal)]
        if len(ws):points.append(ws)
    weights=np.unique(np.concatenate(points).round(7),axis=0)
    chart=Delaunay((weights@v)[:,dims])
    faces=chart.simplices
    a,b,c=np.moveaxis(weights[faces,1:],1,0)
    area=(b[:,0]-a[:,0])*(c[:,1]-a[:,1])-(b[:,1]-a[:,1])*(c[:,0]-a[:,0])
    faces=faces.copy();faces[area<0]=faces[area<0,::-1]
    return weights,faces[abs(area)>1e-7],chart,dims


class Surface:
    def __init__(self):
        self.points=[]; self.faces=[]; self.cache={}

    def add(self,pos,uv,core_uv,kind,loss,tint,faces):
        # Values are canonicalized at much finer than texel resolution to weld shared edges.
        pos=pos/SCALE
        records=np.c_[pos,uv,core_uv,np.full(len(pos),kind),loss,tint]
        indices=[]
        for row in records:
            key=tuple(row[:9].round(7))+tuple(np.clip(np.rint(row[9:]*255),0,255).astype(int))
            i=self.cache.get(key)
            if i is None:
                i=len(self.points);self.cache[key]=i;self.points.append(key)
            indices.append(i)
        self.faces.extend(np.asarray(indices)[faces].ravel())

    @staticmethod
    def compact(a,triangles):
        # Filter after float32 conversion. Intersections on a UV seam can quantize to the
        # same position even when their UVs require separate Unity vertex indices.
        world=a[:,:3].astype("<f4").astype(float)*SCALE
        p=world[triangles]
        area=np.linalg.norm(np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0]),axis=1)
        longest=np.maximum.reduce([np.linalg.norm(p[:,j]-p[:,(j+1)%3],axis=1) for j in range(3)])
        triangles=triangles[area>np.maximum(1e-10,longest*.00018)]
        _,unique=np.unique(np.sort(triangles,axis=1),axis=0,return_index=True)
        triangles=triangles[np.sort(unique)]
        used,local=np.unique(triangles,return_inverse=True)
        return a[used],local.reshape(-1,3)

    def write(self,f,*,crown=False,relief=False):
        a,local=self.compact(np.asarray(self.points),np.asarray(self.faces).reshape(-1,3))
        if crown:
            # Shape the visible stones after the original bake. The distant shell,
            # guide, collision, and separate portal meshes keep their exact form.
            a[:,:9]=a[:,:9].astype("<f4")
            a[:,:3]*=SCALE
            a,local=round_crown(a,local,LEVELS,relief)
            a[:,:3]/=SCALE
            a,local=self.compact(a,local)
        if len(a)>65535:raise ValueError("Temple mesh exceeds 16-bit range")
        f.write(struct.pack("<ii",len(a),local.size))
        f.write(a[:,:9].astype("<f4").tobytes());f.write(a[:,9:].astype("u1").tobytes())
        f.write(local.astype("<u2").tobytes())
        return len(a),len(local)


def palette(p,normal,loss):
    x,y,z=p.T
    along=x+z
    rain=.53*np.sin(.39*along+.06*y)+.31*np.sin(1.08*along-.09*y)+.19*np.sin(.19*x+.27*z)
    tiers=np.array([8.64,16.60,24.83,34.57,47.90])
    below=tiers[None,:]-y[:,None]
    shelter=np.exp(-np.min(np.where(below>=0,below,60),axis=1)/2.4)
    stain=smooth(.22,.81,rain)*(.07+.39*shelter)+.13*loss
    patina=1-stain[:,None]*[.35,.31,.27]
    # Bedding changes gradually over many blocks. Exposed higher masonry dries paler.
    bed=.48*np.sin(.134*x+.16*z+.09*y)+.52*np.cos(.19*y-.043*along)
    patina*=1+bed[:,None]*[.051,.021,-.015]
    patina*=1+smooth(23.,43.,y)[:,None]*[.079,.041,.019]
    # Measure damp against the actual grade at the outside of the foundation.
    foot=y<6.5
    if foot.any():
        probes=p[foot]+normal*.28
        probes[:,1]=10.
        depth=SUN.canyon.distance(probes,np.broadcast_to(-UP,probes.shape))
        height=y[foot]-(10.-depth)
        contact=(1-smooth(.06,2.75+.44*np.sin(along[foot]*.57),height))*(depth<18.)
        patina[foot]*=1-contact[:,None]*[.31,.38,.43]
    shade=SUN.cached(p,normal)
    # Retain muted clay in skylit shadow and richer, darker beds on the lower facade.
    direct=smooth(.46,.96,shade@[.2126,.7152,.0722])
    patina*=1-direct[:,None]*(.133-.069*smooth(27.,43.,y)[:,None])
    patina*=1+(1-direct[:,None])*[-.015,.105,.195]
    if normal[1]<-.60:patina*=.84
    # The original staircase advances by 0.71 m per 1.5 m riser.
    lane=(abs(z)<6.11)&(x>23.9)&(x<41.5)&(y<34.7)
    if lane.any():
        nose=41.33-(y+1.01)*(.713/1.5)
        centre=1-smooth(4.2,6.1,abs(z))
        if normal[1]>.8:
            exposed=smooth(-.62,-.04,x-nose)
            patina[lane]*=(1.+(.26+.41*exposed[lane])*centre[lane])[:,None]
        elif normal[0]>.80:
            patina[lane]*=(.86+.05*centre[lane])[:,None]
    colonies=lichen(p)*(.81+.16*np.sin(along*2.17+.9*y))
    patina*=1-colonies[:,None]*[.64,.30,.57]
    return np.sqrt(np.clip(shade*patina/2.5,.0005,1.))



def projection(p,normal):
    if abs(normal[1])>.68:return p[:,[0,2]]
    tangent=p[:,2]*(-1 if normal[0]>0 else 1) if abs(normal[0])>abs(normal[2]) else p[:,0]*(1 if normal[2]>0 else -1)
    return np.c_[tangent,p[:,1]]

def is_stair_riser(v,n):
    return (n[0]>.99 and np.abs(v[:,2]).max()<6.12 and v[:,0].min()>23.7
            and v[:,1].max()<34.65 and np.ptp(v[:,1])>.5)


@lru_cache(maxsize=None)
def light_field(index):
    ids=IX[index];v=PV[index];normal=NORMAL[index]
    weights,faces,chart,dims=tessellate(v)
    points=weights@v
    return weights,faces,chart,dims,palette(points,normal,wear_at(points))**2

def wall_color(index,weights):
    _,_,tri,dims,power=light_field(index)
    clipped=np.maximum(weights,0)
    clipped/=np.maximum(clipped.sum(axis=1,keepdims=True),1e-12)
    xy=(clipped@PV[index])[:,dims]
    cell=tri.find_simplex(xy,tol=1.e-5)
    if (cell<0).any():raise ValueError("Point outside its temple lighting chart")
    transform=tri.transform[cell];bary=np.einsum("nij,nj->ni",transform[:,:2],xy-transform[:,2])
    bary=np.c_[bary,1-bary.sum(axis=1)]
    return np.sqrt(np.maximum(np.einsum("ni,nij->nj",bary,power[tri.simplices[cell]]),0))


def shell(out):
    for index,ids in enumerate(IX):
        v=PV[index];n=NORMAL[index]
        if np.linalg.norm(np.cross(v[1]-v[0],v[2]-v[0]))<1.e-6:continue
        result=light_field(index)
        weights,faces=trim(v,*result[:2])
        if not len(faces):continue
        p=weights@v;loss=wear_at(p);plane=projection(p,n)
        kind=2 if SLOT[index]==2 and abs(n[1])<.72 else (1 if SLOT[index]==1 or n[1]>.68 else 0)
        wall=Wall(v,n,kind,LEVELS) if kind in (0,2) and max(abs(n[0]),abs(n[2]))>.99999 else None
        if kind==2:
            uv=weights@UV[ids]
            if wall and wall.wrapped:uv[:,0]=wall.coords(p)[:,0]/15.
        elif kind==1:uv=plane/[8.2,6.4]
        else:uv=(wall.coords(p) if wall else plane)/[9.8,5.6]
        # The full-width step fronts were reusing a wall pattern across each riser.
        # Attach one dressed stair course to the two true edges of each original step.
        if is_stair_riser(v,n):
            kind=5
            step=round((v[:,1].min()+1.01)/1.5)
            uv=np.c_[p[:,2]/7.3+step*.379,np.clip((p[:,1]-v[:,1].min())/np.ptp(v[:,1]),.004,.996)]
        core=plane/[5.8,6.1]+[.18,.29]
        mix=smooth(.46,.94,loss)*(.37 if abs(n[1])>.68 else (.69 if kind!=2 else .53))
        out.add(p,uv,core,kind,mix,wall_color(index,weights),faces)

def footing(out):
    # Continue the existing lowest course only where its bottom is above the actual earth.
    # Both levels share this strip. Its outer edge is recessed from the original face.
    rendered=np.asarray(out.points)[:,:3]*SCALE
    base=P[(abs(P[:,0])>8)&(abs(P[:,2])>8),1].min()
    edge=max(abs(P[np.isclose(P[:,1],base,atol=.01)&(abs(P[:,2])>8),0]))
    for n in (np.array([1.,0.,0.]),np.array([-1.,0.,0.]),np.array([0.,0.,1.]),np.array([0.,0.,-1.])):
        side=np.cross(UP,n)
        boundary=rendered[(abs(rendered@n-edge)<.01)&(abs(rendered[:,1]-base)<.002)]
        top=np.unique(boundary.round(6),axis=0)
        top=top[np.argsort(top@side)]
        if len(top)<2:raise ValueError("Missing lower temple boundary")
        start=top+n*.04+UP*12.
        depth=SUN.canyon.distance(start,np.broadcast_to(-UP,start.shape))
        delta=np.where(depth<24.,np.clip(depth-12.+.18,0.,4.),0.)
        # Preserve a connected return at the point where the ground crosses the stone.
        extent=np.maximum(delta,.010)
        p=np.stack((top,top-UP*extent[:,None]-n*.015),axis=1).reshape(-1,3)
        pairs=np.where((delta[:-1]>.012)|(delta[1:]>.012))[0]*2
        if not len(pairs):continue
        faces=(pairs[:,None]+np.array([[0,1,2,2,1,3]])).reshape(-1,3)
        block=p[faces[0]]
        if np.cross(block[1]-block[0],block[2]-block[0])@n<0:faces=faces[:,::-1]
        uv=np.c_[p@side/4.6,p[:,1]/2.3];loss=np.zeros(len(p))
        color=np.sqrt(SUN.cached(p+n*.025,n)*[.63,.56,.51]/2.5)
        out.add(p,uv,uv,3,loss,color,faces)


def hit_on_face(origin,axis,sign,maxdepth):
    # Orthogonal ray in architectural metres; sample the real face, including the original lightmap chart.
    dims=[d for d in range(3) if d!=axis]
    a=PV[:,0];b=PV[:,1]-a;c=PV[:,2]-a
    det=b[:,dims[0]]*c[:,dims[1]]-b[:,dims[1]]*c[:,dims[0]]
    d=origin[dims]-a[:,dims]
    safe=np.where(abs(det)>1e-7,det,1)
    u=(d[:,0]*c[:,dims[1]]-d[:,1]*c[:,dims[0]])/safe
    v=(b[:,dims[0]]*d[:,1]-b[:,dims[1]]*d[:,0])/safe
    h=a[:,axis]+b[:,axis]*u+c[:,axis]*v
    valid=(abs(det)>1e-7)&(NORMAL[:,axis]*sign>.68)&(u>-.0001)&(v>-.0001)&(u+v<1.0001)&(h*sign<maxdepth+.001)
    if not valid.any():return None
    k=np.argmax(np.where(valid,h*sign,-1e7))
    weights=np.array([1-u[k]-v[k],u[k],v[k]])
    p=weights@PV[k];uv=weights@LIGHT_UV[IX[k]]
    return p,uv,NORMAL[k]


def stone(out,centre,e1,e2,outward,width,height,depth,light,rng,fallen=False):
    # Fractured arrises and a shallow taper give each surviving facing stone a recessed joint.
    corners=rng.uniform(.08,.23,4)*min(width,height)
    if fallen:corners[rng.integers(4)]*=rng.uniform(1.4,2.6)
    a,b=width/2,height/2
    border=np.array([[-a+corners[0],-b],[a-corners[1],-b],[a,-b+corners[1]],
                     [a,b-corners[2]],[a-corners[2],b],[-a+corners[3],b],[-a,b-corners[3]],[-a,-b+corners[0]]])
    if fallen:
        # A fractured end follows an oblique plane across the block, while part
        # of its original dressed outline survives at the opposite end.
        dims=np.array([a,b])
        norm=unit(rng.uniform(-1.,1.,2))
        outline=border/dims
        border=split(outline,-norm,-((outline@norm).max()-rng.uniform(.42,.96)))*dims
    rear=centre+border[:,0,None]*e1+border[:,1,None]*e2
    inset=border*rng.uniform(.85,.94)
    if fallen:
        # Rest the entire footprint on the surviving terrace. A centre-point check
        # alone allowed long shards to hang beyond a chipped lip.
        tests=np.vstack((rear,(rear+np.roll(rear,1,axis=0))*.5,rear.mean(axis=0)))
        floor=SUN.floor(tests+UP*1.10)
        if np.any(abs(floor-tests[:,1])>.62) or np.ptp(floor)>.28:return
        rear[:,1]=floor[:len(rear)]-.105
    lip=centre+inset[:,0,None]*e1+inset[:,1,None]*e2+outward*depth
    lip+=rng.uniform(-.14,.08,(len(lip),1))*depth*outward
    if fallen:
        # A fragment tends to land on an edge. Nick one end deeply and expose a fresh angular fracture.
        axis=unit(rng.uniform(-1.,1.,2))
        end=border@axis
        lip-=np.maximum(0,end/(max(abs(end))+1e-5))[:,None]*outward*depth*rng.uniform(.22,.58)
    tint=rng.uniform(.80,1.15)
    if np.dot(np.cross(e1,e2),outward)<0:
        rear=rear[::-1];lip=lip[::-1];inset=inset[::-1];border=border[::-1]
    sun=RIG.direction(centre)
    rays=unit(border[:,0,None]*e1+border[:,1,None]*e2)
    foot=.57+.12*np.maximum(0,rays@sun)+.07*np.maximum(0,rays[:,1])
    high=(.99 if fallen else .94)+.10*(rays@sun)
    def shade(value):
        return np.sqrt(np.clip(value[:,None]*light*tint/2.5,.0005,1))
    def surface(vertices,coords,value,faces):
        # The dressed door jamb also needs metre-scale stone grain at arm's length.
        uv=grain_origin+coords/[4.9,1.74]
        kind=4
        out.add(vertices,uv,uv,kind,np.zeros(len(vertices)),shade(value),np.asarray(faces))
    count=len(lip)
    front=[(0,i,i+1) for i in range(1,count-1)]
    grain_origin=rng.random(2)
    if fallen:
        peak=lip.mean(axis=0)+depth*rng.uniform(.07,.22)*outward
        around=[(i,(i+1)%count,count) for i in range(count)]
        surface(np.vstack((lip,peak)),np.vstack((inset,inset.mean(axis=0))),np.r_[high,high.mean()*1.04],around)
    else:
        surface(lip,inset,high,front)
    surface(rear,border,foot,np.asarray(front)[:,::-1])
    # One unfolded UV strip around the sides preserves texel proportions even on a
    # deep fracture. Only the first/last UV seam needs a second vertex.
    seg=np.roll(rear,-1,axis=0)-rear
    lengths=np.linalg.norm(seg,axis=1)
    station=np.r_[0.,np.cumsum(lengths)]
    altitude=np.linalg.norm(lip-rear,axis=1)
    u=station-.5*station[-1]
    v=np.r_[altitude,altitude[0]]
    order=np.r_[np.arange(count),0]
    side_coords=np.vstack((np.c_[u,-v*.5],np.c_[u,v*.5]))
    facet=unit(np.cross(seg,lip-rear))
    corner=unit(facet+np.roll(facet,1,axis=0))
    side=.87+.14*np.maximum(0,corner@sun)
    indices=[]
    for i in range(count):
        j=i+1;t=count+1
        indices.extend(((i,j,t+j),(i,t+j,t+i)))
    surface(np.vstack((rear[order],lip[order])),side_coords,
            np.r_[(foot*side)[order],(high*side)[order]],indices)


def core_faces(out,lod):
    for cell,poly,n in SCARS:
        fan=np.array([(0,i,i+1) for i in range(1,len(poly)-1)])
        p=poly[fan]
        areas=np.linalg.norm(np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0]),axis=1)/2
        area=sum(areas)
        if area<1e-10:continue
        # Keep rock size and direction continuous across the facets of a single fall.
        site=int(SITE_IDS[cell]);x,z,lo,hi,left,right,depth,bearing=SITES[site]
        angle=np.deg2rad(bearing)
        radial=np.array([np.sign(x)*np.cos(angle),0.,np.sign(z)*np.sin(angle)])
        tangent=np.array([np.sign(x)*np.sin(angle),0.,-np.sign(z)*np.cos(angle)])
        # Survey in the direction of the slumped bedding. Height alone stretches a rock
        # texture to lines on the shoulders where a fracture flattens out.
        uv=np.c_[poly@tangent,poly[:,1]*.77-(poly@radial)*.78]/[5.3,4.6]
        light=SUN.irradiance(poly,n)
        color=np.sqrt(light/2.5)*(.80+.08*np.maximum(0,n[1]))
        out.add(poly,uv,uv,3,np.zeros(len(poly)),color,fan)
        # The fracture is one continuous exposed surface. Separate stones projected
        # from the cut face produced silhouettes with no supporting masonry.


def doorway(out):
    # Hammer-dressed jambs and a three-stone header around the separate, moving door.
    # All blocks end outside the original clear opening, with the live wall switch further to the right.
    n=np.array([1.,0,0]);along=np.array([0.,0,-1.])
    rng=np.random.default_rng(91903)
    for side in (-1,1):
        for i in range(5):
            h=34.60+(i+.5)*1.47
            p=np.array([0.,h,side*4.12])
            hit=hit_on_face(p,0,1,18)
            if hit:
                point,uv,_=hit
                stone(out,point-n*.040,along,UP,n,.89+rng.uniform(0,.16),1.43,.35+rng.uniform(.04,.13),SUN.piece(point+n*.35,n)*.98,rng)
    edges=np.array([-4.74,-2.1,2.68,4.74])
    for a,z in zip(edges[:-1],edges[1:]):
        hit=hit_on_face(np.array([0.,42.39,(a+z)*.5]),0,1,18)
        if hit:
            point,uv,_=hit
            stone(out,point-n*.040,along,UP,n,z-a-.035,1.03,.51,SUN.piece(point+n*.49,n),rng)


def masonry_details(out,lod):
    # Piles sit under individual failures, clear of the stair treads and summit doorway.
    piles=[(17.9,34.7,13.8),(17.3,34.7,-12.1),(-17.4,34.7,-13.9),(24.4,25.0,13.8),
           (9.0,16.9,28.6),(29.1,8.8,24.0),(33.9,2.2,28.5),(34.7,2.2,-17.9),
           (11.4,8.9,-31.6),(-24.1,25.1,-23.8),(-28.9,17.,13.7),(-12.3,2.4,34.0)]
    piles.extend([(17.7,34.7,-13.4),(15.1,34.7,-18.0),(23.6,25.0,-22.5),
                  (24.9,16.9,24.0),(21.0,8.9,-30.7),(-16.7,34.7,15.6)])
    for k,(x,y,z) in enumerate(piles):
        for i in range(7 if k%3==0 else 5):
            if lod and i>3:continue
            rng=np.random.default_rng(21078+113*k+503*i)
            u=x+rng.uniform(-2.4,2.4);v=z+rng.uniform(-1.85,1.85)
            hit=hit_on_face(np.array([u,y,v]),1,1,y)
            if hit is None:continue
            p,uv,normal=hit
            if p[1]<y-2 or abs(p[2])<8.3:continue
            orientation=rng.uniform(-np.pi,np.pi)
            e1=np.array([math.cos(orientation),rng.uniform(-.32,.29),math.sin(orientation)])
            e1=unit(e1);e2=unit(np.cross(UP,e1));up=unit(np.cross(e1,e2))
            width=rng.uniform(1.35,2.65)*(1 if i<3 else .65)
            if missing(p):continue
            stone(out,p-UP*.13,e1,e2,up,width,width*rng.uniform(.51,.85),width*rng.uniform(.34,.60),
                  SUN.piece(p+UP*.65,normal)*.89,rng,True)


def prepare():
    global P,UV,LIGHT_UV,IX,SLOT,PV,NORMAL,RIG,LEVELS,SCARS,SUN
    P,UV,LIGHT_UV,IX,SLOT=load_guide()
    PV=P[IX];NORMAL=unit(np.cross(PV[:,1]-PV[:,0],PV[:,2]-PV[:,0]))
    LEVELS=bands(P,hit_on_face)
    SCARS=list(exposed_facets(LEVELS))
    SUN=TempleIrradiance(PV,SCARS);RIG=SUN.rig
    # Include the close rubble in the static bake as well. Ground contacts, jambs
    # and the broad terrace shadows then use the same occluders at both LODs.
    class Casters:
        def __init__(self):self.faces=[]
        def add(self,positions,uv,core,kind,loss,tint,faces):self.faces.extend(positions[faces])
    casters=Casters()
    masonry_details(casters,0);doorway(casters)
    SUN.add_details(casters.faces)
    SUN.irradiance_cache.clear()


def bake():
    prepare()
    OUT.mkdir(exist_ok=True)
    target=OUT/"Canyon temple.templestone"
    staged=target.with_suffix(".tmp")
    with staged.open("wb") as file:
        file.write(b"TMP1")
        for level in (0,1):
            mesh=Surface();shell(mesh);footing(mesh);core_faces(mesh,level);masonry_details(mesh,level);doorway(mesh)
            verts,tris=mesh.write(file,crown=(level==0))
            print("LOD",level,verts,"vertices",tris,"triangles",flush=True)
    staged.replace(target)

if __name__=="__main__":bake()
