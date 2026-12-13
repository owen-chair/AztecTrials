"""Opaque textile atlas for the two ridge tents. Generate with Python and Pillow."""
import math
import random
import sys
from pathlib import Path

SIZE=1024
# Pixel boxes have padding around every artwork island for bilinear filtering and mipmaps.
REGIONS={'canvas':(0,0,704,640),'roll':(0,640,704,824),'doorroll':(0,824,704,1008),'hem':(704,0,1024,192),
         'web':(704,192,1024,320),'rope':(704,320,1024,400),'patch':(704,400,1024,640),
         'metal':(704,640,895,764),'coilend':(895,640,1024,764),'mark':(704,764,1024,968)}
def lettering(size,bold=False):
    from PIL import ImageFont
    for path in (('bahnschrift.ttf','arialbd.ttf','DejaVuSans-Bold.ttf') if bold else ('consola.ttf','DejaVuSansMono.ttf')):
        try:return ImageFont.truetype(path,size)
        except OSError:pass
    return ImageFont.load_default(size=size)

def build(destination):
    from PIL import Image, ImageDraw, ImageOps, ImageStat
    project=Path(__file__).resolve().parents[2]/'AztecTrials'
    albedo=Image.open(project/'Assets/Models/azec/other/tent/0674c8ec-c162-4d6a-bcb1-bb59add31bd9.png').convert('L')
    ow,oh=albedo.size
    cotton=albedo.crop((round(.047*ow),round(.469*oh),round(.220*ow),round(.795*oh)))
    rng=random.Random(31813)
    sheet=Image.new('RGB',(SIZE,SIZE),(208,206,196))
    def textile(key):
        a,b,c,d=REGIONS[key];w,h=c-a,d-b
        weave=ImageOps.mirror(cotton) if key in ('roll','doorroll') else cotton
        # Most weave is below a pixel at camp viewing distance. Repeat the swatch
        # at textile scale; a second low-frequency field survives the mip chain.
        small=weave.resize((max(12,w//4),max(12,h//4)),Image.Resampling.LANCZOS)
        weave=Image.new('L',(w,h))
        for yy in range(0,h,small.height):
            for xx in range(0,w,small.width):
                swatch=ImageOps.mirror(small) if (xx//small.width)%2 else small
                weave.paste(ImageOps.flip(swatch) if (yy//small.height)%2 else swatch,(xx,yy))
        med=ImageStat.Stat(weave).median[0];photo=weave.load()
        coarse=Image.new('L',(8,9));coarse.putdata([rng.randrange(65,183) for _ in range(72)]);cloud=coarse.resize((w,h),Image.Resampling.BICUBIC).load()
        tile=Image.new('RGB',(w,h));pix=[]
        for j in range(h):
            v=j/(h-1)
            for i in range(w):
                u=i/(w-1);grain=rng.uniform(-3.2,3.2)
                k=219+(photo[i,j]-med)*.53+(cloud[i,j]-125)*.115+grain
                k+=2.7*math.sin(i*2.11+.28*math.sin(j*.76))+2.4*math.sin(j*1.86)+1.7*math.cos((i-j)*1.60)
                if key=='canvas':
                    # Long, tapered diagonal tension lines and a little abrasion at the foot.
                    for cx,cy,slope,span in ((.01,.13,.67,.22),(.98,.13,-.54,.25),(.94,.95,.58,.19),(.05,.88,-.33,.26)):
                        x=u-cx;line=(v-cy-slope*x-.11*x*x)*h
                        if abs(line)<11:k+=math.exp(-x*x/span**2)*(6*math.exp(-((line-2.2)/2.5)**2)-10*math.exp(-(line/3.3)**2))
                    k-=8*max(0,(v-.82)/.18)
                if key in ('roll','doorroll'):
                    straps=(.15,.50,.85) if key=='doorroll' else (.18,.82)
                    di=min(abs(u-s) for s in straps)
                    # Stowing the flap compresses the roll at each keeper. Soft
                    # lengthwise folds narrow into those pinches at a shallow diagonal.
                    a=(1-v)*math.tau;wave=a*3.0+.78*math.cos(10*u)+2.2*math.exp(-(di/.085)**2)
                    k+=3.2*math.cos(wave)-9.0*math.exp(-((math.sin(wave)*2.5)**2))
                    k-=8*math.exp(-(di/.049)**2)
                    half=.016 if key=='doorroll' else .012
                    if di<half:
                        k*=.62+.033*math.cos(j*1.2+i*.64)
                        if abs(di-half*.80)<.0017:k+=26
                if key in ('web','rope'):
                    k+=9*math.sin(i*(.58 if key=='web' else .29)-j*(.14 if key=='web' else .61))+3*math.cos(i*1.52+j*.1)
                if key=='metal':k=219+grain*.8+(cloud[i,j]-125)*.03
                vv=max(130,min(250,round(k)));pix.append((vv,min(255,round(vv*.997)),round(vv*.979)))
        tile.putdata(pix)
        return tile
    for key in REGIONS:
        tile=textile(key)
        w,h=tile.size;ink=ImageDraw.Draw(tile)
        if key in ('hem','web'):
            for v in ((.15,.25,.76,.86) if key=='hem' else (.19,.80)):
                y=int(v*h);ink.line((0,y,w,y),fill=(160,153,130),width=2)
                for x in range(-5,w,12):
                    ink.line((x,y,x+6,y),fill=(228,222,192),width=2)
            if key=='hem': ink.line((0,h*.53,w,h*.53),fill=(191,186,166),width=2)
        if key=='coilend':
            points=[]
            for k in range(205):
                a=-.44+k*.056;r=.449-.00196*k
                points.append((w*(.5+r*math.cos(a)),h*(.5+r*math.sin(a))))
            ink.line([(x+1,y+1) for x,y in points],fill=(232,224,206),width=3)
            ink.line(points,fill=(143,136,119),width=2)
        if key=='mark':
            # Faded stencil ink printed directly on canvas, with a subtle sewn patch edge.
            draw=ImageDraw.Draw(tile);inkcol=(80,83,68)
            draw.rounded_rectangle((10,11,w-11,h-11),radius=16,outline=(174,167,144),width=2)
            draw.polygon([(27,97),(55,63),(83,97),(72,97),(55,77),(38,97)],fill=inkcol)
            draw.line((28,102,84,102),fill=inkcol,width=3)
            draw.text((94,57),'FIELD STATION',font=lettering(32,True),fill=inkcol)
            draw.text((95,103),'A Z T E C   /   0 4',font=lettering(15),fill=inkcol)
        sheet.paste(tile,REGIONS[key][:2])
    # Dilate the last artwork row into empty bottom padding.
    sheet.paste(sheet.crop((0,1002,704,1008)).resize((704,16)),(0,1008))
    sheet.paste(sheet.crop((704,962,1024,968)).resize((320,56)),(704,968))
    Path(destination).parent.mkdir(parents=True,exist_ok=True);sheet.save(destination,optimize=True)
if __name__=='__main__':build(sys.argv[1])
