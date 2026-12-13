"""Build the far grove, low thicket and four leaf sprays as one mobile cutout atlas."""
from pathlib import Path
import math
import random

import numpy as np
from PIL import Image, ImageEnhance, ImageOps, ImageFilter

HERE = Path(__file__).resolve().parent
PROJECT = HERE.parents[1] / 'AztecTrials'
TREES = PROJECT / 'Assets/Models/azec/trees'
OUTPUT = PROJECT / 'Assets/Models/azec/lower terrain/Jungle River/Forest interior.png'
SIZE = 1024


def rgb_palette(image, tint):
    rgba = np.asarray(image.convert('RGBA')).astype(float) / 255
    lum = rgba[:, :, :3] @ [0.28, 0.59, 0.13]
    # Remove the hot yellow cast of the old card. The in-world vertex shader
    # supplies the low sun for each facet, with a little blue-green in deep shade.
    knots = [0, .13, .32, .53, .78, 1]
    stops = np.array(tint) / 255
    for i in range(3):
        pigment = np.interp(lum, knots, stops[:, i])
        rgba[:, :, i] = np.clip(pigment + .12 * (rgba[:, :, i] - lum), 0, 1)
    return Image.fromarray(np.uint8(rgba * 255 + .5), 'RGBA')


def wrapped_grove():
    source = Image.open(TREES / 'dense billboards/shit_test_A.png').convert('RGBA')
    source = source.crop((0, 0, source.width, int(source.height * .64)))
    source = source.resize((1264, 400), Image.Resampling.LANCZOS)
    # Overlap the two different edge crowns; no mirrored motif at the join.
    overlap = source.width - SIZE
    wrap = Image.new('RGBA', (SIZE, source.height))
    wrap.paste(source.crop((overlap, 0, source.width, source.height)))
    a = np.asarray(source.crop((0, 0, overlap, source.height))).astype(float) / 255
    b = np.asarray(wrap.crop((SIZE-overlap, 0, SIZE, source.height))).astype(float) / 255
    f = np.linspace(0, 1, overlap)[None, :, None]
    f = f*f*(3-2*f)
    alpha = b[:, :, 3:]*(1-f) + a[:, :, 3:]*f
    rgb = (b[:, :, :3]*b[:, :, 3:]*(1-f)+a[:, :, :3]*a[:, :, 3:]*f)/np.maximum(alpha, 1e-6)
    wrap.paste(Image.fromarray(np.uint8(np.dstack((rgb,alpha))*255+.5)), (SIZE-overlap,0))
    return rgb_palette(wrap, [(18,26,21),(36,48,30),(59,75,40),(85,94,50),(117,127,75),(153,152,92)])


