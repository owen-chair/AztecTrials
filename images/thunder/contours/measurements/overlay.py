"""Plot actual truck edge walks on locked Unity captures and compare with artwork traces.

py -3.13 overlay.py --label baseline --photo ../before/target.jpg --clay ../before/clay-target.jpg --paths ../cab/baseline-cab-lines.json ../front/baseline-paths.json fascia-baseline.json
All distances are in original artwork pixels. No local alignment, scale correction,
surface-image edge detection or adjustment of the camera or paths is used.
"""
import os,json,argparse,textwrap,math
from pathlib import Path
import numpy as np
from scipy.spatial import cKDTree
from PIL import Image,ImageDraw,ImageFont
D=Path(__file__).resolve().parent
CAM=json.loads((D/'camera.json').read_text())
TRACES=json.loads((D/'reference-lines.json').read_text())['paths']
REF=Path(os.environ.get('THUNDER_CONCEPT',D.parents[1]/'codex-clipboard-9e3c795f-9089-4c5e-8b0a-cc3c6343242a.png'))
GROUPS={
 'cab': ((320,185,1000,418),['roof','header','glass_near','glass_far','cowl','side_glass']),
 'shoulders':((581,317,1218,467),['bonnet_ridge','bonnet_shoulder','bonnet_hem','bonnet_leading','wing_outer_break']),
 'fascia':((800,393,1230,671),['fascia_top','lamp','grille','bumper_top','bumper_lower']),
 'arches': ((53,360,970,654),['arch_front_outer','arch_front_inner','arch_rear_outer','arch_rear_inner']),
 'side': ((277,309,761,655),['belt','rocker'])}
# Stable ids, hues and ordering follow the hand-traced source file, shared by all variants.
COLORS=['#ffce55','#77e9fc','#ff8dac','#87e7a0','#c9adff','#ff9961','#a8d770','#fa9cdb']
SOURCE_COL='#ffcf60';MODEL_COL='#51e6ff';BASE_COL='#f385ab'
BG=(29,34,36);FG=(240,242,237);MUTED=(173,186,185)
FONT=Path('C:/Windows/Fonts')
def font(n,bold=False):return ImageFont.truetype(str(FONT/('segoeuib.ttf' if bold else 'segoeui.ttf')),n)
def project(points):
 eye=np.array(CAM['eye']); f=np.array(CAM['look'])-eye; f/=np.linalg.norm(f)
 r=np.cross([0,1,0],f);r/=np.linalg.norm(r);u=np.cross(f,r)
 p=np.array(points)-eye; ff=470/np.tan(np.deg2rad(CAM['fov'])/2);z=p@f
 return (np.stack([750+ff*(p@r)/z,470-ff*(p@u)/z],-1)-CAM['reference_offset_px'])/CAM['scale']
def strokes(p):return [] if not p else [np.array(p)] if np.array(p[0]).ndim==1 else [np.array(a) for a in p]
def uniform(points,step=2):
 delta=np.linalg.norm(np.diff(points,axis=0),axis=1)
 cumulative=np.r_[0,delta.cumsum()]
 if cumulative[-1]<=1e-6:return points[:1]
 t=np.linspace(0,cumulative[-1],max(2,math.ceil(cumulative[-1]/step)+1))
 return np.stack([np.interp(t,cumulative,points[:,i]) for i in range(points.shape[1])],axis=1)
def measure(ref,mod):
 a=np.vstack([uniform(p) for p in ref]);b=np.vstack([uniform(p) for p in mod])
 ab=cKDTree(b).query(a)[0];ba=cKDTree(a).query(b)[0];v=np.r_[ab,ba]
 return {'mean':float(np.mean(v)),'median':float(np.median(v)),'p90':float(np.percentile(v,90)),'ref_to_mesh':float(np.mean(ab)),'mesh_to_ref':float(np.mean(ba)),'symmetric_rms':float(np.sqrt(np.mean(v*v))),'mean_dx':float(b[:,0].mean()-a[:,0].mean()),'mean_dy':float(b[:,1].mean()-a[:,1].mean())}
def native(photo):
 im=Image.open(photo).convert('RGB')
 if im.size!=(1500,940):raise ValueError('Unexpected Unity capture size: '+str(im.size))
 s=CAM['scale'];dx,dy=CAM['reference_offset_px']
 return im.transform((1672,941),Image.Transform.AFFINE,(s,0,dx,0,s,dy),Image.Resampling.BICUBIC,fillcolor=BG)
def drawpts(dr,parts,box,scale,pad,col,w,dash=False):
 x,y=pad;x0,y0,*_=box
 for p in parts:
  p=(p-[x0,y0])*scale+[x,y];q=[tuple(a) for a in p]
  if dash:
   for s,e in zip(p,p[1:]):
    v=e-s;ln=np.linalg.norm(v)
    if ln<.001:continue
    for t in np.arange(0,ln,11):
     v0=tuple(s+v*t/ln);v1=tuple(s+v*min(ln,t+7)/ln);dr.line((v0,v1),fill=(25,28,29),width=w+2);dr.line((v0,v1),fill=col,width=w)
  else:
   dr.line(q,fill=(25,28,29),width=w+2,joint='curve');dr.line(q,fill=col,width=w,joint='curve')
