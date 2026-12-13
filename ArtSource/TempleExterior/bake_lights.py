"""Use the world's actual baked lights to resolve relief normals within the captured irradiance."""
from functools import lru_cache
from pathlib import Path
import json
import numpy as np

def vec(obj):
    return np.array([obj[k] for k in 'xyz'])

class SceneLighting:
    def __init__(self):
        path=Path(__file__).with_name("Scene lights.json")
        self.lamps=json.loads(path.read_text(encoding="utf-8-sig"))['lamps']
        self.position=np.array([vec(l['position']) for l in self.lamps])
        self.forward=np.array([vec(l['forward']) for l in self.lamps])
        self.color=np.array([vec(l['linearColor'])*l['intensity'] for l in self.lamps])
        self.radius=np.array([max(.001,l['range']) for l in self.lamps])
        self.directional=np.array([l['type']=='Directional' for l in self.lamps])
        self.spot=np.array([l['type']=='Spot' for l in self.lamps])
        self.inner=np.cos(np.deg2rad([l['innerAngle']*.5 for l in self.lamps]))
        self.outer=np.cos(np.deg2rad([l['outerAngle']*.5 for l in self.lamps]))

    @lru_cache(maxsize=10000)
    def incident(self,grid):
        delta=self.position-np.array(grid)*1.5
        distance=np.linalg.norm(delta,axis=1)
        direction=delta/np.maximum(distance[:,None],.0001)
        direction[self.directional]=-self.forward[self.directional]
        q=(distance/self.radius)**2
        atten=np.maximum(0,1-q)**2/(1+12*q)
        atten[self.directional]=1
        spot_cos=(-direction*self.forward).sum(axis=1)
        cone=np.clip((spot_cos-self.outer)/np.maximum(.001,self.inner-self.outer),0,1)
        atten[self.spot]*=cone[self.spot]**2
        weights=atten[:,None]*self.color
        return direction,weights

    def sample(self,point):
        return self.incident(tuple(np.rint(point/1.5).astype(int)))

    def direction(self,point):
        d,w=self.sample(point)
        summed=(d*w.mean(axis=1)[:,None]).sum(axis=0)
        return summed/max(.035,np.linalg.norm(summed))

    def bevel(self,point,normal,normals):
        d,w=self.sample(point)
        base=np.maximum(d@normal,0)@w
        raised=np.maximum(normals@d.T,0)@w
        # Only rotate the direct part of the captured light. Indirect stays in occluded joints.
        ambient=.20+w.sum(axis=0)*.22
        return np.clip((raised+ambient)/(base+ambient),.52,1.37)
