"""Sewn expedition shelter, in metres. The root frame agrees with both existing tent colliders."""
import math
from collections import defaultdict
from camp_mesh import Part, V, X, Y, Z, frame, yaw, U, B, WINDOW_NET
from shelter_canvas import REGIONS, SIZE

L=4.58
WALL=3.32
RIDGE=4.93
UAX,FWD=yaw(4.85)
fit=frame((.045,.025,1.035),UAX,Y,FWD)
BAY=2*L/3
CLOTH='bca37c'
SEAM='ae956f'
LINING='bdab88'
SKIRT='80765d'
GROUND=-.045
# The porch follows the two straight side colliders in plan. Both posts are vertical.
DOOR_CENTRE=.04
DOOR_REAR=(1.03,2.84,3.12,-L)
DOOR_FRONT=(.805,2.71,2.94,-L-1.105)
WALL_LEVELS=(GROUND,.35,1.58)
TAPE='726e52'
CORD='807963'
ALLOY='655f51'
PI=math.pi

def clamp(n,lo=0.,hi=1.):return max(lo,min(hi,n))
def mix(a,b,t):return a+(b-a)*t

def atlas(tile,uv):
    x,y,r,b=REGIONS[tile];u,v=uv
    return ((x+3+clamp(u)*(r-x-6))/SIZE,(SIZE-b+3+clamp(v)*(b-y-6))/SIZE)

class SewnPart(Part):
    def __init__(self,batch,name,region):
        super().__init__(batch,name,fit,'Shelter Canvas')
        self.region=region
        self.fold_normals={}
    def face(self,points,paint,normal=None,tile='canvas',uv=None):
        if uv is None:
            if len(points)==4:uv=((0,0),(1,0),(1,1),(0,1))
            else:uv=[(.5+.48*math.cos(2*PI*i/len(points)),.5+.48*math.sin(2*PI*i/len(points))) for i in range(len(points))]
        super().face(points,paint,normal,uv=[atlas(tile,v) for v in uv],raw=True)
    def bake_surface(self):
        mesh=self.obj.data
        # Use the actual fabric's continuous surface normal at each sewn vertex; opposite
        # faces of folded hems and the sharp corners of metal fittings retain their own light.
        near=defaultdict(list)
        for f in mesh.polygons:
            for v in f.vertices:near[v].append(f.normal.copy())
        out=mesh.color_attributes['Camp light'].data
        key=V((-.41,.70,-.58)).normalized()
        crease_cosine=.79 if self.region=='metal' else .24 if self.region=='tube' else .49
        for f,base in zip(mesh.polygons,self.col):
            face=f.normal
            for i in f.loop_indices:
                v=mesh.loops[i].vertex_index
                same=[n for n in near[v] if n.dot(face)>crease_cosine]
                n=U(sum(same,V()).normalized());pos=U(mesh.vertices[v].co)
                radial=self.fold_normals.get(tuple(round(a,6) for a in mesh.vertices[v].co))
                if radial is not None and U(face).dot(radial)>.45:n=radial
                h=max(0,pos.y-.025)
                sky=.5+.5*n.y
                fill=.5+.5*n.dot(key)
                light=.55+.234*sky+.269*fill-.13*math.exp(-h/.55)
                if self.region=='wall':
                    light-=.095*math.exp(-((h-3.30)/.30)**2)
                    # The entrance canopy shades the actual gable behind it. This field
                    # is continuous across the seam between the upper and lower panels.
                    rel=pos-V((.045,.025,1.035));z=rel.dot(FWD);x=abs(rel.dot(UAX))
                    if z< -L+.08 and z> -L-.12:
                        light-=.072*math.exp(-((h-2.76)/.64)**2)*clamp((1.95-x)/.65)
                    if x>2.31 and abs(z)<L:
                        bay=min(2,int((z+L)/BAY));span=abs(z-(-L+(bay+.5)*BAY))
                        lip=2.48-(.045,.31,.14)[bay]*.88
                        light-=.10*clamp((1.1-span)/.26)*math.exp(-((h-lip)/.145)**2)
                elif self.region=='drape':
                    light-=.051*math.exp(-((h-2.51)/.49)**2)
                elif self.region=='lining':
                    light=(.67+.068*sky+.070*fill+.04*clamp(1-abs(h-1.95)/1.15))-.05*math.exp(-h/.45)
                out[i].color_srgb=tuple(clamp(c*light*t) for c,t in zip(base,(1.018,.996,.952)))+(1,)

