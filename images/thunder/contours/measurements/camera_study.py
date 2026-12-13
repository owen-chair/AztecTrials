"""Calibration evidence and local identifiability from running gear only."""
from pathlib import Path
import numpy as np,json,math
from PIL import Image,ImageDraw,ImageFont
from scipy.spatial import ConvexHull
from calibrate import D,H,FACE,HOBS,HUB_SIG,TYRES,SIGMA,RAIL,proj,measures,resid,basis,cloud,fit,q
from overlay import FONT,REF,BG,FG,MUTED,font
dof=len(fit.fun)-len(q)
cov=np.linalg.pinv(fit.jac.T@fit.jac) * max(1,2*fit.cost/dof)
std=np.sqrt(np.diag(cov))
def sensitiv(p):
 J=np.column_stack([(proj(q+np.eye(8)[i]*.00001,p)-proj(q-np.eye(8)[i]*.00001,p))/.00002 for i in range(8)])
 return list(np.sqrt(np.diag(J@cov@J.T)))
data={'method':'Local linearization of robust reprojection residuals at frozen camera including two nuisance tyre extents. Correlated; uncertainty conditional on assumed uncertainties.','degrees_of_freedom':dof,'fov_local_standard_deviation_deg':math.degrees(std[5]),'yaw_local_standard_deviation_deg':math.degrees(std[0]),'pitch_local_standard_deviation_deg':math.degrees(std[1]),'distance_local_standard_deviation_m':std[2],'diagnostic_projection_std_px':{str(p):sensitiv(p) for p in ([0,1.6,2.67],[.85,2.25,.4],[1.3,1.45,1.65])}}
(D/'camera-confidence.json').write_text(json.dumps(data,indent=2))
im=Image.open(REF).convert('RGB')
box=(45,310,1215,858);width=1300;s=width/(box[2]-box[0]);h=round((box[3]-box[1])*s)
sheet=Image.new('RGB',(width+32,h+265),BG);dr=ImageDraw.Draw(sheet);left=16;top=84
sheet.paste(im.crop(box).resize((width,h),Image.Resampling.LANCZOS),(left,top))
def to(uv):return tuple((np.array(uv)-box[:2])*s+np.array([left,top]))
def ink(path,col,width,dash=False):
 pts=[np.array(to(x)) for x in path]
 for a,b in zip(pts,pts[1:]):
  v=b-a;ln=np.linalg.norm(v)
  if ln<.001:continue
  if not dash:dr.line((tuple(a),tuple(b)),fill=col,width=width);continue
  for t in np.arange(0,ln,11):
   dr.line((tuple(a+t*v/ln),tuple(a+min(t+5,ln)*v/ln)),fill=col,width=width)
def cross(xy,col,r):
 u,v=to(xy);dr.line((u-r,v,u+r,v),fill=col,width=2);dr.line((u,v-r,u,v+r),fill=col,width=2)
for i,node in enumerate(H):
 a=proj(q,node+cloud(1,1));v=ConvexHull(a).vertices;ink(a[np.r_[v,v[0]]],'#53e5ff',3, i>=2)
 cross(proj(q,FACE[i]),'#53e5ff',8)
 if i<3:
  u,v=to(HOBS[i]);dr.ellipse((u-6,v-6,u+6,v+6),outline='#ffce59',width=2)
 elif i==3:
  u,v=to(proj(q,FACE[i]));dr.text((u-80,v-23),'hidden hub',font=font(14,True),fill='#eaf8fc',stroke_width=2,stroke_fill='#283139')
 for j,e in enumerate(TYRES[i]):
  if e is None:continue
  x,y=({0:(e,HOBS[i][1]),1:(HOBS[i][0],e),2:(e,HOBS[i][1]),3:(HOBS[i][0]+15,e)})[j]
  if (j==2 and i>=2):continue # far lateral extremes are heavily camouflaged/occluded
  aa,bb=((x-10,y),(x+10,y)) if j in (1,3) else ((x,y-10),(x,y+10))
  ink([aa,bb],'#ffce59',3)
for a,b,sig in RAIL:ink([a,b],'#ee93c1',3)
dr.text((16,7),'Wheel-based camera calibration',font=font(32,True),fill=FG);dr.text((16,53),'Cyan: physical wheel projections     Gold: visible art hub and tread/contact observations     Pink: measured parallel-line cues',font=font(18),fill=FG)
y=h+top+13
for line in [
 'Visible near hubs: residuals 2.0 px front, 1.6 px rear. Partly covered far front: 16.4 px. Far rear hub is hidden and excluded.',
 'At matched wheelbase the actual tyres project to 223 px / 189 px in height; artwork tyres measure 295 px / 245 px (near front/rear).',
 f"Frozen vertical FOV {math.degrees(q[5]):.3f}°, chassis-relative yaw {math.degrees(q[0]):.2f}°, pitch {math.degrees(q[1]):.2f}°. Single-view local fit uncertainty: FOV ~{math.degrees(std[5]):.1f}°, yaw ~{math.degrees(std[0]):.1f}°.",
 'All distances are in the original artwork. Dotted far tyre envelopes include portions behind bodywork. Roof, glass, arches and bonnet were excluded from the fit.'
]:
 dr.text((16,y),line,font=font(17),fill=FG);y+=32
sheet.save(D/'calibration.jpg',quality=94,subsampling=0)
print(json.dumps(data,indent=2))
