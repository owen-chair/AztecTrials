"""Rockfalls in the facing and the rubble behind it, in architectural metres.

Each failure has one continuous triangulated fracture surface. That surface clips
both the original shell and its relief and supplies the exact rock exposed inside.
"""
import numpy as np
import shapely
from shapely.geometry import Polygon

UP = np.array([0., 1., 0.])

# Corner of the standing wall, onset and crest, lateral reach on either side, depth, bearing.
SITES = [
    (15.40, -15.71, 38.8, 48.6, 8.4, 5.7, 4.2, 39),
    (15.40,  15.71, 43.0, 48.6, 4.3, 6.3, 2.8, 52),
    (-15.40, 15.71, 43.6, 48.6, 4.9, 4.4, 2.6, 42),
    (22.84, -22.84, 28.5, 35.0, 7.6, 5.7, 3.2, 48),
    (26.05, 26.05, 20.5, 25.3, 6.7, 8.2, 3.4, 43),
    (-26.05, -26.05, 21.0, 25.3, 4.9, 5.4, 2.5, 56),
    (-28.11, -28.11, 12.8, 17.1, 5.6, 3.7, 2.2, 39),
    (-28.11, 28.11, 12.3, 17.1, 4.6, 7.1, 2.8, 45),
    (32.37, -32.37, 4.85, 9.3, 7.5, 5.8, 3.25, 49),
]

def unit(v):
    return v / max(np.linalg.norm(v), 1e-12)

def ease(x):
    t = np.clip(x, 0, 1)
    return t*t*(3-2*t)

def make_faults():
    facets, planes, offsets, numbers = [], [], [], []
    for number, (x,z,lo,hi,left,right,depth,bearing) in enumerate(SITES):
        rng = np.random.default_rng(6443+number*331)
        a = np.deg2rad(bearing)
        radial = np.array([np.sign(x)*np.cos(a), 0., np.sign(z)*np.sin(a)])
        along = np.array([np.sign(x)*np.sin(a), 0., -np.sign(z)*np.cos(a)])
        origin = np.array([x,lo,z])
        us = np.linspace(-left, right, round((left+right)/1.32)+1)
        us[1:-1] += rng.uniform(-.23,.23,len(us)-2)
        rows=max(5,round((hi-lo)/1.10))
        phase=rng.uniform(0,6.28)
        # A section through a collapsed corner loses progressively more stone upwards.
        # Keep the same lateral stations for every bed so a thin upper crust cannot
        # reappear over an empty lower section.
        shape=us + .54*np.sin(us*.78+phase)
        reach=np.where(shape<0,left,right)
        width=1-ease((abs(shape)/reach-.17)/.83)
        depth_profile=(4.7+depth+.39*np.sin(us*1.65+phase)+.26*np.cos(us*.81-phase))*width
        edge=np.minimum(-np.tan(a)*us,us/np.tan(a))
        grid=[]
        removed=np.zeros(len(us))
        for j,v in enumerate(np.linspace(0.,hi-lo,rows+1)):
            h=v/(hi-lo)
            onset=.24*np.sin(us*.69+phase)+.17*np.cos(us*.29)
            progress=np.clip(h*(1.04+onset*(1-h)),0,1)
            bed=.32*np.sin(2.1*v+us*.46+phase)*np.sin(np.pi*h)
            removed=np.maximum(removed,np.maximum(0,depth_profile*progress**1.32+bed*width))
            row=origin+along*us[:,None]+UP*v+radial*(edge+4.7-removed)[:,None]
            grid.append(row)
        # Continue the cut vertically past any cornice above it. A closing Boolean
        # tool would leave free-standing pieces of the old horizontal rim in space.
        grid.append(grid[-1]+UP*(55.-hi))
        grid=np.array(grid)
        for j in range(len(grid)-1):
            for i in range(len(us)-1):
                quad = grid[[j,j,j+1,j+1],[i,i+1,i+1,i]]
                diagonal = [(0,1,2),(0,2,3)] if (i+j+number)%2 else [(0,1,3),(1,2,3)]
                for indices in diagonal:
                    tri=quad[list(indices)]
                    normal=unit(np.cross(tri[1]-tri[0],tri[2]-tri[0]))
                    if normal@radial<0:
                        tri=tri[::-1];normal=-normal
                    normals=[normal];distance=[normal@tri[0]]
                    for p,q in zip(tri,np.roll(tri,-1,axis=0)):
                        n=unit(np.cross(radial,q-p))
                        if n@(tri.mean(axis=0)-p)<0:n=-n
                        normals.append(n);distance.append(n@p)
                    facets.append(tri);planes.append(normals);offsets.append(distance);numbers.append(number)
    return np.array(facets),np.array(planes),np.array(offsets),np.array(numbers)

FACETS, NORMALS, OFFSETS, SITE_IDS = make_faults()

def crest_point(site,u,y):
    x,z,lo,hi,left,right,depth,bearing=SITES[site]
    a=np.deg2rad(bearing)
    along=np.array([np.sign(x)*np.sin(a),0.,-np.sign(z)*np.cos(a)])
    base=np.array([x,lo,z])
    for face in FACETS[SITE_IDS==site]:
        coords=np.c_[(face-base)@along,face[:,1]]
        d=(coords[1:]-coords[0]).T
        uv=np.linalg.solve(d,np.array([u,y])-coords[0])
        if min(uv)>=-1.e-7 and uv.sum()<=1.000001:
            return np.r_[1-uv.sum(),uv]@face
    return None

