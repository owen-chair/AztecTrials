"""Make the camp's 1024 px opaque detail sheet. Coordinates below are top-left pixels."""
import math
import random
import sys
from pathlib import Path

SIZE = 1024
CELLS = {
    'cloth':(0,0,256,256),'metal':(256,0,512,256),'rubber':(512,0,640,128),'wood':(640,0,896,128),
    'tape':(896,0,1024,128),'plain':(512,128,640,256),'tread':(640,128,896,256),'web':(896,128,1024,256),
    'receiver':(0,256,384,400),'amp':(384,256,768,400),'grille':(768,256,1024,400),
    'kbd':(0,400,448,592),'freq':(448,400,704,496),'gauge':(704,400,896,524),
    'louvres':(896,400,1024,552),'dial':(448,496,544,592),'keys':(544,496,704,592),
    'fan':(704,524,864,684),'badge':(864,552,1024,622),'phase':(864,622,1024,692),
    'ground':(0,592,416,752),'door':(0,752,384,894),'case':(416,592,704,688),
    'fragile':(416,688,704,784),'batt':(704,692,1024,792),'can':(384,794,656,928),
    'rim':(656,792,1024,928),'band':(0,896,384,1024)
}

def font(size, bold=False, mono=False):
    from PIL import ImageFont
    paths = (['consolab.ttf','DejaVuSansMono-Bold.ttf'] if mono and bold else
             ['consola.ttf','DejaVuSansMono.ttf'] if mono else
             ['arialbd.ttf','DejaVuSans-Bold.ttf'] if bold else ['bahnschrift.ttf','DejaVuSans.ttf'])
    for name in paths:
        try: return ImageFont.truetype(name,size)
        except OSError: pass
    return ImageFont.load_default(size=size)

