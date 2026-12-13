"""Field communications equipment, furniture and the original printed artwork."""
from camp_mesh import *
import json
from pathlib import Path
FITTINGS=json.loads(Path(__file__).with_name('fittings.json').read_text())
def part(batch,name,xf=None,surface='Camp'):return Part(batch,name,xf,surface)
def surface(name,source,batch,surface,raise_by=0,backlit=False):
    data=FITTINGS['sheets'][source];g=Part(batch,name,surface=surface,backlit=backlit)
    p=list(map(V,data['points']));u=data['uv'];idx=data['tri']
    for i in range(0,len(idx),3):
        ids=idx[i:i+3]
        # Winding comes straight from Unity; face() converts to Blender coordinates.
        g.face([p[j]+Y*raise_by for j in ids],'white',uv=[u[j] for j in ids],raw=True)
def rotation_frame(pos,angle):
    u,w=yaw(angle);return frame(pos,u,Y,w)
def screw(g,p,n,r=.012):
    p,n=V(p),V(n);rod(g,p-n*.003,p+n*.003,r,'metal',6)
def knop(g,x,y,z,r=.043):
    rod(g,(x,y,z+.002),(x,y,z-.012),r*1.16,'metal',10)
    rod(g,(x,y,z-.011),(x,y,z-.038),r,'rubber',12,r*.91)
    rod(g,(x,y,z-.038),(x,y,z-.044),r*.76,'slate',12)
    label(g,(x-r*.11,y+r*.35,z-.045),X,Y,.009,r*.57,'plain','linen')
def handle(g,x,y,z,h):
    pipe(g,[(x,y-h*.5,z+.006),(x,y-h*.5,z-.047),(x,y-h*.5+.025,z-.072),(x,y+h*.5-.025,z-.072),(x,y+h*.5,z-.047),(x,y+h*.5,z+.006)],.014,'steel',7)
def receiver(g,w,h,d,y0,live=False):
    # Front surface is z=0; the rubber corners and rail returns project toward the user.
    box(g,(0,y0+h*.51,d*.49),(w,h,d),'deepolive','metal',.029)
    panel(g,(0,y0+h*.52,-.008),X,Y,w-.047,h-.048,.024,.012,'rim','panel')
    label(g,(0,y0+h*.52,-.0097),X,Y,w-.071,h-.066,'receiver','white')
    for x in (-w*.455,w*.455):
        handle(g,x,y0+h*.53,-.018,h*.71)
        for yy in (.15,.88):screw(g,(x,y0+h*yy,-.025),-Z,.009)
    sx=-.08*w;sy=y0+h*.53;sw=w*.30;sh=h*.31
    if live:sx=-.08;sy=.868;sw=.241;sh=.109
    panel(g,(sx,sy,-.018),X,Y,sw+.038,sh+.033,.011,.014,'black','rubber')
    if not live:
        lcd=Part(g.batch,'Portable receiver LCD',g.xf,g.surface,backlit=True)
        label(lcd,(sx,sy,-.019),X,Y,sw,sh,'freq')
    for xx in (-.32,.31):knop(g,w*xx,y0+h*.50,-.013,max(.027,h*.111))
    label(g,(w*.165,y0+h*.49,-.013),X,Y,w*.13,h*.44,'keys')
    for i in range(4):
        x=w*(-.24+i*.109);panel(g,(x,y0+h*.165,-.015),X,Y,w*.073,h*.072,.002,.006,'rubber')
    for x in (-.38,.38):
        box(g,(x*w,y0-.014,d*.16),(.07,.043,.07),'rubber')
        box(g,(x*w,y0-.014,d*.82),(.07,.043,.07),'rubber')
    label(g,(0,y0+h+.001,d*.52),X,Z,w*.64,d*.52,'grille')