def patch(part, rows, paint,normal,tile='canvas',uv=None,inside=False):
    """Sew a rectangular pattern. Coordinates and UVs are paired before winding is chosen."""
    for j,(p,q) in enumerate(zip(rows,rows[1:])):
        for i in range(len(p)-1):
            face=[p[i],p[i+1],q[i+1],q[i]]
            points=([uv[j][i],uv[j][i+1],uv[j+1][i+1],uv[j+1][i]] if uv else
                [(i/(len(p)-1),j/(len(rows)-1)),((i+1)/(len(p)-1),j/(len(rows)-1)),
                 ((i+1)/(len(p)-1),(j+1)/(len(rows)-1)),(i/(len(p)-1),(j+1)/(len(rows)-1))])
            n=normal(i,j) if callable(normal) else normal
            part.face(face,paint,-n if inside else n,tile,points)

def band(part,rail_a,rail_b,paint,tile='hem',normal=Y,closed=False):
    # Curves share their sampling on both edges, including the final miter at a closed hem.
    a=list(rail_a);b=list(rail_b)
    if closed:a.append(a[0]);b.append(b[0])
    march=[0.]
    for p,q in zip(a,a[1:]):march.append(march[-1]+(q-p).length)
    for i in range(len(a)-1):
        n=normal(i) if callable(normal) else normal
        t0,t1=march[i]/max(.0001,march[-1]),march[i+1]/max(.0001,march[-1])
        part.face([a[i],a[i+1],b[i+1],b[i]],paint,n,tile,[(t0,0),(t1,0),(t1,1),(t0,1)])

def line(part,pts,r,color,tile='rope',count=5):
    pts=list(map(V,pts));rings=[];axis=(pts[1]-pts[0]).normalized();up=axis.cross(Z if abs(axis.z)<.8 else Y).normalized()
    for i,p in enumerate(pts):
        tangent=(pts[min(len(pts)-1,i+1)]-pts[max(i-1,0)]).normalized()
        up=(up-tangent*tangent.dot(up)).normalized();right=tangent.cross(up)
        rings.append([p+r*(up*math.cos(j*2*PI/count)+right*math.sin(j*2*PI/count)) for j in range(count)])
    for i,(a,b) in enumerate(zip(rings,rings[1:])):
        for j in range(count):
            k=(j+1)%count;f=[a[j],a[k],b[k],b[j]]
            part.face(f,color,sum(f,V())/4-(pts[i]+pts[i+1])/2,tile,[(i/(len(pts)-1),j/count),(i/(len(pts)-1),(j+1)/count),((i+1)/(len(pts)-1),(j+1)/count),((i+1)/(len(pts)-1),j/count)])
    part.face(rings[0],color,pts[0]-pts[1],tile);part.face(rings[-1],color,pts[-1]-pts[-2],tile)

def wall_x(h):return 4.00-1.515*clamp(h/WALL)
def wall(side,z,h):
    t=clamp(h/WALL);bay=(z+L)/BAY
    tension=math.sin(PI*t)*(.017+.046*math.sin(PI*bay)**2)
    return V((side*(wall_x(h)-tension),h,z))

def roof(side,z,t,over=False):
    edge=wall_x(WALL)+(.212 if over else -.031)
    eave=WALL+(.091 if over else -.023)
    peak=RIDGE+(.035 if over else -.070)
    sag=.070*math.sin(PI*(z+L)/BAY)**2
    return V((side*(1-t)*edge,mix(eave,peak,t)-sag*(.38+.62*t)-.086*math.sin(PI*t),z))

def rectangle(halfwidth,halfheight,r,perimeter):
    result=[]
    for u,v in perimeter:
        x,y=u*halfwidth,v*halfheight
        cx=clamp(x,-halfwidth+r,halfwidth-r);cy=clamp(y,-halfheight+r,halfheight-r)
        dx,dy=x-cx,y-cy;length=math.hypot(dx,dy)
        if r and length>r:x=cx+dx*r/length;y=cy+dy*r/length
        result.append((x,y))
    return result

def perimeter(far):
    xs=(-1,0,1) if far else (-1,-.82,.82,1)
    ys=(-1,0,1) if far else (-1,-.69,.69,1)
    return [(x,-1) for x in xs[:-1]]+[(1,y) for y in ys[:-1]]+[(-x,1) for x in xs[:-1]]+[(-1,-y) for y in ys[:-1]]

