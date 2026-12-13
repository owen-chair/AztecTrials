"""Small worn radii on the upper temple masonry. All dimensions are in guide metres."""
import numpy as np

# Reuse nearby vertices rather than cut a sliver at a mortar joint.
SNAP = .004
EPS = .0002


def cut_band(rows, faces, distance, radius, fine):
    """Split across the roll, retaining independent UVs at each texture seam."""
    offsets = (.54*radius, radius) if fine else (radius,)
    verts, distances = list(rows), list(distance)
    cuts, result = {}, []
    for face in faces:
        polys = [face]
        for offset in offsets:
            sliced = []
            for poly in polys:
                values = [distances[j]-offset for j in poly]
                if min(values) >= -SNAP or max(values) <= SNAP:
                    sliced.append(poly)
                    continue
                low, high = [], []
                for k, v in enumerate(poly):
                    u, s, t = poly[k-1], values[k-1], values[k]
                    if min(s,t) < -SNAP and max(s,t) > SNAP:
                        key = (min(u,v), max(u,v), offset)
                        if key not in cuts:
                            cuts[key] = len(verts)
                            verts.append(verts[u] + s/(s-t)*(verts[v]-verts[u]))
                            distances.append(offset)
                        low.append(cuts[key])
                        high.append(cuts[key])
                    if t <= SNAP: low.append(v)
                    if t >= -SNAP: high.append(v)
                sliced.extend((low, high))
            polys = sliced
        for poly in polys:
            result.extend((poly[0], poly[j], poly[j+1]) for j in range(1,len(poly)-1))
    return np.asarray(verts), np.asarray(result)


def soften_light(rows, height, depth, distance, weight, radius):
    # The two faces have separate baked colours. Mix their irradiance at the
    # miter and taper that change to zero at the tangent of the rounded edge.
    seam = np.flatnonzero((distance < EPS) & (weight > 0))
    if not len(seam):
        return
    profile = np.column_stack((height, depth))
    samples, inverse = np.unique(np.rint(profile[seam]*2000), axis=0, return_inverse=True)
    samples /= 2000
    light = np.zeros((len(samples),3))
    np.add.at(light, inverse, rows[seam,9:]**2)
    light /= np.bincount(inverse)[:,None]
    indices = np.flatnonzero((distance < radius) & (weight > 0))
    diff = profile[indices,None] - samples
    nearest = np.argmin(np.sum(diff*diff,axis=2), axis=1)
    blend = (weight[indices]*(1-distance[indices]/radius))[:,None]
    rows[indices,9:] = np.sqrt(rows[indices,9:]**2*(1-blend) + light[nearest]*blend)


def fillet(rows, faces, a, b, lo, hi, radius, relief, stairs=False):
    # u and v are signed distances out from the two adjoining walls. Their
    # difference is continuous across the miter even on a raised brick face.
    axis, side, extent = a
    other, sign, limit = b
    along = 3-axis-other
    def coords(points):
        return points[:,axis]*side-extent, points[:,other]*sign-limit, points[:,along]

    u, v, h = coords(rows)
    depth = np.maximum(u,v)
    eligible = (depth >= -EPS) & (depth < .23) if relief else np.abs(depth) < EPS
    if other == 2 and not relief:
        # Follow the corner into the adjoining flat cap, so even narrow
        # triangles on the underside of the ledge retain their winding.
        eligible = np.abs(depth) < radius
    band = (np.abs(u-v) < radius+SNAP) & eligible & (h >= lo-EPS) & (h <= hi+EPS)
    if stairs:
        band &= np.abs(h) > 7.05
    if not band.any():
        return rows, faces

    hit = np.any(band[faces],axis=1)
    local, inv = np.unique(faces[hit],return_inverse=True)
    subset, tris = rows[local], inv.reshape(-1,3)
    # The raised cornice already has a bevel along its top edge.
    if not (other == 1 and relief):
        # Each miter has a shared edge. Use distance outwards from that edge
        # on either side. Never split the far edge of an adjacent flat face.
        distance = np.abs(u-v)
        distance[~band] = np.maximum(distance[~band], radius)
        subset, tris = cut_band(subset, tris, distance[local], radius, other == 2)
    u, v, h = coords(subset)
    d = np.minimum(np.abs(u-v), radius)
    depth = np.maximum(u,v)
    weight = np.clip(1+depth/.25,0,1)*np.clip((.24-depth)/.048,0,1)
    if not relief:
        weight = np.clip(1-np.abs(depth)/radius,0,1) if other == 2 else weight*(depth < EPS)
    weight *= (h >= lo-EPS) & (h <= hi+EPS)
    if stairs:
        weight *= np.clip((np.abs(h)-7.05)/.52,0,1)
    if other == 2:
        soften_light(subset, h, depth, d, weight, radius)
    else:
        subset[:,9:] *= 1. + .065*(1-d/radius)[:,None]*weight[:,None]

    # Project onto an inscribed quarter circle. The same shift on both axes
    # keeps the brick feet, mortar and backing on the same curve.
    k = .5*(2*radius-d-np.sqrt(2*radius*radius-d*d))*weight
    subset[:,axis] -= side*k
    subset[:,other] -= sign*k
    rows[local] = subset[:len(local)]
    ids = np.r_[local,np.arange(len(rows),len(rows)+len(subset)-len(local))]
    return np.vstack((rows,subset[len(local):])), np.vstack((faces[~hit],ids[tris]))


def round_crown(rows, faces, levels, relief):
    # Only the landing, its two projecting courses, and the summit building.
    bottom, highest = rows[:,1].min(), rows[:,1].max()
    for tier, (low, top, bounds, _) in enumerate(levels[8:14], start=8):
        if highest < low-EPS or bottom > top+EPS:
            continue
        x, z = bounds[1], bounds[3]
        for sx in (-1,1):
            for sz in (-1,1):
                rows, faces = fillet(rows, faces, (0,sx,x), (2,sz,z), low, top, .30, relief)
        if tier in (8,9,13):
            for sign in (-1,1):
                front = sign > 0 and tier != 13
                rows, faces = fillet(rows, faces, (0,sign,x), (1,1,top), -z-.19, z+.19, .14, relief, front)
                rows, faces = fillet(rows, faces, (2,sign,z), (1,1,top), -x-.19, x+.19, .14, relief)
    rows[:,9:] = np.clip(np.rint(rows[:,9:]),0,255)
    return rows, faces
