"""Build the close masonry in one continuous bond around each terrace."""
import math
import struct
import numpy as np
import bake as b
from bonds import SIZE, STONES, inset
from shapely.geometry import Polygon
from fractures import footprint, visible_pieces, clip
from walls import Wall

def masonry(u0,u1,v0,v1):
    for ty in range(math.floor(v0/SIZE[1]),math.floor(v1/SIZE[1])+1):
        for tx in range(math.floor(u0/SIZE[0])-1,math.floor(u1/SIZE[0])+2):
            shift=np.array([tx,ty])*SIZE
            for stone in STONES:
                outline=stone.outline+shift
                if (outline[:,0].max()<=u0 or outline[:,0].min()>=u1 or
                    outline[:,1].max()<=v0 or outline[:,1].min()>=v1):continue
                yield outline,stone.table+shift,stone.height,stone.tilt

def cornice(u0,u1,wall,tex):
    v0,v1=wall.bottom,wall.top
    if wall.wrapped:
        step=3.;origin=0.
    else:
        slope=tex([1,0])[0]-tex([0,0])[0]
        if abs(slope)<.01:return
        step=.2/abs(slope);origin=-tex([0,(v0+v1)*.5])[0]/slope
    for k in range(math.floor((u0-origin)/step),math.ceil((u1-origin)/step)):
        l=k*step+origin+.022;r=l+step-.044
        bot=v0+.024;top=v1-.024
        if top-bot<.09:continue
        number=k%(5*wall.repeats) if wall.wrapped else k
        rng=np.random.default_rng((round(v0*1000)+number*3111)%4294967296)
        a,c,d,e=rng.uniform(.045,.14,4)
        poly=np.array([[l+a,bot],[r-c,bot],[r,bot+c],[r,top-d],[r-d,top],[l+e,top],[l,top-e],[l,bot+a]])
        yield poly,inset(poly,rng.uniform(.047,.084)),rng.uniform(.085,.14),rng.uniform(-.012,.012,2)

def open_edges(faces,positions):
    edges=np.concatenate([faces[:,[0,1]],faces[:,[1,2]],faces[:,[2,0]]])
    _,vmap=np.unique(np.rint(positions*20000).astype(np.int32),axis=0,return_inverse=True)
    ends=np.sort(vmap[edges],axis=1)
    _,first,count=np.unique(ends,axis=0,return_index=True,return_counts=True)
    return edges[first[count==1]]

def geometry(out,returns,index):
    v=b.PV[index];ids=b.IX[index];n=b.NORMAL[index];kind=b.SLOT[index]
    if b.is_stair_riser(v,n):return
    if kind not in (0,2) or abs(n[1])>.09 or max(abs(n[0]),abs(n[2]))<.99:return
    wall=Wall(v,n,kind,b.LEVELS)
    chart=wall.coords(v);pt=chart[0];basis=(chart[1:]-pt).T
    if np.linalg.det(basis)<.0001:return
    inverse_chart=np.linalg.inv(basis)
    def weights(coords):
        d=(coords-pt)@inverse_chart.T
        return np.concatenate(((1-d.sum(axis=-1))[...,None],d),axis=-1)
    def tex(coords):return weights(coords)@b.UV[ids]
    u0,v0=chart.min(axis=0);u1,v1=chart.max(axis=0)
    scar=footprint(v,chart)
    borders=[]
    for a,z in zip(chart,np.roll(chart,-1,axis=0)):
        edge=z-a;side=np.array([-edge[1],edge[0]])/np.linalg.norm(edge)
        borders.append((side,a@side))
    materials=masonry(u0,u1,v0,v1) if kind==0 else cornice(u0,u1,wall,tex)
    sections={}
    for outline,table,depth,tilt in materials:
        inside=[outline@s-h for s,h in borders]
        if any(q.max()<0 for q in inside):continue
        if scar is not None:
            # Where the facing tears through a block only the integral broken core
            # survives. Never leave an extruded edge balanced on a sliver.
            if scar.intersects(Polygon(outline).buffer(.26)):continue
        clipping=[plane for plane,d in zip(borders,inside) if d.min() < -1e-8]
        records,faces=sections.setdefault(wall.section(outline),([],[]))
        def polygon(poly):
            for s,h in clipping:
                poly=clip(poly,poly[:,:2]@s-h)
                if len(poly)<3:return
            for part in visible_pieces(poly,poly[:,:2],scar):
                i=len(records);records.extend(part)
                faces.extend((i,i+j,i+j+1) for j in range(1,len(part)-1))
        centre=outline.mean(axis=0);m=len(table)
        heights=depth+(table-centre)@tilt
        nn=b.unit(n-wall.tangent*tilt[0]-b.UP*tilt[1])
        head=np.c_[table,heights,np.tile(nn,(m,1)),np.ones(m)]
        polygon(head)
        edges=np.roll(outline,-1,axis=0)-outline
        outward=b.unit(np.c_[edges[:,1],-edges[:,0]])
        corners=b.unit(outward+np.roll(outward,1,axis=0))
        slope=b.unit(n*.72+(corners[:,0,None]*wall.tangent+corners[:,1,None]*b.UP)*.78)
        feet=np.c_[outline,np.zeros(m),slope,np.full(m,.93)]
        for j in range(m):
            k=(j+1)%m
            polygon(np.array([feet[j],feet[k],head[k],head[j]]))
    for key,(records,faces) in sections.items():
        if not faces:continue
        attrs=np.array(records);faces=np.array(faces)
        bary=weights(attrs[:,:2]);base=bary@v
        loss=b.wear_at(base)
        # Mortar loss and chipped ends follow the exposed core across both faces of a corner.
        crease=.5+.5*np.sin(.94*base[:,0]+1.76*base[:,1]-.63*base[:,2])
        depth=attrs[:,2]*(1-.42*loss*crease)
        positions=base+wall.displacement(base,depth)
        colors=b.wall_color(index,bary)
        grid,inv=np.unique(np.rint(base/1.5).astype(int),axis=0,return_inverse=True)
        for i,k in enumerate(grid):
            selected=inv==i
            response=b.RIG.bevel(k*1.5,n,attrs[selected,3:6])
            power=colors[selected]**2*2.5
            direct=b.smooth(.30,.98,power@[.2126,.7152,.0722])
            colors[selected]*=np.sqrt(1+.72*direct[:,None]*(response-1))
        colors*=np.sqrt(attrs[:,6,None])
        uv=attrs[:,:2]/SIZE if kind==0 else bary@b.UV[ids]
        if kind==2 and wall.wrapped:uv[:,0]=attrs[:,0]/15.
        core=b.projection(base,n)/[5.8,6.1]+[.18,.29]
        mix=b.smooth(.46,.94,loss)*(.69 if kind==0 else .53)
        out.setdefault(key,b.Surface()).add(positions,uv,core,kind,mix,colors,faces)
        for edge in open_edges(faces,positions):
            if attrs[edge,2].max()<.0001:continue
            ends=[tuple(p) for p in np.rint(positions[edge]*20000).astype(int)]
            if ends[0]==ends[1]:continue
            edge_id=tuple(sorted(ends))
            if edge_id in returns:
                returns[edge_id]=None
            else:
                returns[edge_id]=(key,kind,positions[edge],base[edge],uv[edge],core[edge],mix[edge],colors[edge])