def thin_loop(part,center,u,v,hw,hh,width,raised,n,paint):
    outer=[center+u*x+v*y for x,y in [(-hw,-hh),(hw,-hh),(hw,hh),(-hw,hh)]]
    inner=[center+u*x+v*y for x,y in [(-hw+width,-hh+width),(hw-width,-hh+width),(hw-width,hh-width),(-hw+width,hh-width)]]
    band(part,[p+n*raised for p in outer],[p+n*raised for p in inner],paint,'metal',n,True)
    band(part,outer,[p+n*raised for p in outer],paint,'metal',lambda i:(outer[i]+outer[(i+1)%4])/2-center,True)

def rolled_flap(g, trim, fittings, anchor,axis,up,normal,w,r,far,door=False,wall_edge=None):
    """An attached canvas tail wraps around a compressed cloth bundle. Webbing follows the same profile."""
    normal,up,axis=map(lambda x:x.normalized(),(normal,up,axis))
    strap_at=(-.64,.64) if not door else (-.70,0,.70)
    steps=(6 if door else 5) if far else (12 if door else 9)
    stations=[-1,0,1] if far else (
        [-1,-.86,-.70,-.54,-.29,0,.29,.54,.70,.86,1] if door else [-1,-.64,-.35,0,.35,.64,1])
    tile='doorroll' if door else 'roll'
    def shape(x,a,offset=0):
        # Cinches flatten the bundle; its unsupported bays droop between the tie tapes.
        press=max(math.exp(-((x-s)/.082)**2) for s in strap_at)
        radius=r*(1-.132*press-.075*abs(x)**8)
        drop=r*(.86+.16*(1-press)+.041*math.sin(PI*(x+.23)))
        irregular=1+.053*math.cos(3*a+.38*x)+.030*math.sin(2*a+.33)
        c=anchor+axis*(x*w/2)-up*drop+normal*(r*.97)
        return c+(normal*math.cos(a)*(radius*1.04+offset)+up*math.sin(a)*(radius*.81+offset))*irregular
    rings=[[shape(x,j*2*PI/steps) for j in range(steps)] for x in stations]
    # Bake the curvature of the rolled cloth, including on the five-sided distant
    # silhouette. The end cut retains its own planar normal and spiral winding.
    for ring in rings:
        for j,q in enumerate(ring):
            a=j*2*PI/steps;radial=(normal*.81*math.cos(a)+up*1.04*math.sin(a)).normalized()
            g.fold_normals[tuple(round(k,6) for k in B(fit(q)))]=UAX*radial.x+Y*radial.y+FWD*radial.z
    for i,(p,q) in enumerate(zip(rings,rings[1:])):
        for j in range(steps):
            k=(j+1)%steps;a=(j+.5)*2*PI/steps
            g.face([p[j],q[j],q[k],p[k]],CLOTH,normal*math.cos(a)+up*math.sin(a),tile,
                   [((stations[i]+1)/2,j/steps),((stations[i+1]+1)/2,j/steps),((stations[i+1]+1)/2,(j+1)/steps),((stations[i]+1)/2,(j+1)/steps)])
    for end,ring in [(-1,rings[0]),(1,rings[-1])]:
        g.face(ring,CLOTH,axis*end,'coilend',[(.5+.48*math.cos(j*2*PI/steps),.5+.48*math.sin(j*2*PI/steps)) for j in range(steps)])
    seam=([wall_edge(x*w/2) for x in stations] if wall_edge else
          [anchor+axis*(x*w/2)+up*r*.69-normal*.006 for x in stations])
    lower=[p[steps//4] for p in rings]
    patch(g,[seam,lower],CLOTH,normal,'canvas')
    if wall_edge:
        # Stitch the inner facing to another row of the window roll, closing both ends.
        inner_seam=[q-normal*.031-up*.010 for q in seam]
        inner_roll=[ring[(steps+1)//3] for ring in rings]
        patch(g,[inner_seam,inner_roll],LINING,-normal,'canvas')
        band(g,seam,inner_seam,CLOTH,'hem',up)
        for i,sign in ((0,-1),(-1,1)):
            g.face([seam[i],inner_seam[i],inner_roll[i],lower[i]],CLOTH,axis*sign,'roll')
    if far:return
    band(trim,seam,[p+up*.022+normal*.002 for p in seam],SEAM,'hem',normal)
    for s in strap_at:
        half_width=(.030 if door else .021)/(w/2)
        a=shape(s-half_width,2*PI*(steps//4)/steps,.004);b=shape(s+half_width,2*PI*(steps//4)/steps,.004)
        tail=anchor+axis*(s*w/2)+up*(r*.83)+normal*.006
        band(trim,[tail-axis*half_width*w/2,a],[tail+axis*half_width*w/2,b],TAPE,'web',normal)
        if door:
            clasp=shape(s,.12,.014)
            thin_loop(fittings,clasp,axis,up,.038 if door else .030,.029 if door else .021,.008,.004,normal,'726753')

def window_net(part,rim,center,normal,up):
    # The old ProBuilder screens used one repeat per 1.173 metres with U running up
    # the sloping wall. Both faces use the same UVs so the threads line up through it.
    tile_metres=1.173
    for i,a in enumerate(rim):
        tri=[center,a,rim[(i+1)%len(rim)]]
        uv=[(.5+(q-center).dot(up)/tile_metres,.5+(q.z-center.z)/tile_metres) for q in tri]
        for facing in (normal,-normal):
            part.face(tri,'ffffff',facing,uv=uv,raw=True)

def side_panels(p,side,far):
    normal=V((side,.451,0)).normalized();up=(Y-normal*Y.dot(normal)).normalized()
    per=perimeter(far);base=.35;top=WALL;axis=Z
    for j in range(3):
        z0=-L+BAY*j;zc=z0+BAY/2;cy=1.92
        boundary=[(zc+u*BAY/2,mix(base,top,(v+1)/2)) for u,v in per]
        rings=[]
        profiles=[(.905,.659,.155,0),(.852,.613,.133,.019),(.803,.573,.110,.012),(.787,.554,.101,-.044)]
        if far:profiles=[profiles[0],profiles[-2],profiles[-1]]
        for hw,hh,r,h in profiles:
            rings.append([wall(side,zc+x,cy+y)+normal*h for x,y in rectangle(hw,hh,r,per)])
        outer=[wall(side,z,h) for z,h in boundary]
        field=[o.lerp(inner,.55)+normal*(.036*math.cos(PI*(u+v))-.017) for o,inner,(u,v) in zip(outer,rings[0],per)]
        def uv(q):return ((q.z-z0)/BAY,(q.y-base)/(top-base))
        def ring_surface(g,a,b,paint,n):
            for i in range(len(a)):
                k=(i+1)%len(a);v=[a[i],a[k],b[k],b[i]];g.face(v,paint,n,'canvas',[uv(q) for q in v])
        if far:ring_surface(p['wall'],outer,rings[0],CLOTH,normal)
        else:
            ring_surface(p['wall'],outer,field,CLOTH,normal)
            ring_surface(p['wall'],field,rings[0],CLOTH,normal)
        for i,(a,b) in enumerate(zip(rings,rings[1:])):
            reveal=i==len(rings)-2
            paint='82745b' if reveal else 'ad9674' if i==0 else '9b8564'
            n=normal if not reveal else lambda k:(wall(side,zc,cy)-(a[k]+a[(k+1)%len(a)])/2).normalized()+normal*.25
            band(p['hem'],a,b,paint,'hem',n,True)
        inside=[q-normal*.039 for q in outer]
        ring_surface(p['lining'],inside,rings[-1],LINING,-normal)
        window_net(p['net'],rings[-1],wall(side,zc,cy)-normal*.044,normal,up)
        # The storm shutter is hinged to the wall, and its end extends beyond the two jambs.
        anchor=wall(side,zc,cy+.704)+normal*.012
        drop=(.045,.31,.14)[j]
        lower=anchor-up*drop+normal*.022
        def sewn_edge(offset):
            # Allow the folded hem to lie over the slight crown of the outer panel.
            return wall(side,zc+offset,cy+.704)+normal*.022+up*.038
        rolled_flap(p['shutters'],p['web'],p['iron'],lower,axis,up,normal,1.84,.105,far,wall_edge=sewn_edge)
        if not far:
            # Triangular reinforcement and small keeper at the lower corner of each shutter.
            for sense in (-1,1):
                def on_wall(x,y):return wall(side,zc+x,cy+y)+normal*.005
                p['web'].face([on_wall(sense*.755,-.655),on_wall(sense*.912,-.545),on_wall(sense*1.008,-.742)],
                              'aa9370',normal,'patch')
                tab=on_wall(sense*.892,-.68)
                band(p['web'],[tab-axis*.016,tab-axis*.016-up*.092+normal*.014],
                     [tab+axis*.016,tab+axis*.016-up*.092+normal*.014],TAPE,'web',normal)
        zs=[z0+BAY*(u+1)/2 for u,v in per if v==-1]
        zs=sorted(set(zs+[z0+BAY]));bottom=[wall(side,z,GROUND) for z in zs];belt=[wall(side,z,base) for z in zs]
        patch(p['wall'],[bottom,belt],SKIRT,normal,'patch')
        patch(p['lining'],[[q-normal*.039 for q in bottom],[q-normal*.039 for q in belt]],'92856c',-normal,'canvas')
        if not far:
            band(p['hem'],belt,[wall(side,z,base+.042)+normal*.004 for z in zs],'958263','hem',normal)
            band(p['hem'],bottom,[q-normal*.039 for q in bottom],SKIRT,'hem',-Y)
        if j>0 and not far:
            zsamp=[.35,.81,1.4,2.08,2.68,WALL]
            a=[wall(side,z0-.020,h)+normal*.003 for h in zsamp];b=[wall(side,z0+.020,h)+normal*.003 for h in zsamp]
            band(p['hem'],a,b,'b39a75','hem',normal)


def endpt(sign,x,h):
    if sign<0:return V((x,h,-L))
    bulge=.028*math.sin(PI*clamp(h/WALL))*max(0,1-(x/wall_x(h))**2)
    return V((x,h,sign*(L+bulge)))

def door_head(fraction,eave,ridge):
    return mix(ridge,eave,min(1,abs(fraction)))

def doorway(half,eave,ridge,z):
    """Left foot to right foot. These same stations cut the opening in the gable."""
    return ([V((DOOR_CENTRE-half,h,z)) for h in WALL_LEVELS]
            +[V((DOOR_CENTRE+half*f,door_head(f,eave,ridge),z)) for f in (-1.,-.5,0.,.5,1.)]
            +[V((DOOR_CENTRE+half,h,z)) for h in reversed(WALL_LEVELS)])

def wall_ends(p,sign,far):
    n=Z*sign
    for side in (-1,1):
        cols=(0,1,3.) if far and sign>0 else (0,.5,1,2.,3.)
        def pos(row,col):
            if row<3:h=WALL_LEVELS[row]
            elif row==3:
                h=door_head(col,DOOR_REAR[1],DOOR_REAR[2]) if sign<0 else 2.89-.16*min(1,col)**1.45
            else:h=WALL
            if sign<0:
                centre=0 if row==4 else DOOR_CENTRE
                jamb=centre+side*DOOR_REAR[0]
                x=mix(centre,jamb,col) if col<=1 else mix(jamb,side*wall_x(h),(col-1)/2)
                return endpt(sign,x,h)
            jamb=mix(1.015,.938,clamp(h/2.73))
            x=col*jamb if col<=1 else mix(jamb,wall_x(h),(col-1)/2)
            return endpt(sign,x*side,h)
        def uv(q):return ((q.x+4)/8,q.y/5)
        def fabric(poly,clr):
            p['wall'].face(poly,clr,n,'canvas',[uv(q) for q in poly])
            p['lining'].face([q-n*.038 for q in poly],LINING,-n,'canvas',[uv(q) for q in poly])
        levels=(0,1,3,4) if far and sign>0 else (0,1,2,3,4)
        for j,following in zip(levels,levels[1:]):
            for i in range(len(cols)-1):
                if sign<0 and j<3 and cols[i]<1:continue
                a,b=cols[i:i+2]
                fabric([pos(j,a),pos(j,b),pos(following,b),pos(following,a)],SKIRT if j==0 else CLOTH)
        if sign<0:
            foot=[pos(0,c) for c in cols if c>=1]
            band(p['hem'],foot,[v+Z*.038 for v in foot],SKIRT,'patch',-Y)
        # Roof truss projection. The last triangle closes on the eave, without a collapsed quad.
        if sign<0:
            base=[pos(4,col) for col in reversed(cols)]
            ts=[1-abs(q.x)/wall_x(WALL) for q in base]
        else:
            ts=(0,.22,.46,.71,1) if not far else (0,.46,1)
            base=[endpt(sign,side*(1-t)*wall_x(WALL),WALL) for t in ts]
        top=[roof(side,sign*L,t,True)-Y*.021 for t in ts]
        top[0]=base[0]
        for i in range(len(ts)-1):
            vert=[base[i],base[i+1],top[i+1]]
            if i:vert.append(top[i])
            fabric(vert,CLOTH)
        if not far:
            # Darts run from the high gable seam to the edges, along the canvas itself.
            ax=side*1.66
            a=[endpt(sign,ax,h)+n*.003 for h in (.36,1.48,2.66,3.32)]
            b=[q+X*(side*.029) for q in a]
            band(p['hem'],a,b,SEAM,'hem',n)
    if sign<0 and not far:
        signcenter=endpt(sign,0,3.59)+n*.009
        ul=V((-.54,.142,0));ur=V((.54,.142,0))
        poly=[signcenter-ul,signcenter-ur,signcenter+ul,signcenter+ur]
        p['wall'].face(poly,CLOTH,n,'mark',[(1,0),(0,0),(0,1),(1,1)])

def shelter_hood(p,far):
    rear_w,rear_eave,rear_ridge,rear_z=DOOR_REAR
    front_w,front_eave,front_ridge,front_z=DOOR_FRONT
    rear=doorway(*DOOR_REAR)
    front=doorway(*DOOR_FRONT)

    # The gable lining ends exactly 38 mm behind its outer skin. Both tunnel skins
    # start on their respective cut edges. Uprights, roof and jambs share the corners.
    lining_rear=[v+Z*.038 for v in rear]
    lining_front=doorway(front_w-.022,front_eave-.022,front_ridge-.022,front_z+.025)
    opening_w=front_w-.078
    header=front_eave-.078
    opening=doorway(opening_w,header,header,front_z)
    reveal=[v+Z*.025 for v in opening]

    def skin(part,back,mouth,inside=False):
        for i in range(len(back)-1):
            v=[back[i],back[i+1],mouth[i+1],mouth[i]]
            normal=(v[1]-v[0]).cross(v[3]-v[0]).normalized()
            is_roof=3<=i<7
            def height(q):
                return .5+.46*(q.x-DOOR_CENTRE)/rear_w if is_roof else (q.y-GROUND)/(rear_eave-GROUND)
            uv=[(u,height(q)) for u,q in zip((0,0,1,1),v)]
            at_foot=i==0 or i==len(back)-2
            color=LINING if inside else SKIRT if at_foot else CLOTH
            part.face(v,color,-normal if inside else normal,'patch' if at_foot else 'canvas',uv)

    skin(p['porch'],rear,front)
    skin(p['lining'],lining_rear,lining_front,True)
    band(p['porch'],front,opening,CLOTH,'canvas',-Z)
    band(p['lining'],lining_front,reveal,LINING,'canvas',Z)
    def into_passage(i):
        return X if i<3 else -Y if i<7 else -X
    band(p['hem'],opening,reveal,SEAM,'hem',into_passage)
    for i in (0,-1):
        # Close the jamb foot and the side-wall thickness down below the ground.
        p['porch'].face([rear[i],front[i],lining_front[i],lining_rear[i]],SKIRT,-Y,'patch')
        p['porch'].face([front[i],opening[i],reveal[i],lining_front[i]],SKIRT,-Y,'patch')
    if not far:
        welt=doorway(opening_w+.025,header+.025,header+.025,front_z)
        band(p['hem'],[v-Z*.003 for v in welt],[v-Z*.003 for v in opening],SEAM,'hem',-Z)

    porch_frame=p['entry_frame']
    pole='757667'
    hardware='898777'
    dark='565747'
    facets=5 if far else 8
    # The front bow is exposed. The rear portal sits against the interior side
    # of the gable. Two eave spars and a ridge pole lock the frames together.
    portals=[]
    for w,eave,ridge,z,exterior in ((*DOOR_FRONT,True),(*DOOR_REAR,False)):
        axis_z=z+(.009 if exterior else .063)
        def post(side,y):
            return V((DOOR_CENTRE+side*(w-.043),y,axis_z))
        left=post(-1,eave-.048)
        right=post(1,eave-.048)
        peak=V((DOOR_CENTRE,ridge-.048,axis_z))
        for side in (-1,1):
            line(porch_frame,[post(side,GROUND),post(side,eave-.043)],.034,pole,'metal',facets)
            if not far:
                line(porch_frame,[post(side,GROUND),post(side,.069)],.050,dark,'metal',8)
                line(porch_frame,[post(side,1.16),post(side,1.235)],.041,hardware,'metal',8)
                line(porch_frame,[post(side,eave-.131),post(side,eave-.025)],.043,hardware,'metal',8)
        line(porch_frame,[left,peak,right],.031,pole,'metal',facets)
        line(porch_frame,[left,right],.030,pole,'metal',facets)
        portals.append((left,peak,right))
    for near,back in zip(*portals):
        line(porch_frame,[near,back],.027,pole,'metal',facets)
    rolled_flap(p['shutters'],p['web'],p['iron'],V((DOOR_CENTRE,header+.028,front_z-.008)),
                X,Y,-Z,2*(front_w-.040),.111,far,True)

def fly(p,far):
    # The shelter's two cut roof slopes meet on a common ridge and fold over the eave.
    divisions=2 if far else 3
    zs=[-L-.155]+[-L+BAY*i/divisions for i in range(3*divisions+1)]+[L+.155]
    ts=(0,.52,1) if far else (0,.22,.49,.76,1)
    for side in (-1,1):
        n=V((side*.58,.85,0))
        outer=[[roof(side,z,t,True) for t in ts] for z in zs]
        inner=[[roof(side,z,t) for t in ts] for z in zs]
        for i in range(len(zs)-1):
            rows=outer[i:i+2];unders=inner[i:i+2]
            # Divide on real fabric seams, so a long roof doesn't smear a single weave.
            a,b=zs[i:i+2];bay=math.floor(((a+b)/2+L)/BAY)
            uvs=[[(tt,clamp((z+L)/BAY-bay)) for tt in ts] for z in (a,b)]
            patch(p['roof'],rows,CLOTH,n,'canvas',uvs)
        # A long, unbroken underside needs fewer strips than the cut and bound outer fly.
        lined_z=[zs[0],-L,0,L,zs[-1]] if not far else [zs[0],0,zs[-1]]
        lined_t=(0.,.5,1.) if not far else (0.,1.)
        patch(p['lining'],[[roof(side,z,t) for t in lined_t] for z in lined_z],LINING,-n)
        eaves=[row[0] for row in outer]
        bindings=[q+V((-side*.018,-.107-.044*math.sin(PI*(q.z+L)/BAY)**2,0)) for q in eaves]
        band(p['roof'],eaves,bindings,CLOTH,'canvas',side*X)
        if not far:band(p['hem'],bindings,[q+Y*.034+side*X*.002 for q in bindings],SEAM,'hem',side*X)
        band(p['lining'],bindings,[row[0] for row in inner],LINING,'canvas',-Y)
        for k in (0,-1):
            sign=-1 if k==0 else 1
            band(p['hem'],outer[k],[q-Y*.043+Z*(.005*sign) for q in outer[k]],SEAM,'hem',Z*sign)
            band(p['lining'],[q-Y*.043+Z*(.005*sign) for q in outer[k]],inner[k],LINING,'canvas',Z*sign)
            p['hem'].face([bindings[k],outer[k][0]-Y*.043+Z*(.005*sign),inner[k][0]],SEAM,Z*sign,'hem')
        # Close the underside back to the wall's top binding along the length of the tent.
        if not far:
            band(p['lining'],[roof(side,z,0) for z in zs[1:-1]],
                 [wall(side,z,WALL) for z in zs[1:-1]],LINING,'canvas',Y)
        if not far:
            for z in (-L/3,L/3):
                a=[roof(side,z-.024,t,True)+Y*.006 for t in ts]
                b=[roof(side,z+.024,t,True)+Y*.006 for t in ts]
                band(p['hem'],a,b,SEAM,'hem',n)
    if not far:
        for side in (-1,1):
            band(p['hem'],[roof(side,z,.978,True)+Y*.005 for z in zs],
                 [roof(side,z,1,True)+Y*.005 for z in zs],SEAM,'hem',Y)
        # The existing receiver whip exits the left roof slope at this point in the
        # pattern frame. Sew a gland to the actual faceted fly; the rubber cap also
        # seals the unused port when a tent has no equipment underneath.
        radio=V((-1.759,3.888,1.322));whip=V((-.124,1.,-.134))
        def on_fly(x,z):
            t=1-abs(x)/abs(roof(-1,z,0,True).x)
            i=next(k for k in range(len(zs)-1) if zs[k]<=z<=zs[k+1])
            j=next(k for k in range(len(ts)-1) if ts[k]<=t<=ts[k+1])
            a,b=zs[i:i+2];s,u=ts[j:j+2];f=(t-s)/(u-s)
            h0=mix(roof(-1,a,s,True).y,roof(-1,a,u,True).y,f)
            h1=mix(roof(-1,b,s,True).y,roof(-1,b,u,True).y,f)
            return V((x,mix(h0,h1,(z-a)/(b-a)),z))
        radio+=whip*(on_fly(radio.x,radio.z).y-radio.y)
        angles=[j*2*PI/10 for j in range(10)]
        def collar(radius,up):
            middle=radio+whip*up
            return [on_fly(middle.x+radius*math.cos(a),middle.z+radius*.88*math.sin(a))+Y*(up+.005) for a in angles]
        skin,base,neck,cap=collar(.136,0),collar(.071,.006),collar(.027,.053),collar(.020,.059)
        band(p['web'],skin,base,'9e8c6c','patch',Y,True)
        band(p['iron'],base,neck,'6d6754','metal',lambda i:(base[i]-radio).normalized()+Y*.65,True)
        band(p['iron'],neck,cap,'766e5a','metal',Y,True)
        p['iron'].face(cap,'615e48',Y,'metal')

def supports(p,far):
    # Three frames behind the liner. No pipe protrudes through the painted gables.
    for z in (() if far else (-L+.13,0.,L-.13)):
        ridge=roof(1,z,1)-Y*.072
        pts=[V((-3.92,.06,z)),roof(-1,z,0)+X*.056-Y*.039,ridge,roof(1,z,0)-X*.056-Y*.039,V((3.92,.06,z))]
        line(p['frame'],pts,.033,'726e5c','metal',5)
    if not far:
        line(p['frame'],[V((0,RIDGE-.165,z)) for z in (-L+.11,L-.11)],.037,'6c6959','metal',6)
    for side in (-1,1):
        for i in range(4):
            z=-L+i*BAY
            corner=roof(side,z,0,True)
            tip=corner-Y*.078+X*side*.004
            lug=tip+V((side*.018,-.035,0))
            fix=p['web']
            if not far:
                offset=.09 if i==0 else -.09 if i==3 else 0.
                a=roof(side,z-.19+offset,.083,True)+Y*.007;b=roof(side,z+.19+offset,.083,True)+Y*.007
                rim_l=corner-Z*.058+Y*.005;rim_r=corner+Z*.058+Y*.005
                fix.face([a,b,rim_r,rim_l],'9e8967',Y+side*X*.52,'patch')
                band(fix,[rim_l,tip-Z*.032],[rim_r,tip+Z*.032],TAPE,'web',side*X)
                # Cord is spliced into a folded tab through the eave. Give even its
                # back-facing side thickness, so the cord stays connected end-on.
                line(fix,[corner-side*X*.013,tip,lug],.029,TAPE,'web',4)
            foot=V((side*(6.65 if i in (1,2) else 7.32),.075,z+(-1.04 if i==0 else 1.04 if i==3 else 0)))
            mid=lug.lerp(foot,.55)-Y*.085
            origin=lug if not far else corner
            line(p['guys'],[origin,mid,foot] if not far else [origin,foot],.016,CORD,'rope',3 if far else 4)
            if not far:
                line(p['iron'],[foot-Y*.091,foot+V((side*.075,.102,-.018))],.029,ALLOY,'metal',4)

def make(distant=False):
    batch='Shelter distant' if distant else 'Shelter'
    names={'wall':('Canvas walls and cut openings','wall'),'lining':('Inner fly and window reveals','lining'),
           'hem':('Bound hems and flat-felled seams','canvas'),'shutters':('Gathered storm shutters','wall'),
           'web':('Webbing keepers and reinforcements','canvas'),'iron':('Belt hardware and stakes','metal'),
           'roof':('Tensioned rainfly','roof'),'porch':('Pole-supported entrance canvas','drape'),
           'frame':('Interior A-frames','metal'),'entry_frame':('Porch poles and sockets','tube'),
           'guys':('Guy lines','canvas')}
    p={key:SewnPart(batch,('Distant ' if distant else '')+name,region) for key,(name,region) in names.items()}
    p['net']=Part(batch,('Distant ' if distant else '')+'Sewn insect screens',fit,WINDOW_NET)
    for side in (-1,1):
        side_panels(p,side,distant)
        wall_ends(p,side,distant)
    fly(p,distant)
    shelter_hood(p,distant)
    supports(p,distant)
