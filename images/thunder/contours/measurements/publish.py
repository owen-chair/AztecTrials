"""Publish matched, full-vehicle views and detailed projected-edge evidence.
Run after overlay.py was executed for baseline and the verified release. Use the
environment variable THUNDER_CONCEPT to point at the original approved PNG.
"""
import shutil,subprocess,hashlib
from overlay import *
from report import main as compare_report
from PIL import ImageOps
import sys
MASK=[(1163,774),(1278,656),(1282,654),(1649,654),(1655,661),(1656,866),(1607,915),(1169,915),(1163,910)]
def outlined(original):
 im=original.copy();ImageDraw.Draw(im).polygon(MASK,fill=BG);return im
def ref_main(im):
 # Affine parameters map each output pixel back to the unaltered source.
 w,h=CAM['width'],CAM['height'];s=CAM['scale'];dx,dy=CAM['reference_offset_px']
 mask=Image.new('RGB',im.size,BG);mask.paste(outlined(im).crop((0,5,1244,885)),(0,5))
 return mask.transform((w,h),Image.Transform.AFFINE,(1/s,0,-dx/s,0,1/s,-dy/s),Image.Resampling.BICUBIC,fillcolor=BG)
def ref_side(im):
 # Source wheel centers in the side inset, scaled together in both axes.
 m=Image.new('L',im.size,0);ImageDraw.Draw(m).polygon(MASK,fill=255);src=Image.new('RGB',im.size,BG);src.paste(im,(0,0),m)
 ppm=940/(2*2.05);x0=750+(-1.7237-.10)*ppm;x1=750+(1.6655-.10)*ppm;y=470+(1.35-.4876)*ppm
 s=(x1-x0)/(1545.5-1288);dx=x0-s*1288;dy=y-s*852.5
 return src.transform((1500,940),Image.Transform.AFFINE,(1/s,0,-dx/s,0,1/s,-dy/s),Image.Resampling.BICUBIC,fillcolor=BG)
def sheet(path,title,caption,images,foot,w=775):
 gap=14;h=round(940*w/1500);top=118;page=Image.new('RGB',(len(images)*w+(len(images)+1)*gap,top+h+55),BG);dr=ImageDraw.Draw(page)
 dr.text((gap,5),title,font=font(32,True),fill=FG);dr.text((gap,51),caption,font=font(18),fill=MUTED)
 for j,(label,im) in enumerate(images):
  x=gap+j*(gap+w);dr.text((x,top-34),label,font=font(20,True),fill=FG);page.paste(im.resize((w,h),Image.Resampling.LANCZOS),(x,top))
 dr.text((gap,top+h+11),foot,font=font(18),fill=MUTED);page.save(path,quality=93,subsampling=0)
def cross_overlay(out,shots,walk):
 box=(62,191,1225,668);w=1400;s=w/(box[2]-box[0]);h=round((box[3]-box[1])*s)
 im=native(shots/'clay-target.jpg').crop(box).resize((w,h),Image.Resampling.LANCZOS)
 pag=Image.new('RGB',(w+28,h+114),BG);dr=ImageDraw.Draw(pag)
 dr.text((14,5),'Approved and imported body contours in one projection',font=font(29,True),fill=FG)
 dr.text((14,49),'Gold dashed  ·  manually traced concept       Cyan solid  ·  actual connected mesh edges',font=font(19),fill=FG)
 x,y=14,83;pag.paste(im,(x,y));mod=json.loads(walk.read_text())['paths']
 for key,feature in TRACES.items():
  if key in mod:drawpts(dr,strokes(feature['points']),box,s,(x,y),SOURCE_COL,2,True)
 for key,feature in TRACES.items():
  if key in mod:drawpts(dr,[project(v) for v in strokes(mod[key])],box,s,(x,y),MODEL_COL,2)
 dr.text((14,y+h+3),'All features share the same wheel-calibrated camera. The rear opening and running board retain their production dimensions.',font=font(16),fill=MUTED)
 pag.save(out/'registered.jpg',quality=94,subsampling=0,optimize=True)
