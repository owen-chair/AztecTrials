"""Storage and canvas work for the signals camp and its supply apron."""
from camp_mesh import *
from equipment import part,rotation_frame,screw
def hardcase(pos,angle,w,h,d,tag):
    g=part('Stores','Gasketed case '+tag,rotation_frame(pos,angle))
    box(g,(0,h*.43,0),(w*.96,h*.82,d*.94),'case','metal',.044)
    box(g,(0,h*.827,0),(w*.99,.029,d*.99),'black','rubber',.015)
    box(g,(0,h*.907,0),(w,h*.161,d),'olive','metal',.035)
    for x in (-.41,-.22,.22,.41):
        box(g,(x*w,h*.982,0),(w*.047,h*.046,d*.81),'rim','metal',.009)
    for x in (-.395,.395):
        box(g,(x*w,h*.781,-d*.482),(w*.065,h*.245,.026),'steel','metal',.006)
        box(g,(x*w,h*.819,-d*.499),(w*.046,h*.158,.021),'brass','metal',.004)
    for x in (-.488,.488):
        xx=x*w
        pipe(g,[(xx,h*.49,-d*.12),(xx+math.copysign(.030,xx),h*.45,-d*.12),(xx+math.copysign(.030,xx),h*.45,d*.12),(xx,h*.49,d*.12)],.015,'rubber',6)
    label(g,(0,h*.46,-d*.471-.004),X,Y,w*.42,h*.29,'case' if tag=='01' else 'fragile')
def can(pos,angle,id):
    g=part('Stores','Pressed water can '+id,rotation_frame(pos,angle))
    # Pressed shoulders are tapered into the lower pan, with a real open handle.
    shape=[(-.19,.052),(-.214,.09),(-.214,.563),(-.166,.641),(-.084,.671),(.126,.670),(.210,.608),(.210,.084),(.178,.052)]
    pp=[V((x,y,-.112)) for x,y in shape];qq=[V((x,y,.112)) for x,y in shape]
    g.face(pp,'olive',-Z,'metal');g.face(qq,'olive',Z,'metal')
    for i in range(len(pp)):
        k=(i+1)%len(pp);g.face([pp[i],pp[k],qq[k],qq[i]],'case',(pp[i]+qq[k])*.5-V((0,.33,0)),'metal')
    for z in (-.115,.115):
        n=Z if z>0 else -Z
        for x in (-1,1):
            ribbon(g,(x*.161,.140,z),(x*.042,.300,z),.019,n,'rim')
            ribbon(g,(x*.042,.376,z),(x*.159,.538,z),.019,n,'rim')
    label(g,(0,.34,-.115),X,Y,.27,.103,'can')
    for z in (-.052,.052):
        pipe(g,[(-.095,.652,z),(-.089,.739,z),(-.053,.772,z),(.089,.772,z),(.124,.741,z),(.134,.661,z)],.021,'rim',8)
    rod(g,(-.13,.640,.007),(-.174,.704,.007),.053,'rubber',10)
def bundle(pos,angle,name):
    g=part('Stores','Bound canvas roll '+name,rotation_frame(pos,angle))
    length=2.74;cy=.411;cz=0;sides=12;rings=[]
    for xi,r in [(-.5,.332),(-.474,.408),(-.325,.423),(-.29,.390),(-.13,.443),(0,.453),(.20,.423),(.29,.389),(.34,.420),(.475,.401),(.5,.339)]:
        ring=[]
        for i in range(sides):
            a=i*2*math.pi/sides
            rr=r*(1+.025*math.sin(3*a+xi*3));ring.append(V((xi*length, max(.045,cy+rr*math.cos(a)),cz+rr*math.sin(a))))
        rings.append(ring)
    for j,(p,q) in enumerate(zip(rings,rings[1:])):
        for i in range(sides):
            k=(i+1)%sides;face=[p[i],q[i],q[k],p[k]];n=sum(face,V())/4;n.x=0;n.y-=cy
            uv=[(j/(len(rings)-1),i/sides),((j+1)/(len(rings)-1),i/sides),((j+1)/(len(rings)-1),(i+1)/sides),(j/(len(rings)-1),(i+1)/sides)]
            g.face(face,'tarp' if i not in (2,3) else 'sage',n,'cloth',uv)
    for s,p in [(-1,rings[0]),(1,rings[-1])]:
        g.face(p,'reinforce',X*s,'cloth')
        # The canvas edge coils twice around the hollow end.
        line=[]
        for i in range(23):
            a=i*2*math.pi/12;r=.306*(1-i*.035);line.append((s*(length/2+.004),cy+r*math.cos(a),r*math.sin(a)))
        for a,b in zip(line,line[1:]):ribbon(g,a,b,.022,X*s,'web')
    for x in (-.29,.29):
        p=[V((0,cy+.404*math.cos(i*2*math.pi/sides),.404*math.sin(i*2*math.pi/sides))) for i in range(sides)]
        for i in range(sides):
            a,b=p[i],p[(i+1)%sides];pts=[a+X*(x*length-.04),b+X*(x*length-.04),b+X*(x*length+.04),a+X*(x*length+.04)]
            g.face(pts,'strap',(a+b)/2-Y*cy,'web')
        box(g,(x*length,cy+.398,.058),(.106,.025,.089),'brass','metal',.007)
def build_stores():
    hardcase((-1.61,.041,4.81),-11,1.15,.385,.82,'01')
    hardcase((-1.72,.434,4.89),7,1.08,.388,.76,'02')
    hardcase((2.52,.027,4.31),-13,1.82,.693,1.20,'03')
    can((.97,.006,5.01),-76,'A');can((1.31,.006,4.79),-69,'B')
    bundle((-1.98,-.013,-.73),-88,'west');bundle((3.14,-.013,1.15),-85,'east')
