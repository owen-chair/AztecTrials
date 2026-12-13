"""Final outdoor lighting pass on the fresh bank and rapids exports.

Run after bake_cliffs.py and bake_rapids.py. Requires numpy and embreex.
The inputs are the raw geometry bakes, never a previous evening pass. After
changing the ridge refit the treeline and export the two canopy bakes in Unity.
"""
import argparse
from pathlib import Path

import numpy as np
from embreex.mesh_construction import TriangleMesh
from embreex.rtcore_scene import EmbreeScene


PROJECT = Path(__file__).resolve().parents[2] / "AztecTrials"
CLIFFS = PROJECT / "Assets/Models/azec/Canyon Escarpments"
RIVER = PROJECT / "Assets/Models/azec/Canyon Rapids"
SUN = np.array([-.9366116, .31895933, -.14499526])
UP = np.array([0., 1., 0.])


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


def smooth(a, b, v):
    f = np.clip((v-a)/(b-a), 0., 1.)
    return f*f*(3-2*f)


def rim(p):
    x, y, z = p.T
    # Follow the bend in the entire zipline bank. These are surveyed heights
    # of the *old* cap, smoothed over several outcrops, not tile boundaries.
    q = x - .68*(z-960.)
    old = np.interp(q, [-660,-490,-340,-285,-248,-202,-98,10,60,180,370,430,490,600],
                       [ 195, 193, 192, 191, 198, 210,213,212,200,200,198,207,219,219])
    cap = 157.5 + 1.9*np.sin(.026*q+.68) + 1.25*np.cos(.055*q)
    # At the approach hold the actual soil, launch bearings and headroom
    # still. Compress only the exposed crown there. Keep the waterline fixed
    # everywhere, including the collision surface and all three render LODs.
    distance = np.hypot((x+27.)/35., (z-850.)/32.)
    gate = 1. - smooth(.88, 1.86, distance)
    hinge = 73. + gate*87.
    crest = cap + gate*(166. - cap)
    return y - np.maximum(0., y-hinge) * (old-crest)/(old-hinge)


def approach(p):
    # Continue across the separate spur behind the loading area. Leave the
    # ascent, driveable surface, plant sockets and the lower cliff undisturbed.
    x, y, z = p.T
    blend = smooth(730., 805., z) * smooth(-64., -23., x)
    return y - .824 * blend * np.maximum(0., y-160.)


def sculpt(p, normals, profile):
    old = p.copy()
    p[:, 1] = profile(old)
    # Inverse transpose of the warp, including the slope of the crest. Use
    # common world coordinates so locked boundaries remain identical in all LODs.
    gradient = np.stack([(profile(old+axis)-profile(old-axis))/.20 for axis in .10*np.eye(3)], axis=1)
    n = normals.astype(float)
    n -= (gradient-UP) * (n[:, 1]/gradient[:, 1])[:, None]
    affected = p[:,1] != old[:,1]
    normals[affected] = unit(n[affected])


class Bake:
    def __init__(self, path):
        self.data = bytearray(path.read_bytes())
        self.pos = 0

    def read(self, dtype, n, columns=1):
        a = np.frombuffer(self.data, dtype, count=n*columns, offset=self.pos)
        self.pos += a.nbytes
        return a.reshape(n, columns) if columns > 1 else a

    def integer(self):
        return int(self.read("<i4", 1)[0])

    def check(self):
        if self.pos != len(self.data):
            raise ValueError("Unexpected trailing mesh data")