def cooling_inlet(g,x,y,front,hw,hh):
    # Make the aperture in the amplifier face itself. The finger guard sits in front of the moving blades.
    steps=24
    circle=[V((math.cos(i*math.tau/steps),math.sin(i*math.tau/steps),0)) for i in range(steps)]
    def ring(radius,z):return [V((x,y,z))+d*radius for d in circle]
    tile=[]
    for d in circle:
        edge=max(abs(d.x),abs(d.y))
        tile.append(V((x+hw*d.x/edge,y+hh*d.y/edge,front)))
    lip=ring(.135,front);throat=ring(.125,front+.009);back=ring(.124,front+.099)
    for i,d in enumerate(circle):
        j=(i+1)%steps
        g.face([tile[i],tile[j],lip[j],lip[i]],'case',-Z,'metal')
        g.face([lip[i],lip[j],throat[j],throat[i]],'steel',-Z-d,'metal')
        g.face([throat[i],throat[j],back[j],back[i]],'inset',-d,'metal')
    g.face(back,'black',-Z,'rubber')
    guard_z=front-.003
    for radius in (.047,.088):
        outer=ring(radius+.0025,guard_z);inner=ring(radius-.0025,guard_z)
        seat=ring(radius+.0025,guard_z+.004)
        for i,d in enumerate(circle):
            j=(i+1)%steps
            g.face([outer[i],outer[j],inner[j],inner[i]],'metal',-Z,'metal')
            g.face([seat[i],seat[j],outer[j],outer[i]],'rim',d,'metal')
    for d in circle[3::6]:
        c=V((x,y,guard_z+.003))
        rod(g,c+d*.044,c+d*.130,.0034,'steel',5)
    for dx in (-.135,.135):
        for dy in (-.108,.108):screw(g,(x+dx,y+dy,front-.003),-Z,.0065)

def amplifier_housing(g,fans):
    # A single folded casing carries the low receiver shelf and the tall cooling bay.
    # Construct the front around the two apertures so there is no solid face behind a fan.
    low,high=sorted(fans,key=lambda p:p.y)
    x=(low.x+high.x)/2;front=(low.z+high.z)/2-.037;back=.705
    left=-.601;right=x+.183;tower=x-.217;shelf=.633;top=high.y+.18;bottom=.070
    def outline(inset,z):
        l,r,t=left+inset,right-inset,tower+inset
        b,s,h=bottom+inset,shelf-inset,top-inset;c=.022
        return [V((px,py,z)) for px,py in ((l+c,b),(r-c,b),(r,b+c),(r,h-c),(r-c,h),
                    (t+c,h),(t,h-c),(t,s+c),(t-c,s),(l+c,s),(l,s-c),(l,b+c))]
    face=outline(.007,front);nose=outline(0,front+.014);tail=outline(0,back-.016);end=outline(.009,back)
    for i,a in enumerate(nose):
        j=(i+1)%len(nose);delta=nose[j]-a;n=V((delta.y,-delta.x,0)).normalized()
        for ring,next_ring,direction in [(face,nose,n-Z),(nose,tail,n),(tail,end,n+Z)]:
            g.face([ring[i],ring[j],next_ring[j],next_ring[i]],'case',direction,'metal')
    g.face(end,'case',Z,'metal')
    hw=.150;hh=(high.y-low.y)/2
    x0,x1=x-hw,x+hw
    def f(px,py):return V((px,py,front))
    floor_y=face[0].y;lid_y=face[4].y
    low_edge=low.y-hh;high_edge=high.y+hh
    left_panel=[f(x0,floor_y),f(x0,lid_y)]+face[5:]+[face[0]]
    right_panel=[f(x1,floor_y)]+face[1:5]+[f(x1,lid_y)]
    g.face(left_panel,'case',-Z,'metal');g.face(right_panel,'case',-Z,'metal')
    for a,b in ((floor_y,low_edge),(high_edge,lid_y)):
        g.face([f(x0,a),f(x1,a),f(x1,b),f(x0,b)],'case',-Z,'metal')
    for cy in (low.y,high.y):cooling_inlet(g,x,cy,front,hw,hh)
    box(g,((left+right)/2,.034,(front+back)/2),(right-left+.025,.083,back-front+.026),'rubber','rubber',.016)
    label(g,(right+.001,.55,.31),Z,Y,.52,.245,'louvres','metal')
    return front,right

