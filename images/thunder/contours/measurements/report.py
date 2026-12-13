"""Create a three-way contour review after a verified iteration has rendered."""
import argparse,csv,shutil
from overlay import *
def read_report(label):
 d=D/label
 return (json.loads((d/'distances.json').read_text())['features'],{k:[np.array(s,float) for s in seg] for k,seg in json.loads((d/'projected-model.json').read_text()).items()})
def main():
 ap=argparse.ArgumentParser();ap.add_argument('label');ap.add_argument('--actual',required=True,type=Path);ap.add_argument('--baseline',default=D.parent/'before/target.jpg',type=Path);ap.add_argument('--output',type=Path);args=ap.parse_args()
 out=args.output or D/args.label
 bem,base3=read_report('baseline');nem,now3=read_report(args.label)
 ref={k:strokes(v['points']) for k,v in TRACES.items()};refim=Image.open(REF).convert('RGB');baseim=native(args.baseline);nowim=native(args.actual)
 csvrows=[];groups=[]
 for name,(box,keys) in GROUPS.items():
  use=[k for k in keys if k in bem and k in nem]
  base_med=np.median([bem[k]['median'] for k in use]);now_med=np.median([nem[k]['median'] for k in use])
  base_p90=np.median([bem[k]['p90'] for k in use]);now_p90=np.median([nem[k]['p90'] for k in use])
  groups.append([name,base_med,now_med,base_p90,now_p90,len(use)])
  for k in use:
   csvrows.append([name,k,bem[k]['median'],nem[k]['median'],bem[k]['p90'],nem[k]['p90'],TRACES[k]['confidence'],TRACES[k]['trace_uncertainty_px']])
 with (out/'errors.csv').open('w',newline='') as f:
  w=csv.writer(f);w.writerow(['group','physical feature','baseline median px','after median px','baseline p90 px','after p90 px','trace confidence','trace uncertainty px']);w.writerows(csvrows)
 rows=[];w=650;margin=15;gap=12;title=94
 for name,(box,keys) in GROUPS.items():
  s=w/(box[2]-box[0]);h=round((box[3]-box[1])*s);rows.append((name,box,keys,s,h))
 ws=3*w+2*margin+2*gap;hs=title+sum(h+63 for *_,h in rows)+92
 outim=Image.new('RGB',(ws,hs),BG);dr=ImageDraw.Draw(outim)
 dr.text((margin,5),'Physical contour changes at a locked wheel-based camera',font=font(34,True),fill=FG)
 for i,t in enumerate(['Approved concept  ·  hand traced','Previous imported truck  ·  real edges','Refined imported truck  ·  real edges']):
  dr.text((margin+i*(w+gap),57),t,font=font(21,True),fill=FG)
 y=title
 for i,(name,box,keys,s,h) in enumerate(rows):
  base,now=groups[i][1:3]
  dr.text((margin,y),f"{name.title()}    /    typical feature deviation {base:.1f} → {now:.1f} source pixels",font=font(20,True),fill=FG);y+=35
  for j,(image,paths) in enumerate([(refim,ref),(baseim,base3),(nowim,now3)]):
   x=margin+j*(w+gap);outim.paste(image.crop(box).resize((w,h),Image.Resampling.LANCZOS),(x,y))
   for idx,k in enumerate(keys):
    if k in paths:drawpts(dr,paths[k],box,s,(x,y),COLORS[idx],2)
  y+=h+28
 dr.text((margin,y),'Groups summarize the median of their constituent feature medians. Each feature uses symmetric 2 px arc-length samples; errors in approved artwork pixels.',font=font(19),fill=FG)
 dr.text((margin,y+36),'No local fit, camera adjustment or non-uniform scaling. The concept’s larger tyre-to-wheelbase ratio and uncertain far-side wheel positions are documented in the calibration.',font=font(18),fill=MUTED)
 outim.save(out/'comparison.jpg',quality=92,subsampling=0,optimize=True)
 (out/'group-summary.json').write_text(json.dumps(dict(groups=[dict(group=n,baseline_typical_feature_median=b,after_typical_feature_median=a,baseline_typical_feature_p90=bp,after_typical_feature_p90=ap,features=c) for n,b,a,bp,ap,c in groups]),indent=2))
if __name__=='__main__':main()