def cliffs(stream, profile=None):
    version = stream.integer()
    if version not in (3,5):
        raise ValueError("Unexpected cliff format")
    for _ in range(stream.integer()):
        stream.read("<i4", 2)
        origin = stream.read("<f4", 3)
        for lod in range(3):
            nv, count, solid = stream.read("<i4", 3)
            v = stream.read("<f4", nv, 3)
            n = stream.read("<f4", nv, 3)
            c = stream.read("u1", nv, 4)
            tri = stream.read("<i4", count)[:solid].reshape(-1,3)
            if lod == 1:
                if version == 5:
                    # The upper approach has its own continuous collision mesh.
                    cv, ci = stream.read("<i4", 2)
                    collider = stream.read("<f4", cv, 3)
                    stream.read("<i4", ci)
                    if profile:
                        original = (collider+origin).astype(float)
                        heights = profile(original)
                        moved = heights != original[:,1]
                        collider[moved,1] = np.round(heights[moved]*4096)/4096 - origin[1]
                else:
                    stream.read("<i4", stream.integer())
            if profile:
                p = (v+origin).astype(float)
                sculpt(p, n, profile)
                moved = (p[:,1] != v[:,1]+origin[1])
                v[moved, 1] = np.round(p[moved, 1] * 4096) / 4096 - origin[1]
            yield lod, v+origin, n, c, tri
        if version == 5:
            roots = stream.read("<f4", stream.integer(), 6)[:, :3]+origin
            if profile and np.any(profile(roots) != roots[:,1]):
                raise ValueError("Crest shift would move a planted road edge")
    stream.check()


def channel(stream):
    if stream.data[:4] != b"RPD1":
        raise ValueError("Unexpected river data")
    stream.pos = 4

    def read():
        nv, count = stream.read("<i4", 2)
        v = stream.read("<f4", nv, 3)
        stream.read("<f4", nv, 4)
        c = stream.read("u1", nv, 4)
        tri = stream.read("<u2", count).reshape(-1,3)
        return v, c, tri

    v, c, _ = read()
    if (c[:, 3] != 255).any():
        raise ValueError("Already lit. Supply fresh exports or the cached source directory.")
    surface = v*3.1777334 + [-325.65, 49.847, 1339.8], c
    rocks = []
    for _ in range(stream.integer()):
        stream.integer()
        origin = stream.read("<f4", 3)
        for lod in range(3):
            v, c, tri = read()
            solid = tri[c[tri[:, 0], 3] >= 128]
            rocks.append((lod, v+origin, c, solid))
    stream.check()
    return surface, rocks


class Lighting:
    def __init__(self, geometry):
        self.scene = EmbreeScene()
        self.solid = TriangleMesh(self.scene, np.ascontiguousarray(geometry, dtype="f4"))

    def trace(self, point, ray):
        return self.scene.run(np.ascontiguousarray(point, dtype="f4"),
                              np.ascontiguousarray(np.broadcast_to(ray, point.shape), dtype="f4"),
                              query="DISTANCE")

    def direct(self, point):
        # Sample the sun with a small penumbra at large separation.
        u = unit(np.cross(SUN, UP))
        v = np.cross(u, SUN)
        rays = [SUN] + [unit(SUN + .019*(u*np.cos(a) + v*np.sin(a))) for a in np.arange(6)*np.pi/3]
        return np.mean([self.trace(point, ray) > 2000 for ray in rays], axis=0)

    def sky(self, point, normal, samples):
        # Cosine-weighted hemisphere. Separate tight contact occlusion from the
        # much larger loss of open sky at the floor of the gorge.
        axis = np.where((np.abs(normal[:,1]) > .92)[:,None], [0,0,1], UP)
        tangent = unit(np.cross(normal, axis))
        bitangent = np.cross(normal, tangent)
        near = np.zeros(len(point))
        sky = np.zeros(len(point))
        for i in range(samples):
            t = (i+.5)/samples
            a = i*2.39996323
            d = normal*np.sqrt(t) + np.sqrt(1-t)*(np.cos(a)*tangent + np.sin(a)*bitangent)
            distance = self.trace(point, d)
            near += smooth(.1, 6., distance)
            sky += smooth(3., 114., distance) * np.clip(d[:,1]*1.4+.15, 0, 1)
        return near/samples, sky/samples