def build_radios():
    screen=FITTINGS['sheets']['Sprite']['points'];s=[V(x) for x in screen]
    u=(s[1]-s[0]).normalized();n=Y.cross(u).normalized();w=-n
    center=sum(s,V())/4;o=center+u*.08-Y*.868-n*.025
    rx=frame(o,u,Y,w)
    mounts={name:Matrix([values[i:i+4] for i in (0,4,8,12)]).translation
            for name,values in FITTINGS['mounts'].items() if name.startswith('ampfan (')}
    chassis=part('Signal station','Amplifier chassis and cooling inlets',rx)
    centers=[V(((p-o).dot(u),(p-o).y,(p-o).dot(w))) for p in mounts.values()]
    front,right=amplifier_housing(chassis,centers)
    g=part('Signal station','Amplifier control panel',frame(o+w*(front+.012),u,Y,w))
    panel(g,(0,.32,-.017),X,Y,1.15,.49,.025,.022,'steel','panel')
    label(g,(-.01,.32,-.019),X,Y,1.075,.447,'amp')
    panel(g,(-.335,.32,-.029),X,Y,.276,.169,.012,.015,'rubber','black')
    label(g,(-.335,.32,-.031),X,Y,.254,.145,'gauge')
    label(g,(.015,.361,-.024),X,Y,.235,.154,'louvres')
    for x,r in [(-.36,.039),(-.21,.035),(.19,.066),(.36,.049)]:knop(g,x,.192,-.028,r)
    for x in (-.535,.535):handle(g,x,.31,-.027,.34)
    receiver(part('Signal station','Rack receiver',rx),.99,.38,.64,.663,True)
    surface('Receiver readout','Sprite','Receiver LCD','Receiver LCD',backlit=True)
    mast=part('Signal station','Whip antenna and flexible socket',rx)
    rod(mast,(-.4,.87,-.057),(-.4,.99,-.06),.046,'rubber',9,.032)
    pipe(mast,[(-.4,.96,-.061),(-.42,1.16,-.056),(-.50,1.83,0),(-.64,2.77,.12)],.012,'slate',6)
    rod(mast,(-.64,2.77,.12),(-.72,3.16,.17),.008,'steel',5,.004)
    for name,center in mounts.items():
        rotor=part(name,'Vent impeller '+name[-2],frame(center,u,Y,w))
        for blade in range(7):
            phase=math.tau*blade/7
            def point(radius,angle,z):return (radius*math.cos(phase+angle),radius*math.sin(phase+angle),z)
            sections=[(point(r,a,z),point(r,b,z+.010)) for r,a,b,z in
                      ((.023,-.24,.23,-.007),(.070,-.09,.45,-.012),(.116,.16,.66,-.009))]
            for a,b in zip(sections,sections[1:]):
                rotor.face([a[0],b[0],b[1],a[1]],'rim',-Z,'metal')
        rod(rotor,(0,0,.004),(0,0,-.019),.033,'slate',12,.029)
    mic=part('Signal station','Handset and its cloth cable',rx)
    panel(mic,(right+.022,.55,-.014),Z,Y,.136,.167,.015,.026,'rim')
    panel(mic,(right+.072,.57,-.014),Z,Y,.102,.245,.022,.056,'rubber','slate')
    label(mic,(right+.073,.615,-.014),Z,Y,.073,.085,'grille')
    jack=V((.451,.159,front-.013))
    rod(mic,jack,jack-Z*.027,.023,'rubber',10)
    pipe(mic,[(right+.048,.454,-.014),(right+.051,.256,-.029),(right+.045,.115,-.124),
              (right-.006,.090,front-.050),(.70,.079,front-.075),(.536,.085,front-.063),
              (.459,.110,front-.044),jack-Z*.025],.010,'rubber',6)
    other=part('Signal station','Portable HF receiver',rotation_frame((-1.55,1.163,-1.75),-81))
    receiver(other,.87,.295,.66,.027)
    # Receiver carried upright in front of the bench.
    pack=part('Signal station','Field pack and floor antenna',rotation_frame((-1.92,.058,-2.7),-75))
    box(pack,(0,.43,.16),(.57,.82,.32),'olive','cloth',.039)
    panel(pack,(0,.60,-.011),X,Y,.50,.35,.024,.017,'rim','panel')
    label(pack,(0,.637,-.012),X,Y,.42,.19,'receiver')
    for x in (-.17,.17):knop(pack,x,.514,-.020,.037)
    for x in (-.19,.19):
        box(pack,(x,.224,-.018),(.063,.37,.054),'strap','web',.009)
        box(pack,(x,.28,-.053),(.076,.063,.012),'brass','metal',.005)
    pipe(pack,[(-.18,.84,.11),(-.18,.916,.11),(-.13,.942,.11),(.13,.942,.11),(.18,.916,.11),(.18,.84,.11)],.019,'rubber',7)
    rod(pack,(.216,.83,.22),(.216,.98,.22),.035,'rubber',10)
    rod(pack,(.216,.98,.22),(.15,3.02,.13),.011,'steel',6,.004)
    battery=part('Signal station','Portable power box',rotation_frame((-2.67,1.147,-.96),-76))
    box(battery,(0,.155,.05),(.65,.30,.43),'deepolive','metal',.025)
    box(battery,(0,.304,.05),(.66,.043,.443),'rim','metal',.009)
    label(battery,(0,.17,-.167),X,Y,.42,.116,'batt')
    for x,tint in [(-.20,'red'),(.20,'rubber')]:rod(battery,(x,.324,-.055),(x,.363,-.055),.037,tint,10)
    pipe(battery,[(-.11,.32,.10),(-.11,.393,.10),(.11,.393,.10),(.11,.32,.10)],.018,'rubber',7)