def legend_ref(ref,mod,group,box,source,photo,clay,stats,out,name):
 large=850;scale=large/(box[2]-box[0]);h=round((box[3]-box[1])*scale)
 gap=16;top=90;labelh=39;footer=38;lineh=30
 width=large*2+gap*3;rows=math.ceil(len(group)/2)
 page=Image.new('RGB',(width,top+h+labelh+h+lineh*rows+60),BG);dr=ImageDraw.Draw(page)
 dr.text((gap,5),name.title().replace('_',' ')+'  /  '+out.name,font=font(29,True),fill=FG)
 dr.text((gap,51),'Approved artwork  ·  manually traced boundaries',font=font(20),fill=FG);dr.text((2*gap+large,51),'Unity  ·  projected production mesh edges',font=font(20),fill=FG)
 x1=2*gap+large;y2=top+h+labelh
 for im,x,y in [(source,gap,top),(photo,x1,top),(clay,gap,y2),(clay,x1,y2)]:
  page.paste(im.crop(box).resize((large,h),Image.Resampling.LANCZOS),(x,y))
 dr.text((gap,top+h+3),'Unity clay with reference trace and mesh overlay',font=font(18,True),fill=FG)
 dr.text((x1,top+h+3),'Unity clay  ·  unmarked geometry',font=font(18,True),fill=FG)
 for index,key in enumerate(group):
  if key not in mod:continue
  col=COLORS[index]
  drawpts(dr,ref[key],box,scale,(gap,top),col,2)
  drawpts(dr,mod[key],box,scale,(x1,top),col,2)
  drawpts(dr,ref[key],box,scale,(gap,y2),SOURCE_COL,2,True);drawpts(dr,mod[key],box,scale,(gap,y2),MODEL_COL,2)
  lx=gap if index%2==0 else x1;ly=y2+h+8+(index//2)*lineh
  dr.line((lx,ly+14,lx+28,ly+14),fill=col,width=5);st=stats[key]
  dr.text((lx+40,ly),f"{key.replace('_',' ')}    median {st['median']:.1f} px   ·   P90 {st['p90']:.1f} px",font=font(18),fill=FG)
 fy=y2+h+rows*lineh+13;dr.text((gap,fy),'Overlay colours: gold dashed = concept, cyan solid = mesh. Distances use original artwork pixels.',font=font(17),fill=MUTED)
 page.save(out/(name+'.jpg'),quality=92,subsampling=0,optimize=True)
def compact_overlay(source,photo,ref,mod,out):
 box=(43,190,1234,662);w=1180;s=w/(box[2]-box[0]);h=round((box[3]-box[1])*s)
 p=Image.new('RGB',(w+24,112+2*h+46),BG);d=ImageDraw.Draw(p)
 d.text((12,6),'Concept trace and projected vehicle contours',font=font(26,True),fill=FG)
 for index,(title,im,paths) in enumerate([('Approved reference: physical boundaries traced by hand',source,ref),('Locked Unity view: same features from the actual model',photo,mod)]):
  y=75+index*(h+39);d.text((12,y-30),title,font=font(18,True),fill=FG);p.paste(im.crop(box).resize((w,h),Image.Resampling.LANCZOS),(12,y))
  for i,(name,(_,keys)) in enumerate(GROUPS.items()):
   for k in keys:
    if k in paths:drawpts(d,paths[k],box,s,(12,y),COLORS[i],1)
 d.text((12,p.height-34),'Yellow cab   ·   Cyan bonnet/wing   ·   Pink fascia   ·   Green arches   ·   Violet belt/rocker',font=font(17),fill=MUTED)
 p.save(out/'whole.jpg',quality=94,subsampling=0)
def main():
 ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--label',required=True);ap.add_argument('--photo',type=Path,required=True);ap.add_argument('--clay',type=Path,required=True);ap.add_argument('--paths',type=Path,nargs='+',required=True);args=ap.parse_args()
 out=D/args.label;out.mkdir(exist_ok=True,parents=True)
 ref={k:strokes(v['points']) for k,v in TRACES.items()};mod={}
 for path in args.paths:
  loaded=json.loads(path.read_text())['paths']
  for k,v in loaded.items():
   if k in mod:raise ValueError('duplicate path '+k)
   if len(v):mod[k]=[project(part) for part in strokes(v)]
 missing=ref.keys()-mod.keys()
 if missing:print('Missing groups',sorted(missing))
 stats={k:measure(ref[k],mod[k]) for k in ref.keys()&mod.keys()};report={'coordinates':'original 1672x941 reference pixels, wheel-locked camera, no per-component alignment','measurement':'Both measured traces resampled every 2 source pixels. Nearest-point distances include unmatched ends. Mean/median/P90 use both directions; directional means reported separately.','features':stats}
 (out/'distances.json').write_text(json.dumps(report,indent=2))
 (out/'projected-model.json').write_text(json.dumps({k:[v.tolist() for v in g] for k,g in mod.items()},indent=2))
 source=Image.open(REF).convert('RGB');photo=native(args.photo);clay=native(args.clay)
 compact_overlay(source,photo,ref,mod,out)
 for name,(box,group) in GROUPS.items():legend_ref(ref,mod,group,box,source,photo,clay,stats,out,name)
 print('\n'.join([f"{k:21} {stats[k]['median']:.1f} / {stats[k]['p90']:.1f}" for k in ref if k in mod]))
if __name__=='__main__':main()