def candidates(points, margin=0.):
    """Discard nonintersecting prisms before polygon clipping."""
    distances = points @ NORMALS.transpose(0,2,1) - OFFSETS[:,None,:]
    return np.flatnonzero((distances.max(axis=1)>=-margin-1e-7).all(axis=1))

def missing(p):
    return bool(candidates(np.asarray(p)[None,:]).size)

def clip(poly,d):
    """Keep the positive halfspace, interpolating all vertex attributes on its edge."""
    if len(poly)<3 or d.max() < -1e-8:return poly[:0]
    if d.min()>=-1e-8:return poly
    out=[]
    for i,cur in enumerate(poly):
        prev=poly[i-1];left,right=d[i-1],d[i]
        if (left<0)!=(right<0):
            out.append(prev+(cur-prev)*(left/(left-right)))
        if right>=0:out.append(cur)
    if len(out)<3:return poly[:0]
    return np.array(out)

def footprint(surface,coords,exclude_site=None):
    # Union the fault facets on this wall first. Internal edges between neighbouring
    # fracture facets must never clip the surviving face or produce microscopic slivers.
    removed=[]
    for k in candidates(surface):
        if exclude_site is not None and SITE_IDS[k]==exclude_site:continue
        triangle=np.eye(3)
        for sd in (surface@NORMALS[k].T-OFFSETS[k]).T:
            triangle=clip(triangle,triangle@sd)
            if len(triangle)<3:break
        if len(triangle)>=3:
            poly=Polygon(triangle@coords)
            if poly.area>1e-11:removed.append(poly)
    if not removed:return None
    shape=shapely.union_all(removed,grid_size=1e-9)
    if shape.is_empty:return None
    shapely.prepare(shape)
    return shape

def visible_pieces(poly,coords,mask):
    """Return convex clipped pieces, interpolating attributes on the source triangles."""
    if mask is None:return [poly]
    lo=coords.min(axis=0);hi=coords.max(axis=0);x0,y0,x1,y1=mask.bounds
    if hi[0]<x0 or lo[0]>x1 or hi[1]<y0 or lo[1]>y1:return [poly]
    outline=Polygon(coords)
    if outline.area<1e-12:return []
    if not mask.intersects(outline):return [poly]
    if mask.covers(outline):return []
    visible=[]
    for j in range(1,len(poly)-1):
        ids=[0,j,j+1]
        tri=coords[ids]
        d=(tri[1:]-tri[0]).T
        if abs(np.linalg.det(d))<1.e-11:continue
        face=Polygon(tri).difference(mask)
        if face.is_empty or face.area<1e-11:continue
        for piece in shapely.get_parts(shapely.constrained_delaunay_triangles(face)):
            xy=np.asarray(piece.exterior.coords)[:3]
            w=(xy-tri[0])@np.linalg.inv(d).T
            bary=np.c_[1-w.sum(axis=1),w]
            # GEOS returns clockwise faces. Retain the supplied winding.
            if np.linalg.det(bary)<0:bary=bary[::-1]
            visible.append(bary@poly[ids])
    return visible

def trim(v,weights,faces):
    mask=footprint(v,np.eye(3)[:,1:])
    if mask is None:return weights,faces
    points=[];triangles=[]
    for face in faces:
        w=weights[face]
        for part in visible_pieces(w,w[:,1:],mask):
            off=len(points);points.extend(part)
            triangles.extend((off,off+j,off+j+1) for j in range(1,len(part)-1))
    return np.asarray(points),np.asarray(triangles,dtype=int)

def bands(points,hit):
    """The original flat/sloped returns and lip widths on either side of each tier."""
    levels=np.unique(points[(abs(points[:,0])>8)&(abs(points[:,2])>8),1].round(5))
    def extent(y):
        ends=[]
        for axis,sign in [(0,-1),(0,1),(2,-1),(2,1)]:
            result=hit(np.array([10.,y,10.]),axis,sign,56)
            if result is None:return None
            ends.append(result[0][axis])
        return np.array(ends)
    result=[]
    for low,high in zip(levels[:-1],levels[1:]):
        if high-low<.01:continue
        bottom=extent(low+.002);top=extent(high-.002)
        if bottom is None or top is None:continue
        slope=(top-bottom)/(high-low-.004)
        result.append((low,high,bottom-.002*slope,slope))
    return result

def exposed_facets(levels):
    for k,triangle in enumerate(FACETS):
        for lo,hi,edge,slope in levels:
            if triangle[:,1].max()<=lo or triangle[:,1].min()>=hi:continue
            body=clip(triangle,triangle[:,1]-lo)
            if len(body)<3:continue
            body=clip(body,hi-body[:,1])
            for j,axis in enumerate((0,0,2,2)):
                if len(body)<3:break
                line=edge[j]+slope[j]*(body[:,1]-lo)
                body=clip(body,(1 if j%2==0 else -1)*(body[:,axis]-line))
            if len(body)>=3:
                # Close neighbouring failures against their union. No second skin
                # should survive just inside another corner's excavated volume.
                others=candidates(body)
                if not np.any(SITE_IDS[others]!=SITE_IDS[k]):
                    yield k,body,NORMALS[k,0]
                    continue
                for j in range(1,len(body)-1):
                    tri=body[[0,j,j+1]]
                    coords=np.eye(3)[:,1:]
                    mask=footprint(tri,coords,SITE_IDS[k])
                    for piece in visible_pieces(np.eye(3),coords,mask):
                        yield k,piece@tri,NORMALS[k,0]