def botanicals():
    art = Image.open(HERE/'understory-sprays.png').convert('RGBA')
    parts=[]
    for row in range(2):
        for col in range(2):
            box=(col*art.width//2,row*art.height//2,(col+1)*art.width//2,(row+1)*art.height//2)
            p=art.crop(box)
            bounds=p.getchannel('A').point(lambda x: 255 if x>70 else 0).getbbox()
            parts.append(rgb_palette(p.crop(bounds),[(16,24,16),(31,47,25),(56,77,35),(91,105,48),(137,141,77),(167,164,93)]))
    return parts


def brushline(sprays):
    rng=random.Random(61643)
    image=Image.new('RGBA',(SIZE,320))
    for layer in range(6):
        y0 = [52, 97, 144, 188, 225, 253][layer]
        x = -15
        while x < SIZE:
            index=rng.choices(range(4),weights=[5,4,4,3])[0]
            p=sprays[index]
            if rng.random()<.5:
                p=ImageOps.mirror(p)
            width=rng.randrange(112,222)
            p=p.resize((width,round(width*rng.uniform(.54,.86))),Image.Resampling.LANCZOS)
            p=p.rotate(rng.uniform(-27,27),Image.Resampling.BICUBIC,expand=True)
            alpha=p.getchannel('A')
            p=ImageEnhance.Brightness(p.convert('RGB')).enhance(rng.uniform(.77,1.09)*(1.02-.034*layer)).convert('RGBA')
            p.putalpha(alpha)
            y=round(y0+16*math.sin(x*2*math.pi/SIZE*3)+rng.uniform(-26,13))
            for xx in (x-SIZE,x,x+SIZE):
                image.alpha_composite(p,(xx-p.width//2,y))
            x+=rng.randrange(32,57)
    # Scallop the lower leaves to leave spaces among the stems at ground level.
    pixels=np.asarray(image).copy()
    yy,xx=np.mgrid[0:pixels.shape[0],0:SIZE]
    t=np.clip((yy-140)/180,0,1)
    shade=1-.53*t
    pixels[:,:,:3]=np.uint8(pixels[:,:,:3]*shade[:,:,None])
    scallop=29*np.sin(2*math.pi*xx/147)+18*np.cos(2*math.pi*xx/89)
    edge=np.clip((312+scallop-yy)/29,0,1)
    pixels[:,:,3]=np.uint8(pixels[:,:,3]*edge)
    return Image.fromarray(pixels)


def dilate_edge_rgb(image):
    # Supply leaf-coloured texels to filtered cutout edges without enlarging alpha.
    a=image.getchannel('A')
    rgba=np.array(image)
    valid=np.array(a)>30
    for _ in range(12):
        count=np.zeros(valid.shape,np.uint8)
        total=np.zeros(rgba[:,:,:3].shape,np.uint16)
        for dy,dx in ((-1,0),(1,0),(0,-1),(0,1)):
            v=np.roll(valid,(dy,dx),(0,1))
            rgb=np.roll(rgba[:,:,:3],(dy,dx),(0,1))
            count+=v
            total+=rgb*v[:,:,None]
        edge=~valid & (count>0)
        rgba[:,:,:3][edge]=total[edge]//count[edge,None]
        valid|=edge
    return Image.fromarray(rgba)

def main():
    sprays=botanicals()
    atlas=Image.new('RGBA',(SIZE,SIZE))
    grove=wrapped_grove().resize((SIZE,310),Image.Resampling.LANCZOS)
    # Guard texels keep unrelated strips apart in the mip chain.
    atlas.paste(grove,(0,4))
    atlas.paste(grove.crop((0,309,SIZE,310)).resize((SIZE,9)),(0,314))
    brush=brushline(sprays).resize((SIZE,174),Image.Resampling.LANCZOS)
    atlas.paste(brush,(0,324))
    atlas.paste(brush.crop((0,173,SIZE,174)).resize((SIZE,7)),(0,498))
    # The nearest plants use individual scanned blades, folded along the midrib.
    # Store the petiole at the left so all four fit in the gutter above the sprays.
    bank=Image.open(TREES/'riverbank/Bank Foliage.png').convert('RGBA')
    for i in range(4):
        leaf=bank.crop((i*512+10,10,(i+1)*512-10,438))
        leaf=leaf.transpose(Image.Transpose.ROTATE_270).resize((184,65),Image.Resampling.LANCZOS)
        atlas.paste(leaf,(260+i*192,510))
    for i,p in enumerate(sprays):
        p.thumbnail((183,211),Image.Resampling.LANCZOS)
        atlas.paste(p,(256+i*192+(192-p.width)//2,581+(211-p.height)//2))
    tree=Image.open(TREES/'tree1/Tree 1 Atlas.png').convert('RGBA')
    normals=Image.open(TREES/'tree1/Tree 1 Crown Normals.png').convert('RGB')
    # The three colour channels hold pigment lit from three azimuths. The single
    # in-game texture read reconstructs the light for each fixed tree's actual
    # world orientation. The camera never rotates these foliage layers.
    for variant, heading in enumerate((1,5)):
        layers=[]
        normal_layers=[]
        for mode in range(2):
            idx=heading+8*mode
            col,row=4+idx%4,idx//4
            layers.append(tree.crop((col*256,row*256,col*256+256,row*256+256)))
            normal_layers.append(normals.crop((col*64,row*64,col*64+64,row*64+64)).resize((256,256),Image.Resampling.BILINEAR))
        bounds=Image.alpha_composite(*layers).getchannel('A').point(lambda x:255 if x>60 else 0).getbbox()
        angle=heading*math.pi/4
        right=np.array([math.cos(angle),0,-math.sin(angle)])
        toward=np.array([math.sin(angle),0,math.cos(angle)])
        for layer,(part,normal) in enumerate(zip(layers,normal_layers)):
            p=part.crop(bounds).resize((248,216),Image.Resampling.LANCZOS)
            n=np.asarray(normal.crop(bounds).resize(p.size,Image.Resampling.BILINEAR)).astype(float)/127.5-1
            n/=np.maximum(np.linalg.norm(n,axis=2,keepdims=True),.001)
            base=np.asarray(p.convert('L')).astype(float)/255
            smooth=np.asarray(p.convert('L').filter(ImageFilter.GaussianBlur(5))).astype(float)/255
            base=np.clip(.25+1.12*base+.60*(base-smooth),.19,.83)
            channels=[]
            for az in (0,2*math.pi/3,4*math.pi/3):
                direct=.76*(math.cos(az)*toward+math.sin(az)*right)+np.array([0,.65,0])
                light=.42+.53*np.maximum(0,n@direct)+.14*(n[:,:,1]+1)*.5
                channels.append(np.clip(base*light,0,1))
            rgb=np.uint8(np.stack(channels,axis=2)*255+.5)
            part=Image.fromarray(rgb).convert('RGBA')
            part.putalpha(p.getchannel('A'))
            atlas.paste(part,((variant*2+layer)*256+4,804))
    dilate_edge_rgb(atlas).save(OUTPUT,optimize=True)


if __name__=='__main__':
    main()
