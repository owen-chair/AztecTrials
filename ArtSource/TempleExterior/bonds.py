"""The repeating bond, split stones and damaged arrises shared by the relief mesh and distant bake."""
from dataclasses import dataclass
import numpy as np

SIZE=np.array([9.8,5.6])

@dataclass
class Stone:
    outline: np.ndarray
    table: np.ndarray
    height: float
    tint: np.ndarray
    tilt: np.ndarray

def inset(poly,amount):
    """Intersect adjacent offset edges to retain each chip and split as the face is bevelled."""
    e=np.roll(poly,-1,axis=0)-poly
    normals=np.c_[-e[:,1],e[:,0]]/np.maximum(np.linalg.norm(e,axis=1)[:,None],1e-6)
    along=normals+np.roll(normals,1,axis=0)
    delta=along*(amount/np.maximum(.18,(normals*along).sum(axis=1)))[:,None]
    # An acute or very short chipped side can disappear before the nominal inset.
    # Limit the bevel to keep every surviving edge running in its original direction.
    shrink=-(np.roll(delta,-1,axis=0)-delta)
    projected=(shrink*e).sum(axis=1)
    closing=projected>1e-10
    fraction=min(1.,.90*np.min((e[closing]*e[closing]).sum(axis=1)/projected[closing])) if closing.any() else 1.
    return poly+delta*fraction

def split(poly,n,d):
    sd=poly@n-d
    res=[]
    for i,b in enumerate(poly):
        a=poly[i-1];da=sd[i-1];db=sd[i]
        if (da<0)!=(db<0):res.append(a+(b-a)*(da/(da-db)))
        if db>=0:res.append(b)
    return np.asarray(res)

def pattern():
    rng=np.random.default_rng(45192)
    heights=rng.uniform(.84,1.18,7)
    rows=np.r_[0,np.cumsum(heights)/sum(heights)*SIZE[1]]
    result=[]
    for row,(lo,hi) in enumerate(zip(rows[:-1],rows[1:])):
        lengths=rng.uniform(.60,1.48,5+(row%3!=0))
        shift=(row%2)*.82+rng.uniform(-.24,.24)
        edges=np.r_[0,np.cumsum(lengths)/sum(lengths)*SIZE[0]]+shift
        for col,(l,r) in enumerate(zip(edges[:-1],edges[1:])):
            b,t=lo+.010,hi-.010;l+=.014;r-=.014
            a,c,d,f=rng.uniform(.025,.155,4)
            if rng.random()<.31:
                if (row+col)%2:c*=2.6
                else:f*=2.5
            p=np.array([[l+a,b],[r-c,b],[r,b+c*.66],[r,t-d],[r-d*1.25,t],[l+f,t],[l,t-f*.79],[l,b+a*.84]])
            bits=[p]
            if (row*9+col*7)%11==3:
                n=np.array([1,rng.uniform(-.53,.61)])
                threshold=(p.mean(axis=0)@n)+rng.uniform(-.18,.18)
                bits=[split(p,n,threshold+.015),split(p,-n,-threshold+.015)]
            brightness=rng.uniform(-11.,10.);tint=np.array([brightness,brightness*.81,brightness*.66])+rng.uniform(-1.8,1.8,3)
            for fragment in bits:
                if len(fragment)<3:continue
                step=rng.uniform(.047,.109)
                result.append(Stone(fragment,inset(fragment,step),rng.uniform(.072,.170),tint+rng.uniform(-2.8,2.8),rng.uniform(-.026,.026,2)))
    return result

STONES=pattern()