def close_ends(out,returns):
    count=0
    for strip in returns.values():
        if strip is None:continue
        key,kind,top,foot,uv,core,mix,color=strip
        height=np.linalg.norm(top-foot,axis=1)
        # Every clipped reveal and sill returns to the actual backing wall.
        # Reversed edge winding makes these returns face the exposed side.
        pos=np.vstack((top[::-1],foot))
        u2=uv+np.c_[.02*height,.14*height]
        out[key].add(pos,np.vstack((uv[::-1],u2)),np.vstack((core[::-1],core)),kind,
                     np.r_[mix[::-1],mix],np.vstack((color[::-1]*.95,color*.81)),
                     np.array([[0,1,2],[0,2,3]]))
        count+=1
    return count

def portal_part(index):
    points,normals,faces=b.SUN.portal[index]
    part=b.Surface()
    low=points.min(axis=0);span=np.maximum(points.max(axis=0)-low,.001)
    for face in faces:
        tri=points[face].astype(float)
        normal=b.unit(np.cross(tri[1]-tri[0],tri[2]-tri[0]))
        if np.linalg.norm(normal)<.5:continue
        if index==3:
            weights,indices,_,_=b.tessellate(tri)
        else:
            weights=np.eye(3);indices=np.array([[0,1,2]])
        p=weights@tri
        uv=b.projection(p,normal)/[4.9,1.74]
        if index==0:
            # The pressable face repeats the stepped carving on the door, in miniature.
            front=normal[0]>.65
            uv=(p[:,[2,1]]-low[[2,1]])/span[[2,1]]*.71+.145 if front else .025+.045*np.mod(uv,1)
        irr=b.SUN.cached(p+normal*.025,normal)
        tint=(.82 if index==0 else .68 if index==1 else .85 if index==2 else 1.)
        rgb=np.sqrt(np.clip(irr*tint/2.5,.0005,1.))
        # Each of these original models shares the body's scale and axes. Keep its
        # original object space, pivot, collider and animation in the scene.
        part.add(p,uv,uv,4,np.zeros(len(p)),rgb,indices)
    return part


def bake():
    b.prepare()
    sections={};returns={}
    for i in range(len(b.IX)):geometry(sections,returns,i)
    ends=close_ends(sections,returns)
    path=b.OUT/"Temple courses.templecourses";temp=path.with_suffix(".tmp")
    with temp.open("wb") as file:
        file.write(b"TC01");file.write(struct.pack("<i",len(sections)))
        for key,surface in sorted(sections.items()):
            file.write(struct.pack("<i",key));surface.write(file,crown=True,relief=True)
        for y in (34.9,41.6):
            for z in (-4.65,4.65):
                p=np.array([[15.46,y,z]])
                shade=b.SUN.irradiance(p,np.array([1.,0.,0.]))[0]
                file.write(np.sqrt(np.clip(shade/2.5,.0005,1.)).astype("<f4").tobytes())
        file.write(b"ENT1")
        for part in range(4):portal_part(part).write(file)
        # Ferns in the soil use the measured plateau, including its lower eastern side.
        xz=np.array([[38.5,-29.6],[38.7,-17.8],[38.7,12.4],[39.2,21.8],[37.9,29.4],
                     [32.7,38.4],[18.8,39.0],[-8.4,38.7],[-38.5,-21.2]])
        origins=np.c_[xz[:,0],np.full(len(xz),9.),xz[:,1]]
        ground=b.SUN.canyon.distance(origins,np.broadcast_to(-b.UP,origins.shape))
        if np.any(ground>17.):raise ValueError("Missing ground at the temple foundation")
        origins[:,1]-=ground+.035
        file.write(b"FERN");file.write(struct.pack("<i",len(origins)));file.write(origins.astype("<f4").tobytes())
    temp.replace(path)
    print(f"{len(sections)} wall and corner sections; {ends} exposed ends closed")

if __name__=="__main__":bake()
