"""A single masonry chart turns the four outside walls of each terrace into one course."""
import numpy as np
from bonds import SIZE

UP=np.array([0.,1.,0.])
SIDES=np.array([[1.,0.,0.],[0.,0.,-1.],[-1.,0.,0.],[0.,0.,1.]])

class Wall:
    def __init__(self, triangle, normal, kind, levels):
        self.side=int(np.argmax(SIDES@normal))
        self.normal=SIDES[self.side]
        self.tangent=np.cross(UP,self.normal)
        self.wrapped=False
        self.scale=1.
        self.start=0.
        self.origin=0.
        self.period=0.
        self.bottom=triangle[:,1].min()
        self.top=triangle[:,1].max()
        self.kind=kind
        centre=triangle.mean(axis=0)
        for low,high,edge,slope in levels:
            if low-.0001<=centre[1]<=high+.0001:break
        else:return
        x0,x1,z0,z1=edge+slope*(centre[1]-low)
        corners=np.array([[x1,0,z1],[x1,0,z0],[x0,0,z0],[x0,0,z1]])
        corner=corners[self.side]
        sizes=np.linalg.norm(np.roll(corners,-1,axis=0)-corners,axis=1)
        t=triangle@self.tangent-corner@self.tangent
        if (abs((triangle-corner)@self.normal).max()>.045 or abs(normal@self.normal)<.99999 or
                t.min()<-.045 or t.max()>sizes[self.side]+.045):return
        self.wrapped=True
        self.bottom,self.top=low,high
        self.length=sizes[self.side]
        self.origin=corner@self.tangent
        self.start=sum(sizes[:self.side])
        self.period=sum(sizes)
        tile=SIZE[0] if kind==0 else 15.0
        self.repeats=max(1,round(self.period/tile))
        self.scale=self.repeats*tile/self.period
        self.ends=self.scale*np.array([self.start,self.start+self.length])

    def coords(self,points):
        return np.c_[(points@self.tangent-self.origin+self.start)*self.scale,points[:,1]]

    def displacement(self,points,depth):
        result=depth[:,None]*self.normal
        if not self.wrapped:return result
        along=points@self.tangent-self.origin
        # A miter shared by both sides even on a bevel halfway through a stone.
        for d,other in ((along,(self.side-1)%4),(self.length-along,(self.side+1)%4)):
            w=np.clip(1-d/.34,0,1)
            result+=depth[:,None]*w[:,None]*SIDES[other]
        return result

    def section(self,outline):
        u,y=outline.mean(axis=0)
        band=int((y+3)//16)*100
        if self.wrapped:
            for end,corner in zip(self.ends,(self.side,(self.side+1)%4)):
                if outline[:,0].min()-.03<=end<=outline[:,0].max()+.03:
                    return 4000+corner*1000+band
        along=u/self.scale+self.origin-self.start
        return self.side*1000+band+int((along+60)//19)