def build(path):
    from PIL import Image, ImageDraw, ImageStat
    im=Image.new('RGB',(SIZE,SIZE),(197,194,180))
    rng=random.Random(107); paper='#d3cbb1'; lite='#e7dfbf'; muted='#a5ada0'; orange='#d99a5d'
    for key in ('cloth','metal','rubber','wood','tape','plain','web','tread','ground'):
        a,b,c,d=CELLS[key];w,h=c-a,d-b
        tex=Image.new('RGB',(w,h)); pixels=[]
        coarse=Image.new('L',(9,9));coarse.putdata([rng.randint(52,198) for _ in range(81)])
        soft=coarse.resize((w,h),Image.Resampling.BICUBIC).load()
        for y in range(h):
            for x in range(w):
                value={'cloth':226,'metal':237,'rubber':232,'wood':221,'tape':216,'plain':255,'tread':210,'web':215,'ground':211}[key]
                noise=rng.uniform(-4,4)+(soft[x,y]-126)*.08 if key!='plain' else 0
                if key in ('cloth','ground'):
                    noise+=4.5*math.sin(x*2.06)+4.3*math.sin(y*1.7)+2.6*math.sin((x+y)*.51)+(soft[x,y]-126)*(.17 if key=='cloth' else .36)
                    # Shallow, irregular bias wrinkles attenuate into the surrounding canvas.
                    for yy,slant,start in ((.15,.26,.13),(.69,-.43,.68),(.87,.18,.32)):
                        t=(x/w-start);line=(y/h-yy-slant*t-.038*math.sin(t*5))*h
                        amp=math.exp(-t*t*9)
                        noise+=amp*(10*math.exp(-((line-2.5)/2.8)**2)-17*math.exp(-(line/3.2)**2))
                    seam=min(x,w-1-x)
                    if seam in (3,8):noise-=17
                    if seam in (5,10) and (y//5)%2:noise+=12
                if key=='wood':
                    grain=y*.29+math.sin(x*.021)*1.3+math.sin(y*.14)*.95
                    noise+=8*math.sin(grain)+9*max(0,math.sin(grain*2))**8+3.5*math.sin(x*.15+y*1.3)
                if key in ('tape','web'):noise+=6*math.sin((x//3+y//2)*1.4)+5*(y%6==0)
                if key=='tread':noise+=13 if (x+y*2)%33<6 or (x-y*2)%33<6 else -2
                v=max(0,min(255,int(value+noise)));pixels.append((v,v,v))
        tex.putdata(pixels)
        if key=='cloth':
            # Sample an unprinted panel of the world's original canvas for its worn cotton weave.
            source=Path(__file__).resolve().parents[2]/'AztecTrials/Assets/Models/azec/other/tent/0674c8ec-c162-4d6a-bcb1-bb59add31bd9.png'
            original=Image.open(source).convert('L');ow,oh=original.size
            patch=original.crop((int(.042*ow),int(.455*oh),int(.230*ow),int(.800*oh))).resize((w,h),Image.Resampling.LANCZOS)
            mid=ImageStat.Stat(patch).median[0];patch=patch.point(lambda v:max(178,min(248,219+1.35*(v-mid))))
            tex=Image.blend(tex,Image.merge('RGB',(patch,patch,patch)),.66)
        im.paste(tex,(a,b))
    def tile(key,base):
        a,b,c,d=CELLS[key];obj=Image.new('RGB',(c-a,d-b),base);return obj,ImageDraw.Draw(obj)
    def put(key,obj):im.paste(obj,CELLS[key][:2])
    def txt(p,pos,s,size,color=lite,bold=False,mono=False):p.text(pos,s,fill=color,font=font(size,bold,mono),anchor='lt')
    for key,title,sub in [('receiver','FIELD RECEIVER','R7   /   SHORTWAVE'),('amp','SIGNAL AMPLIFIER','MOD. 04    /    HF')]:
        obj,p=tile(key,'#485047');p.rounded_rectangle((3,3,380,140),7,outline='#778071',width=2)
        start=66 if key=='receiver' else 16
        p.rectangle((start,10,start+42,25),fill='#29332d')
        txt(p,(start+4,13),'RX-07' if key=='receiver' else 'PA-04',10,paper,True,True)
        txt(p,(start+48,10),title,14,lite,True)
        p.line((start,30,367,30),fill='#888e7e');txt(p,(242,14),sub,7,muted,False,True)
        if key=='receiver':
            for j,s in enumerate(('HF','RF','SQ','PTT')):
                x=252+j*24;p.ellipse((x,113,x+5,118),fill='#91a775' if j==1 else '#28352c');txt(p,(x-1,121),s,7,muted,True,True)
            for x in (62,308):
                p.arc((x-24,48,x+24,97),208,334,fill='#a9af99',width=2)
        else:
            for j,s in enumerate(('GAIN','BIAS','OUTPUT','TUNE')):
                x=(65,118,255,318)[j];txt(p,(x-11,126),s,8,paper,True,True)
                p.arc((x-20,76,x+20,115),210,335,fill='#a6ae98',width=2)
            for j in range(5):
                p.rectangle((248+j*15,48,255+j*15,52),fill='#99a773' if j<3 else '#26392e')
            txt(p,(248,58),'LEVEL  /  dB',8,muted,False,True)
        for x in (10,374):
            for y in (11,131):
                p.ellipse((x-3,y-3,x+3,y+3),fill='#252c28',outline='#929b8a');p.line((x-1,y+1,x+1,y-1),fill='#858e7d')
        put(key,obj)
    obj,p=tile('grille','#373e37')
    for y in range(5,145,9):
        for x in range(4+(y//9%2)*5,255,11):
            p.ellipse((x,y,x+6,y+5),fill='#131c19');p.line((x+1,y+6,x+5,y+6),fill='#61665b')
    put('grille',obj)
    obj,p=tile('kbd','#3b403c')
    rows=['1 2 3 4 5 6 7 8 9 0 - +','Q W E R T Y U I O P [ ]','A S D F G H J K L : "','Z X C V B N M < > ?']
    for k,row in enumerate(rows):
        for j,label in enumerate(row.split()):
            x=12+(k%3)*6+j*34;y=12+k*32
            p.rounded_rectangle((x,y,x+29,y+25),3,fill='#242a27',outline='#657064');txt(p,(x+4,y+4),label,11,paper,False,True)
    for x,w,title in [(15,44,'CTRL'),(66,42,'ALT'),(116,166,''),(290,50,'FN'),(349,58,'ENTER')]:
        p.rounded_rectangle((x,143,x+w,174),4,fill='#282e2a',outline='#6b7266');txt(p,(x+4,150),title,10,paper,False,True)
    put('kbd',obj)
    obj,p=tile('freq','#acbda1');p.rectangle((4,4,252,91),outline='#73876e',width=3)
    txt(p,(15,9),'HF  /  NET  02',14,'#3a503f',True,True);txt(p,(15,31),'30.500',47,'#293d32',True,True);txt(p,(190,61),'MHz',18,'#293d32',True)
    put('freq',obj)
    obj,p=tile('gauge','#cbc8ac');p.arc((12,22,179,202),211,330,fill='#313d34',width=2)
    for i in range(15):
        a=math.radians(-149+i*7.5);R=81
        p.line((95+R*math.cos(a),111+R*math.sin(a),95+(R-8)*math.cos(a),111+(R-8)*math.sin(a)),fill='#38453d',width=2)
    p.line((96,109,119,37),fill='#994b30',width=3);txt(p,(18,82),'S / RF',15,'#354138',True,True);put('gauge',obj)
    obj,p=tile('louvres','#51564d')
    for y in range(10,151,14):
        p.rounded_rectangle((8,y,119,y+6),3,fill='#202925');p.line((10,y+7,116,y+7),fill='#8b8e7c',width=2)
    put('louvres',obj)
    obj,p=tile('dial','#414c44')
    for i in range(13):
        a=math.radians(130+23*i);p.line((48+37*math.cos(a),48+37*math.sin(a),48+44*math.cos(a),48+44*math.sin(a)),fill=paper,width=2)
    put('dial',obj)
    obj,p=tile('keys','#4a5047')
    for i,key in enumerate('123456789*0#'):
        x=4+i%4*39;y=3+i//4*30;p.rounded_rectangle((x,y,x+31,y+22),3,fill='#313b33',outline='#727966');txt(p,(x+11,y+4),key,13,muted,True,True)
    put('keys',obj)
    obj,p=tile('fan','#39413c')
    for rad in (72,66,60,54):
        p.ellipse((80-rad,80-rad,80+rad,80+rad),outline='#7b8174' if rad==72 else '#141d1a',width=3)
    for i in range(8):
        a=i*math.pi/4;p.line((80,80,80+66*math.cos(a),80+66*math.sin(a)),fill='#596358',width=3)
    put('fan',obj)
    for key,base,lines in [
        ('door','#444f48',[('FIELD STATION',39,True),('CAMPAMENTO   /   A.T.  04',18,False)]),
        ('case','#566158',[('SURVEY STORES',28,True),('CAMP 04   /   EQUIPMENT',12,False)]),
        ('fragile','#62665b',[('FIELD INSTRUMENTS',22,True),('HANDLE WITH CARE   •   UP ↑',13,False)]),
        ('batt','#39433e',[('24 V    FIELD POWER',24,True),('ISOLATE BEFORE SERVICE',13,False)]),
        ('can','#686e58',[('AGUA',42,True),('20 L   /   FIELD SUPPLY',17,False)]),
        ('rim','#444d44',[('SIGNALS   /   OPERATIONS',22,True),('AZTEC  GEOGRAPHIC  SURVEY',14,False)]),
        ('band','#485548',[('SURVEY DEPOT',30,True),('GROUND SECTION   /   04',16,False)]),
        ('badge','#464e49',[('RX • 07',22,True),('COMMS',10,False)]),
        ('phase','#725339',[('CAUTION',17,True),('24 V DC',14,False)])]:
        obj,p=tile(key,base);w,h=obj.size
        p.rectangle((4,4,w-5,h-5),outline='#999f86',width=2); y=round(h*.15)
        for line,size,bo in lines:
            txt(p,(round(w*.055),y),line,size,lite if key!='field' else '#35453b',bo,not bo);y+=size+round(h*.06)
        put(key,obj)
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True);im.save(path,optimize=True)

if __name__=='__main__':build(sys.argv[1])