def main():
 ap=argparse.ArgumentParser();ap.add_argument('--before',type=Path,required=True);ap.add_argument('--after',type=Path,required=True);ap.add_argument('--label',required=True);ap.add_argument('--before-walk',required=True,type=Path);ap.add_argument('--after-walk',required=True,type=Path);ap.add_argument('--out',default=D/'publication',type=Path);ap.add_argument('--mesh',nargs='*',type=Path,default=[]);args=ap.parse_args();out=args.out
 out.mkdir(parents=True,exist_ok=True);qa=out/'measurements';qa.mkdir(exist_ok=True)
 for label,shots,walk in [('baseline',args.before,args.before_walk),(args.label,args.after,args.after_walk)]:
  subprocess.run([sys.executable,str(D/'overlay.py'),'--label',label,'--photo',str(shots/'target.jpg'),'--clay',str(shots/'clay-target.jpg'),'--paths',str(walk)],check=True)
 subprocess.run([sys.executable,str(D/'report.py'),args.label,'--actual',str(args.after/'target.jpg'),'--baseline',str(args.before/'target.jpg'),'--output',str(out)],check=True)
 ref=Image.open(REF).convert('RGB')
 for name,title,cap,view,foot in [('exterior','The approved pickup and the integrated truck','Wheel-registered camera. Each complete vehicle is shown at its captured proportions.','target','Native screen size 1500 × 940. Source image was uniformly scaled and cropped. The grey corner at lower right masks the alternate side view.'),
 ('side','True side elevation','Registered on the visible near wheel hub centres. The concept view is a uniform enlargement of the side inset.','side','Both Unity shots use the same orthographic camera, lighting and wheel pose.')]:
  sheet(out/(name+'.jpg'),title,cap,[('Approved artwork',ref_main(ref) if view=='target' else ref_side(ref)),('Unity before',Image.open(args.before/(view+'.jpg'))),('Unity release',Image.open(args.after/(view+'.jpg')))],foot)
 for view,title in [('clay-target','Neutral body geometry, matched three-quarter'),('clay-front','Neutral body geometry, true front'),('clay-side','Neutral body geometry, true side')]:
  sheet(out/(view+'.jpg'),title,'Identical Unity pose, studio lighting and temporary matte material.',[('Unity before',Image.open(args.before/(view+'.jpg'))),('Unity release',Image.open(args.after/(view+'.jpg')))],'Shadows and flat finishes are shown directly from the isolated Unity editor.',w=810)
 cross_overlay(out,args.after,args.after_walk)
 for name in ['cab','arches','fascia','shoulders','side']:
  shutil.copy2(D/args.label/(name+'.jpg'),out/('contours-'+name+'.jpg'))
 for name in ['calibration.jpg','camera.json','camera-confidence.json','reference-lines.json','overlay.py','report.py','calibrate.py','trace_reference.py','publish.py','camera_study.py','USAGE.md']:
  shutil.copy2(D/name,(out if name=='calibration.jpg' else qa)/name)
 for label,walk in [('before',args.before_walk),('after',args.after_walk)]:
  shutil.copy2(walk,qa/(label+'-mesh-edges.json'))
  p=walk.with_suffix('.audit.json')
  if p.exists():shutil.copy2(p,qa/(label+'-mesh-audit.json'))
 shutil.copy2(D/'baseline/distances.json',qa/'before-distances.json');shutil.copy2(D/args.label/'distances.json',qa/'after-distances.json')
 def file_hash(path):
  h=hashlib.sha256()
  with path.open('rb') as f:
   for block in iter(lambda:f.read(1<<20),b''):h.update(block)
  return h.hexdigest()
 evidence={'reference':REF,'reference_trace':D/'reference-lines.json','locked_camera':D/'camera.json','baseline_mesh_walks':args.before_walk,'release_mesh_walks':args.after_walk}
 for prefix,folder in [('before',args.before),('release',args.after)]:
  for view in ('target','side','clay-target','clay-front','clay-side'): evidence[prefix+'_'+view]=folder/(view+'.jpg')
 for mesh in args.mesh:evidence['release_'+mesh.suffix[1:]]=mesh
 (qa/'evidence-sha256.json').write_text(json.dumps({k:{'name':v.name,'size_bytes':v.stat().st_size,'sha256':file_hash(v)} for k,v in evidence.items()},indent=2))
 print('Published',out)
if __name__=='__main__':main()