def laptop():
    p=[V(v) for v in FITTINGS['sheets']['Sprite (2)']['points']]
    u=(p[0]-p[1]).normalized();v=(p[3]-p[1]).normalized();front=v.cross(u).normalized()
    c=sum(p,V())/4;g=part('Signal station','Rugged survey laptop')
    panel(g,c-front*.003,u,v,.652,.412,.020,.024,'rim','rubber')
    # The gasket follows the native animated image, including its slightly raked hinge.
    for a,b in [(p[0],p[1]),(p[2],p[3]),(p[0],p[2]),(p[1],p[3])]:ribbon(g,a-front*.002,b-front*.002,.012,front,'black','rubber')
    surface('Animated survey cartography','Sprite (2)','Laptop screen','Laptop screen')
    out=V((front.x,0,front.z)).normalized();back=-out;hinge=(p[0]+p[1])/2
    k=part('Signal station','Laptop keyboard and hinges',frame(hinge,u,Y,back))
    box(k,(0,-.009,-.196),(.677,.033,.443),'slate','metal',.012)
    box(k,(0,.009,-.195),(.655,.016,.425),'rim','metal',.006)
    label(k,(0,.018,-.155),X,Z,.578,.220,'kbd')
    panel(k,(0,.0178,-.335),X,Z,.173,.081,.006,.003,'rubber','slate')
    for x in (-.228,.228):rod(k,(x-.045,.011,.002),(x+.045,.011,.002),.022,'rubber',8)
    for x in (-.231,-.211,-.191):box(k,(x,.021,-.346),(.011,.003,.006),'signal')

def furniture():
    # A fitted, laced ground cloth receives the baked contact shadows from the furniture.
    from shelter import fit
    floor=part('Furniture','Sectional waxed ground cloth',fit)
    for j in range(14):
        for i in range(10):
            x=-3.76+i*.752;z=-4.39+j*.624
            ps=[(x,.029,z),(x+.752,.029,z),(x+.752,.029,z+.624),(x,.029,z+.624)]
            floor.face(ps,'mat',Y,'ground',[(i/10,j/14),((i+1)/10,j/14),((i+1)/10,(j+1)/14),(i/10,(j+1)/14)])
    for x in (-3.7,-1.51,1.51,3.7):
        ribbon(floor,(x,.032,-4.36),(x,.032,4.30),.025,Y,'binding')
    # Desk follows the original six-metre folding table, including its collision surface.
    u,w=yaw(94.57);g=part('Furniture','Paired field worktables',frame((-2.02,0,.93),u,Y,w))
    for x in (-1.68,1.68):
        box(g,(x,1.080,0),(3.35,.107,1.765),'woodedge','wood',.023)
        box(g,(x,1.121,0),(3.31,.027,1.73),'wood','wood',.008)
        for z in (-.82,.82):
            box(g,(x,1.023,z),(3.33,.066,.052),'rim')
            for xx in (x-1.3,x+1.3):screw(g,(xx,1.022,z*1.034),Z if z>0 else -Z,.014)
        for xx in (-1.27,1.27):
            xx+=x
            for z in (-.61,.61):
                foot=V((xx+(.075 if xx>x else -.075),.065,z*1.11));top=V((xx,1.032,z))
                rod(g,foot,top,.043,'steel',8);rod(g,foot-Y*.052,foot+Y*.055,.053,'rubber',8)
            rod(g,(xx,.359,-.654),(xx,.359,.654),.025,'rim',7)
            rod(g,(xx,.38,0),(x+(xx-x)*.45,1.018,0),.023,'steel',6)
    c=part('Furniture','Folding canvas chair',rotation_frame((-.46,.015,3.02),75))
    corners=[(-.315,.648,-.279),(.315,.648,-.279),(.315,.630,.244),(-.315,.630,.244)]
    # Three seat panels put a shallow visible hammock between the tubes.
    for a,b in [(-.315,-.16),(-.16,.16),(.16,.315)]:
        yy=lambda x:.626 if abs(x)<.25 else .650
        ps=[(a,yy(a),-.279),(b,yy(b),-.279),(b,yy(b)-.011,.23),(a,yy(a)-.011,.23)]
        c.face(ps,'sage',Y,'cloth');c.face([V(p)-Y*.022 for p in ps],'web',-Y,'cloth')
    for x in (-.31,.31):
        pipe(c,[(x,.04,-.32),(x,.10,-.32),(x,.65,.24),(x,1.12,.35),(x,1.195,.33)],.026,'steel',8)
        pipe(c,[(x,.045,.34),(x,.10,.33),(x,.62,-.25),(x,.66,-.265)],.026,'rim',7)
        rod(c,(x,.04,-.35),(x,.04,-.29),.040,'rubber',7)
        rod(c,(x,.04,.31),(x,.04,.37),.040,'rubber',7)
        rod(c,(x-.035,.337,.006),(x+.035,.337,.006),.041,'brass',8)
    for z,y in [(-.265,.64),(.335,1.171),(.34,.058)]:rod(c,(-.31,y,z),(.31,y,z),.024,'steel',8)
    panel(c,(0,.959,.302),X,V((0,1,.19)),.64,.415,.029,.037,'strap','sage','cloth')
    label(c,(0,.966,.299),X,V((0,1,.19)),.28,.092,'case','linen')

