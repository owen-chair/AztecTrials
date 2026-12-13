"""Weather the project's existing stepped stone seal into the exterior's moving limestone door."""
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, map_coordinates
from bake_lights import SceneLighting

root=Path(__file__).resolve().parents[2]
temple=root/'AztecTrials/Assets/Models/azec/temple'
size=768
y,x=np.mgrid[:size,:size].astype(float)
u=(x+.5)/size;v=(y+.5)/size
rand=np.random.default_rng(1358)
def noise(s):
    a=gaussian_filter(rand.normal(size=x.shape),s,mode="reflect")
    return a/max(a.std(),1e-6)
grain,pits,flakes,cloud,veils=[noise(n) for n in (.6,2.1,6.1,29,76)]
seal=np.array(Image.open(temple/'Sandy Galleries/Ram sandstone and seal.png').convert('L'),float)
seal=seal[:,seal.shape[1]//2:]
edge=gaussian_filter(seal,41)-gaussian_filter(seal,1.7)
# The original carved outline contains a little stippling. Erode the weakest cuts into the face.
ax=(.5+(u-.5)/.64)*(seal.shape[1]-1);ay=(.5+(v-.48)/.64)*(seal.shape[0]-1)
motif=map_coordinates(edge,[ay,ax],order=1,mode='constant',cval=0)
motif=np.clip((motif-7)/29,0,1)*np.clip(.85+.12*cloud+.12*pits,.28,1)
edgeDist=np.minimum.reduce([u,.995-u,v,.995-v])
patina=np.clip(.4*cloud+.36*veils+.17*pits+.55*(v-.4),0,1.8)
profile=-.82*motif
# Paired shallow chisel lines bound the panel. Leave broad areas of unworked rock.
for t,depth in ((.073,.29),(.091,.12)):
    profile-=depth*np.exp(-((edgeDist-t+.0006*pits)/.0029)**2)*np.clip(.81+.24*flakes,.16,1)
for bx,by,slope,reach in ((.06,.10,.31,.25),(.83,.87,-.22,.22),(.96,.54,-.58,.19),(.43,.04,-.33,.18)):
    t=(v-by)*(1 if by<.7 else -1)
    line=abs(u-bx-slope*t-.0038*cloud-.0011*flakes)
    profile-=.28*np.exp(-(line/.0016)**2)*np.clip(t/.018,0,1)*np.clip((reach-t)/.05,0,1)
rock=np.array(Image.open(temple.parent/'Canyon Escarpments/Weathered limestone.png').convert('L').resize((size,size),Image.Resampling.LANCZOS),float)
texture=(rock-gaussian_filter(rock,18));texture/=max(texture.std(),.01)
highlight=SceneLighting().direction(np.array([15.1,38.6,0]))
gy,gx=np.gradient(gaussian_filter(profile,.80))
sidelight=(gx*highlight[2]-gy*highlight[1])*185
luma=(5.4*texture+3.2*grain+3.5*pits+3.9*flakes+3.2*cloud+sidelight+46*profile)
rgb=np.array([172.,140.,118.])+luma[...,None]-patina[...,None]*[16,13,11]
im=Image.fromarray(np.uint8(np.clip(rgb,0,255)))
target=temple/'Weathered exterior/Temple door seal.jpg'
staged=target.with_suffix('.tmp');im.save(staged,format='JPEG',quality=93,subsampling=0);staged.replace(target)