def shade_cliffs(light, tiles):
    # The source encodes broad daylight and local stone pigment together.
    # Recover its mineral variation before replacing the old sun direction.
    for _, p, n, colors, _ in tiles:
        source = colors[:, :3]/255.
        old = (.52 + .46*np.clip((n @ [-.81,.50,-.30]+.12)/1.12, 0, 1))[:,None]
        pigment = np.clip(source / old, .42, 1.23)
        point = p+n*1.05
        direct = light.direct(point) * np.clip(n @ SUN, 0, 1)
        ao, sky = light.sky(point, n, 22)
        toe = 1-smooth(57, 97, p[:,1])
        # Reflected skylight cools the shade, with a small turquoise return
        # from the water. Preserve occlusion beneath shelves and garden pockets.
        ambient = (.236+.26*sky**.65+.08*np.clip(n[:,1],0,1)) * (.54+.46*ao)
        irradiance = ambient[:,None]*[.85,.96,1.12]
        irradiance += (toe*ao)[:,None]*[.032,.085,.115]
        irradiance += (direct**.74)[:,None]*[.656,.491,.313]
        colors[:,:3] = np.clip(np.rint(255*pigment*irradiance),0,255)


def shade_river(light, surface, patches):
    p, colors = surface
    up = np.broadcast_to(UP, p.shape)
    point = p + .24*up
    ao, sky = light.sky(point, up, 96)
    sun = light.direct(point)
    # Spare alpha holds lighting only. The water remains fully opaque.
    ambient = smooth(.18,.82,sky) * (.44+.56*ao)
    colors[:,3] = np.rint(255*(.70*ambient+.30*sun))
    print("Water sky, sun, light", sky.mean(),sun.mean(),np.percentile(colors[:,3],[5,25,50,75,95]))
    for _, p, c, tri in patches:
        face = unit(np.cross(p[tri[:,1]]-p[tri[:,0]],p[tri[:,2]]-p[tri[:,0]]))
        n = np.zeros_like(p)
        for j in range(3):
            np.add.at(n, tri[:,j], face)
        n = unit(n)
        stone = c[:,3] >= 128
        n[~stone] = UP
        point = p + .28*n
        ao, sky = light.sky(point, n, 24)
        sun = light.direct(point)
        value = (.50 + .55*sky) * (.67+.33*ao)
        gain = value[:,None]*[.88,1.,1.15] + sun[:,None]*[.62,.45,.20]
        gain[~stone] *= 1.24
        c[:,:3] = np.clip(np.rint(c[:,:3]*gain),0,255)


def build(source):
    outputs = [CLIFFS/"Temple bank.escarpment", CLIFFS/"Zipline bank.escarpment",
               RIVER/"Canyon river.canyonriver", CLIFFS/"Upper ascent.escarpment"]
    bakes = [Bake(source/path.name if source else path) for path in outputs]
    surface, rocks = channel(bakes[2])
    walls = list(cliffs(bakes[0])) + list(cliffs(bakes[1], rim))
    shoulder = list(cliffs(bakes[3], approach))
    geometry = np.concatenate([p[tri] for lod,p,*_,tri in walls+shoulder+rocks if lod == 0])
    light = Lighting(geometry)
    shade_cliffs(light, walls)
    # Fade into the existing ascent lighting only at the canyon end.
    for tile in shoulder:
        _, p, _, c, _ = tile
        factor = smooth(795., 843., p[:,2]) * smooth(-95., -38., p[:,0])
        if np.any(factor):
            old = c[:,:3].copy()
            shade_cliffs(light, [tile])
            c[:,:3] = np.rint(old*(1-factor[:,None])+c[:,:3]*factor[:,None])
    shade_river(light, surface, rocks)
    for path, stream in zip(outputs, bakes):
        staged = path.with_suffix(".writing")
        staged.write_bytes(stream.data)
        staged.replace(path)
        print("Lit",path.name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, help="Folder with copies of the four raw exports")
    build(parser.parse_args().source)

