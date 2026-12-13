"""Bake the five repeating stone finishes into one opaque, padded 2K atlas."""
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
from scipy.spatial import cKDTree

ROOT = Path(__file__).resolve().parents[2]
TEMPLE = ROOT / "AztecTrials/Assets/Models/azec/temple"
OUTPUT = TEMPLE / "Weathered exterior"
N = 992
PAD = 16
Y, X = np.mgrid[:N, :N]
rng = np.random.default_rng(123912)


def noise(radius):
    v = gaussian_filter(rng.normal(size=(N, N)), radius, mode="wrap")
    return v / max(v.std(), 0.00001)


def smooth(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def photographic_grain():
    image = Image.open(TEMPLE.parent / "Canyon Escarpments/Weathered limestone.png").convert("L")
    v = np.asarray(image.resize((N, N), Image.Resampling.LANCZOS), dtype=float)
    detail = v - gaussian_filter(v, 15, mode="wrap")
    return detail / max(1, detail.std())


fine, grit, pits, vein, cloud, tide = [noise(r) for r in (0.48, 1.6, 4.1, 13, 38, 91)]
grain = photographic_grain()
warp_x = X + 2.7 * vein + 0.95 * pits + 0.42 * fine
warp_y = Y + 2.0 * cloud + 1.2 * pits + 0.52 * fine


def mineral(rgb, strength=1):
    variation = (4.6 * fine + 3.5 * grit + 4 * pits + 3.3 * vein + 4.6 * grain) * strength
    rgb = rgb + variation[..., None]
    lime = smooth(0.25, 1.75, 0.57 * vein + 0.52 * cloud + 0.24 * grit)
    flecks = smooth(0.72, 1.35, 0.44 * pits + 0.34 * tide + 0.29 * fine)
    return rgb + lime[..., None] * [12, 12, 12] - flecks[..., None] * [11, 10, 8]


def courses(count, blocks, paving=False):
    heights = rng.uniform(0.84, 1.16, count)
    rows = np.r_[0, np.cumsum(heights / heights.sum() * N)]
    yy = warp_y % N
    rgb = np.empty((N, N, 3))
    gap = np.zeros_like(X, dtype=float)
    top_dist = gap.copy()
    crack = gap.copy()
    for row in range(count):
        selected = (yy >= rows[row]) & (yy < rows[row + 1])
        lengths = rng.uniform(0.67, 1.36, blocks + row % 2)
        edges = np.r_[0, np.cumsum(lengths * N / lengths.sum())]
        xx = (warp_x + (row % 2) * N / blocks * 0.46 + row * 14) % N
        index = np.clip(np.searchsorted(edges, xx, side="right") - 1, 0, len(lengths) - 1)
        left, right = xx - edges[index], edges[index + 1] - xx
        top, bottom = yy - rows[row], rows[row + 1] - yy
        dx, dy = np.minimum(left, right), np.minimum(top, bottom)
        # Uneven spalls take a bite out of the occasional corner.
        chip = np.minimum(dx + dy - np.maximum(0, 6 + 3.7 * vein + 1.6 * pits), np.minimum(dx, dy))
        gap[selected] = chip[selected]
        top_dist[selected] = np.minimum(top, left + 1.8)[selected]
        palette = np.array([177., 145., 121.]) if not paving else np.array([174., 144., 120.])
        shifts = rng.normal(0, 9, (len(lengths), 1)) + rng.normal(0, 2.0, (len(lengths), 3))
        rgb[selected] = (palette + shifts[index] + (cloud * 4.3 + tide * 2.7)[..., None])[selected]
        # Hairline cracks die within individual stones.
        for j in range(len(lengths)):
            if rng.random() > (0.45 if paving else 0.23):
                continue
            x0 = edges[j] + rng.uniform(.2, .83) * lengths[j] * N / lengths.sum()
            trace = abs(xx - x0 - top * rng.uniform(-.48, .48) - 2.3 * vein - 0.8 * pits)
            fade = 1 - smooth(.36, .93, top / (rows[row + 1] - rows[row]))
            crack = np.maximum(crack, (1 - smooth(.28, 1.65, trace)) * fade * selected * (index == j))
    mortar = mineral(np.broadcast_to([91., 71., 58.], rgb.shape), 0.75)
    lip = 11 * np.exp(-((top_dist - 3.8) / 2.1) ** 2) - 8 * np.exp(-((gap - 1.6) / 1.3) ** 2)
    face = mineral(rgb) + lip[..., None] - crack[..., None] * [38, 35, 30]
    mask = smooth(0.9, 4.1 if not paving else 3, gap)
    return mortar * (1 - mask[..., None]) + face * mask[..., None]


def ashlar():
    from bonds import STONES, SIZE
    # Pixel rows go downward in the file while Unity texture V goes upward.
    u=(X+.5+.72*vein+.34*pits)*SIZE[0]/N
    v=(N-.5-Y+.56*cloud+.29*pits)*SIZE[1]/N
    joint=mineral(np.broadcast_to([91.,69.,55.],(N,N,3)),.89)
    for block in STONES:
        for offset in (-SIZE[0],0.,SIZE[0]):
            outline=block.outline+[offset,0]
            low=(outline.min(axis=0)-.07)/SIZE;high=(outline.max(axis=0)+.07)/SIZE
            left=max(0,int(low[0]*N));right=min(N,int(high[0]*N)+1)
            top=max(0,int((1-high[1])*N));bottom=min(N,int((1-low[1])*N)+1)
            if right<=left or bottom<=top:continue
            sl=np.s_[top:bottom,left:right]; uv=np.stack([u[sl],v[sl]],axis=-1)
            edges=np.roll(outline,-1,axis=0)-outline
            normals=np.c_[-edges[:,1],edges[:,0]]/np.linalg.norm(edges,axis=1)[:,None]
            dist=np.stack([((uv-a)*n).sum(axis=2) for a,n in zip(outline,normals)])
            s=np.min(dist,axis=0)
            bevel=float(np.median(np.linalg.norm(block.table-block.outline,axis=1))*.68)
            shoulder=smooth(0,bevel,s)
            # Retain soft baked contact at distance; the relief mesh supplies the directional lighting close up.
            edge=-18.*(1-shoulder)+3.5*np.exp(-((s-.080)/.046)**2)
            patina=smooth(.37,1.45,.63*cloud[sl]-.24*vein[sl]+.34*pits[sl]+(1-shoulder)*.32)
            grain_here=4.0*fine[sl]+2.6*grit[sl]+3.3*pits[sl]+3.1*vein[sl]+6.8*grain[sl]
            # The iron-rich and cooler beds follow the quarry grain through each split block.
            centre=block.outline.mean(axis=0)
            clay=4.4*np.sin(.74*centre[0]+1.45*centre[1])+2.2*np.cos(1.31*centre[0]-.7*centre[1])
            mineral_band=3.8*cloud[sl]+2.4*tide[sl]
            face=(np.array([179.,147.,123.])+block.tint+(grain_here+edge)[...,None]
                  +(clay+mineral_band)[...,None]*[.90,.12,-.60]-patina[...,None]*[15,12,10])
            mask=smooth(-.002,.016,s)[...,None]
            joint[sl]=joint[sl]*(1-mask)+face*mask
    return joint


def rubble():
    # The stones behind the cut veneer are fieldstone in lime mortar. Vary the bed height,
    # stone size and spacing; many of the contacts are completely filled with weathered lime.
    rows=10
    beds=rng.uniform(.62,1.42,rows)
    ys=np.r_[0,np.cumsum(beds)/sum(beds)]
    sites=[]
    for y0,y1 in zip(ys,ys[1:]):
        lengths=rng.uniform(.51,1.62,rng.integers(7,11))
        xs=np.r_[0,np.cumsum(lengths)/sum(lengths)]+rng.uniform(-.08,.08)
        sites.extend([((a+b)*.5,rng.uniform(.29,.76)*(y1-y0)+y0) for a,b in zip(xs,xs[1:])])
    sites=np.asarray(sites)%1
    tree=cKDTree(sites,boxsize=1)
    xy=np.stack(((X+3.8*vein+3.2*pits+.72*grit)/N,(Y+2.8*cloud+3.1*pits+1.0*grit)/N),axis=-1)%1
    distances,indices=tree.query(xy,k=2)
    separation=(distances[...,1]-distances[...,0])*N
    source=Image.open(TEMPLE.parent/"Canyon Escarpments/Weathered limestone.png").convert("L")
    photo=np.asarray(source.resize((N,N),Image.Resampling.LANCZOS),dtype=float)
    rock=photo-gaussian_filter(photo,37,mode="wrap")
    variation=rng.uniform(-18,17,len(sites))[indices[...,0]]
    cavity=smooth(.20,1.40,.65*cloud+.38*vein+.25*grit)
    joint=(1-smooth(.6,4.6+.9*pits,separation))*(.42+.58*cavity)
    rgb=mineral(np.array([149.,121.,101.])+(variation+rock*.60+3.1*cloud)[...,None],.86)
    mortar=np.array([96.,78.,66.])+(rock*.46+3*grit+3*vein)[...,None]
    return rgb*(1-joint[...,None])+mortar*joint[...,None]


def stair_face():
    # Each step has a narrow rounded nose, a rough dressed riser and a damp lower arris.
    # In the atlas the top of the image corresponds to the upper edge of the step.
    h=224
    u=(X[:h]+.85*vein[:h]+.38*pits[:h]) / N
    v=(Y[:h]+1.05*vein[:h]+.47*fine[:h])/h
    seams=np.ones_like(u)
    for k in (0,.31,.675,1.):seams=np.minimum(seams,np.abs(u-k))
    joint=(1-smooth(.001,.005,seams))*(.61+.18*cloud[:h])
    nose=1-smooth(.13,.36,v)
    foot=smooth(.68,.99,v)
    gritfield=(4.2*fine[:h]+3.2*grit[:h]+5.6*grain[:h]+3.1*cloud[:h])
    block=np.select((u<.31,u<.675),(-2.,3.7),0.)+2.0*np.sin(u*13)
    rgb=(np.array([188.,154.,129.])+(gritfield+block)[...,None]
         +nose[...,None]*[54,51,45]-foot[...,None]*[27,22,18]-joint[...,None]*[34,29,24])
    return rgb


def frieze():
    original = Image.open(TEMPLE/"longtempletrimtexture.png").convert("RGB")
    original = np.array(original.resize((N,N), Image.Resampling.LANCZOS), dtype=float)
    lum = original @ [.29,.57,.14]
    # Preserve the original fret, including the deep undercut beneath it.
    v = 133 + (lum - np.median(lum)) * 1.18
    rgb = np.stack((v+42, v+12, v-11), axis=-1)
    # The same five panel breaks are cut in the close cornice geometry.
    seam=np.minimum((X/N*5)%1,1-(X/N*5)%1)*N/5
    edge=(1-smooth(.1,2.7,seam))*34+(1-smooth(1.0,5.9,seam))*8
    return mineral(rgb, .67)-edge[...,None]


def fragment_grain():
    # Split limestone on a single broken block has mineral veins, bedding and pores,
    # but no mortar joints. Retain the aspect of the rock grain at its real texel density.
    source=Image.open(TEMPLE.parent/"Canyon Escarpments/Weathered limestone.png").convert("L")
    photo=np.asarray(source.resize((N,N),Image.Resampling.LANCZOS),dtype=float)
    photo=photo-gaussian_filter(photo,43,mode="wrap")
    rgb=mineral(np.array([170.,141.,119.])+(.76*photo+4.5*cloud+2.4*vein)[...,None],.90)
    # Two overlapping cuts from the tile carry the bedding through the short repeat.
    h=352
    first=rgb[210:210+h]
    other=rgb[210+h:210+2*h]
    blend=smooth(0.,1.,np.arange(h)/h)[:,None,None]
    return other*(1-blend)+first*blend


def bake():
    OUTPUT.mkdir(exist_ok=True)
    atlas = Image.new("RGB", (2048,2048))
    wall,paving,trim=ashlar(),courses(4,4,True),frieze()
    paving=np.asarray(Image.fromarray(np.uint8(np.clip(paving,0,255))).resize((N,736),Image.Resampling.LANCZOS))
    core=Image.fromarray(np.uint8(np.rint(np.clip(rubble(),0,255))))
    core=np.asarray(core.resize((N,608),Image.Resampling.LANCZOS))
    for x,y,tile in ((0,0,wall),(1024,0,paving),(1024,768,stair_face()),(0,1024,trim),
                     (1024,1024,core),(1024,1664,fragment_grain())):
        pixels = np.uint8(np.rint(np.clip(tile,0,255)))
        padded = np.pad(pixels, ((PAD,PAD),(PAD,PAD),(0,0)),mode="wrap")
        atlas.paste(Image.fromarray(padded),(x,y))
    target=OUTPUT/"Temple stone finishes.jpg"
    staged=target.with_suffix(".tmp")
    atlas.save(staged, format="JPEG", quality=95, subsampling=0)
    staged.replace(target)


if __name__=="__main__":
    bake()