def papers():
    for n,batch in [('paper map','Route map'),('gps print','Aerial map')]:
        dat=FITTINGS['sheets'][n];p=[V(t) for t in dat['points']];uv=dat['uv'];g=part(batch,n,surface=batch)
        def sample(a,b):
            pt=p[1].lerp(p[0],a).lerp(p[3].lerp(p[2],a),b)
            pt.y+=.002+.005*max(0,(a-.71)/.29)*b+.004*(1-abs(2*a-1))*math.sin(math.pi*b)
            return pt,(uv[1][0]+a*(uv[0][0]-uv[1][0]),uv[1][1]+b*(uv[3][1]-uv[1][1]))
        for x0,x1 in [(0,.51),(.51,1)]:
            for b0,b1 in [(0,.48),(.48,1)]:
                patch=[sample(a,b) for a,b in [(x0,b0),(x1,b0),(x1,b1),(x0,b1)]]
                g.face([x[0] for x in patch],'white',Y,uv=[x[1] for x in patch],raw=True)
    for n in ('clipboard','clipboard_B'):
        batch='Radio clipboard' if n=='clipboard' else 'Survey clipboard';mat=Matrix([FITTINGS['mounts'][n][i:i+4] for i in (0,4,8,12)])
        pts=[V(p) for p in FITTINGS['sheets'][n]['points']];c=sum(pts,V())/len(pts)
        length=V((mat[0][1],0,mat[2][1])).normalized();right=V((mat[0][2],0,mat[2][2])).normalized()
        # Local Y in these two original pickup frames runs from the sprung clamp toward the board foot.
        ru=[p.dot(right) for p in pts];lu=[p.dot(length) for p in pts]
        cc=right*((max(ru)+min(ru))/2)+length*((max(lu)+min(lu))/2);cc.y=1.142
        if right.cross(length).y>0:right=-right
        cg=part(batch,'Pressed fibre board and clip '+n,frame(cc,right,Y,length))
        box(cg,(0,-.006,-.012),(.301,.012,.443),'woodedge','wood',.011)
        box(cg,(0,.0003,-.004),(.284,.003,.404),'paper','plain',.001)
        box(cg,(0,.008,-.203),(.181,.013,.040),'steel','metal',.005)
        pipe(cg,[(-.081,.011,-.18),(-.081,.026,-.185),(-.072,.032,-.210),(.072,.032,-.210),(.081,.026,-.185),(.081,.011,-.18)],.005,'silver',7)
        surface('Original '+n+' notes',n,batch,batch+' print',.004)
    data=FITTINGS['sheets']['chart'];surface('Original operations chart','chart','Wall chart','Wall chart')
    # The chart texture is split across two printed strips on each side of the existing board.
    uu=V((-.389,0,-.921)).normalized();nn=Y.cross(uu).normalized()
    ctr=V((2.269,1.58,-1.903));g=part('Furniture','Briefing easel and marker tray',frame(ctr,uu,Y,-nn))
    box(g,(0,0,.035),(2.358,1.235,.052),'rim','metal',.020)
    for x in (-1.185,1.185):
        box(g,(x,0,.023),(.047,1.251,.104),'steel','metal',.008)
        box(g,(x,-.775,.019),(.047,1.424,.055),'rim','metal',.008)
        box(g,(x,-1.509,.05),(.08,.061,.76),'rubber','metal',.013)
    for y in (-.612,.614):box(g,(0,y,.025),(2.391,.043,.108),'steel','metal',.006)
    box(g,(0,-.635,-.054),(1.87,.030,.087),'rim','metal',.006)
    for x,paint in [(-.531,'slate'),(-.69,'red')]:rod(g,(x,-.608,-.087),(x+.132,-.608,-.087),.010,paint,7)
