"""Offline visibility and diffuse irradiance in the temple's metre-space frame.

Requires NumPy and Embreex. The editor's Capture temple bake lights command
exports the actual light transforms, opaque canyon casters and original doorway.
No shadow textures or runtime raycasts are used by the exterior.
"""
from pathlib import Path
import numpy as np
from embreex.rtcore_scene import EmbreeScene
from embreex.mesh_construction import TriangleMesh

from bake_lights import SceneLighting
from fractures import trim

ROOT = Path(__file__).resolve().parent
UP = np.array([0., 1., 0.])
LUMA = np.array([.2126, .7152, .0722])

def unit(x):
    return x / np.maximum(np.linalg.norm(x,axis=-1,keepdims=True),1e-12)

def frame(d):
    axis=np.zeros_like(d)
    vertical=abs(d[:,1]) < .88
    axis[vertical,1]=1
    axis[~vertical,2]=1
    a=unit(np.cross(d,axis))
    return a,np.cross(d,a)

def read_portal():
    parts=[]
    with (ROOT/"Portal guide.bin").open("rb") as f:
        magic,count=np.fromfile(f,"<i4",2)
        if magic!=0x31475054 or count!=5:raise ValueError("Temple portal guide does not match this bake")
        for _ in range(count):
            n=int(np.fromfile(f,"<i4",1)[0])
            p=np.fromfile(f,"<f4",3*n).reshape(-1,3)
            normals=np.fromfile(f,"<f4",3*n).reshape(-1,3)
            n=int(np.fromfile(f,"<i4",1)[0])
            faces=np.fromfile(f,"<i4",n).reshape(-1,3)
            parts.append((p,normals,faces))
    return parts

class RayMesh:
    def __init__(self,triangles):
        tri=np.ascontiguousarray(triangles,dtype=np.float32).reshape(-1,3,3)
        size=np.linalg.norm(np.cross(tri[:,1]-tri[:,0],tri[:,2]-tri[:,0]),axis=1)
        self.scene=EmbreeScene()
        self.geometry=TriangleMesh(self.scene,tri[size>1e-7])
    def distance(self,origin,direction):
        return self.scene.run(np.ascontiguousarray(origin,dtype=np.float32),
                              np.ascontiguousarray(direction,dtype=np.float32),query="DISTANCE")

class TempleIrradiance:
    def __init__(self,original,scars,extra=()):
        solid=[]
        for tri in original:
            w,f=trim(tri,np.eye(3),np.array([[0,1,2]]))
            if len(f):solid.extend((w@tri)[f])
        for _,poly,_ in scars:
            solid.extend(poly[[0,i,i+1]] for i in range(1,len(poly)-1))
        self.structural=RayMesh(solid)
        self.portal=read_portal()
        # Omit the animated door so the separate spill control can open the entrance.
        for p,_,f in self.portal[:4]:solid.extend(p[f])
        with (ROOT/"Canyon shadow casters.bin").open("rb") as f:
            magic,count=np.fromfile(f,"<i4",2)
            if magic!=0x31534354:raise ValueError("Invalid canyon shadow casters")
            canyon=np.fromfile(f,"<f4",int(count)*9).reshape(-1,3,3)
        self.canyon=RayMesh(canyon)
        self.world=RayMesh(np.concatenate((np.asarray(solid),canyon,np.asarray(extra).reshape(-1,3,3))))
        self.rig=SceneLighting()
        self.source_color=.50*self.rig.color+.50*(self.rig.color@LUMA)[:,None]
        self.irradiance_cache={}
        self.piece_cache={}

    def add_details(self,triangles):
        self.details=TriangleMesh(self.world.scene,np.ascontiguousarray(triangles,dtype=np.float32))

    def piece(self,point,normal):
        key=tuple(np.rint(np.r_[point,normal]*1000).astype(int))
        if key not in self.piece_cache:
            self.piece_cache[key]=self.irradiance(point[None,:],normal)[0]
        return self.piece_cache[key]

    def floor(self,points):
        direction=np.broadcast_to(-UP,points.shape)
        return points[:,1]-self.structural.distance(points,direction)

    def irradiance(self,points,normals):
        points=np.asarray(points,dtype=float)
        normals=np.broadcast_to(normals,points.shape)
        # Use a shared surface origin on either side of an FBX triangle boundary.
        origins=points+normals*.046
        direct=np.zeros_like(points)
        for k,center in enumerate(self.rig.position):
            delta=center-origins
            distance=np.linalg.norm(delta,axis=1)
            d=unit(delta)
            q=(distance/self.rig.radius[k])**2
            atten=np.maximum(0,1-q)**2/(1+12*q)
            if self.rig.directional[k]:
                d[:]=-self.rig.forward[k];distance[:]=1000;atten[:]=1
            if self.rig.spot[k]:
                cone=np.clip(((-d@self.rig.forward[k])-self.rig.outer[k])/
                             max(.001,self.rig.inner[k]-self.rig.outer[k]),0,1)
                atten*=cone*cone
            incidence=np.einsum("ij,ij->i",normals,d)
            used=(incidence>0)&(atten>.0001)
            if not used.any():continue
            direction=d[used];origin=origins[used];a,b=frame(direction)
            # A finite source softens only the silhouette of a real obstruction.
            seen=np.zeros(len(origin))
            for x,y in ((0,0),(.82,.07),(-.59,.65),(-.36,-.79),(.35,.46),(.38,-.41),(-.49,-.15)):
                ray=unit(direction+.042*(x*a+y*b))
                seen+=self.world.distance(origin,ray)>=distance[used]-.12
            direct[used]+=self.source_color[k]*(atten[used]*incidence[used]*seen/7.)[:,None]
        # Sky and nearby reflected light have different tints. Contact darkens
        # continuously with distance from actual surfaces, including stair cheeks.
        a,b=frame(normals);ambient=np.zeros_like(points)
        for i in range(14):
            h=(i+.5)/14.
            z=np.sqrt(h);r=np.sqrt(1-h);az=i*2.39996323
            d=z*normals+r*(np.cos(az)*a+np.sin(az)*b)
            dist=self.world.distance(origins,d)
            local=np.clip(dist/3.25,0,1)
            sky=np.clip(dist/17.,0,1)
            up=np.clip(d[:,1]*.70+.42,0,1)
            ambient+=(local*(.55+.45*sky))[:,None]*(np.array([.14,.145,.15])+
                    up[:,None]*[.20,.23,.27])
        return np.clip(.445*direct+1.09*ambient/14.+[.087,.092,.108],.045,2.45)

    def cached(self,points,normal):
        points=np.asarray(points)
        nkey=tuple(np.rint(normal*10000).astype(int))
        keys=[(nkey,*tuple(p)) for p in np.rint(points*320).astype(int)]
        indices=[i for i,k in enumerate(keys) if k not in self.irradiance_cache]
        if indices:
            values=self.irradiance(points[indices],normal)
            self.irradiance_cache.update((keys[i],v) for i,v in zip(indices,values))
        return np.array([self.irradiance_cache[k] for k in keys])
