"""Fit a level-roll Unity camera solely to reference running gear and two chassis z-direction cues.
Coordinates here are raw original concept pixels (1672 x 941). No anisotropic image correction.
The physical wheel never changes. Nuisance silhouette multipliers quantify the reference tyre discrepancy."""
import json, math
from pathlib import Path
import numpy as np
from scipy.optimize import least_squares
D=Path(__file__).parent
S=940/880
DX=(1500-1244*S)/2
DY=-5*S
O=np.array([DX,DY])
H=np.array([[1.191,.4876,1.6655],[1.191,.4876,-1.7237],[-1.191,.4876,1.6655],[-1.191,.4876,-1.7237]])
FACE=H+np.array([.167,0,0])
HOBS=np.array([[704,687],[195,622],[1043,635],[489,583]])
# Hidden rear hub has no visual correspondence; its shoulders/contact are used alone.
HUB_SIG=np.array([[1.9,2.3],[1.9,2.3],[22,16]])
# [left, top, right, bottom]; a null means occluded/inferred and not used.
TYRES=[[595,539,857,834],[115,500,313,745],[None,None,1187,754],[None,None,558,688]]
SIGMA=[[5,3,5,3],[5,4,5,4],[None,None,14,8],[None,None,22,9]]
RAIL=[((143,327),(375,344),5.5),((334,550),(567,584),12.0)]
def basis(q):
 yaw,pitch,dist,ax,ay,fov=q[:6]
 toward=np.array([np.sin(yaw)*np.cos(pitch),np.sin(pitch),np.cos(yaw)*np.cos(pitch)])
 target=np.array([ax,ay,0]); eye=target+toward*dist; f=-toward
 right=np.cross([0,1,0],f);right/=np.linalg.norm(right);up=np.cross(f,right)
 return eye,target,f,right,up,470/np.tan(fov/2)
def proj(q,p):
 eye,target,f,r,u,ff=basis(q);v=np.asarray(p)-eye;z=v@f
 return (np.stack([750+ff*(v@r)/z,470-ff*(v@u)/z],-1)-O)/S
# Cross section read from wheel generator. The actual cap radius is .4747345m.
def cloud(kR,kW):
 a=np.arange(192)*2*math.pi/192
 out=[]
 for dx,rad in [(-.208,.377),(-.189,.417),(-.151,.452),(-.095,.47),(0,.4747345),(.095,.47),(.151,.452),(.189,.417),(.208,.377)]:
  out.append(np.array([a*0+dx*kW,rad*kR*np.cos(a),rad*kR*np.sin(a)]).T)
 return np.concatenate(out)
def measures(q,observed_shape=True):
 shell=cloud(q[6] if observed_shape else 1,q[7] if observed_shape else 1)
 ext=[]
 for h in H:
  uv=proj(q,h+shell)
  ext.append(np.r_[uv.min(axis=0),uv.max(axis=0)].tolist())
 return np.array(ext)
def vp_res(q):
 eye,tar,f,r,u,ff=basis(q);z=np.array([0,0,-1])
 vp=(np.array([750+ff*(z@r)/(z@f),470-ff*(z@u)/(z@f)])-O)/S
 out=[]
 for a,b,sig in RAIL:
  d=vp-a;d/=np.linalg.norm(d);n=np.array([d[1],-d[0]])
  out.append(float(np.dot(np.subtract(b,a),n)))
 return out
def resid(q):
 hub=(proj(q,FACE)[:3]-HOBS[:3])/HUB_SIG
 ext=measures(q)
 er=[(ext[i,j]-e)/SIGMA[i][j] for i,row in enumerate(TYRES) for j,e in enumerate(row) if e is not None]
 return np.r_[hub.ravel(),er,[e/line[2] for e,line in zip(vp_res(q),RAIL)]]
q0=np.array([.81,.055,13.55,.095,1.376,.312,1.26,1.22])
fit=least_squares(resid,q0,bounds=([.5,-.1,7,-1,.5,.15,.9,.8],[1.3,.18,26,1.0,2.2,.62,1.6,1.9]),loss='soft_l1',max_nfev=300)
q=fit.x
eye,tar,f,r,u,ff=basis(q)
data={'eye':eye.tolist(),'look':tar.tolist(),'up':[0,1,0],'basis_up':u.tolist(),'width':1500,'height':940,'fov':float(q[5]*180/math.pi),'scale':S,'reference_offset_px':O.tolist(),'fit_vector':q.tolist(),'reference_hubs':HOBS.tolist(),'projected_hubs':proj(q,FACE).tolist(),'hub_residual_source_px':(proj(q,FACE)-HOBS).tolist(),'physical_extents_source_px':measures(q,False).tolist(),'concept_extents_source_px':TYRES,'diagnostic_scaled_tyre_extents':measures(q,True).tolist(),'rail_cue_perpendicular_error':vp_res(q),'reference_radius_factor':q[6],'reference_width_factor':q[7]}
if __name__=='__main__':
 (D/'camera.json').write_text(json.dumps(data,indent=2))
 print(json.dumps(data,indent=2))
