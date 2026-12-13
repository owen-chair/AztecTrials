"""Build the outdoor foliage deep shadow map from AztecRoadLightExport.ExportEvening.

Run python ArtSource/Riverbank/evening_canopy.py AztecTrials with the road_light dependencies.
Four depths per texel describe sunlight at any height, including above the terrain and within crowns.
"""
import json
import math
import sys
from pathlib import Path

import moderngl as gl
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

from road_light import GEOMETRY, records


DEPTH = """#version 330
in vec2 atlas;
in float world_y;
uniform sampler2D leaf;
uniform float cutoff;
uniform int plant;
void main() {
    if (cutoff <= 0.) return;
    float alpha = texture(leaf, atlas).r;
    if (alpha < cutoff) discard;
    bool wood = (plant == 1 && atlas.x < .25 && atlas.y > .75) ||
                (plant == 2 && atlas.x < 352./2048. && atlas.y > 1.-384./1024.);
    if (wood || plant == 0) return;
    // Translucent leaf layers extinguish successive rays. A single spray passes
    // more sunlight than a stack of overlapping crowns; wood is opaque.
    vec3 p = fract(vec3(floor(gl_FragCoord.xy), floor(world_y*12.)) * vec3(.1031,.1030,.0973));
    p += dot(p, p.yzx+33.33);
    if (fract((p.x+p.y)*p.z) > alpha*(plant==3 ? .42 : .60)) discard;
}
"""


def build(project):
    work = project/"Library/RoadCanopy/Outdoor"
    info = json.loads((work/"scene.json").read_text(encoding="utf-8-sig"))
    sun = np.array([info["sun"][k] for k in "xyz"])
    slope = sun[[0,2]]/sun[1]
    ctx = gl.create_standalone_context(require=330)
    program = ctx.program(vertex_shader=GEOMETRY, fragment_shader=DEPTH)
    textures = {"": ctx.texture((1,1),1,b"\xff")}
    batches, region = [], []
    for label, cutoff, terrain, vertices, indices, transforms in records(work/"geometry.bin"):
        if label not in textures:
            with Image.open(project/label) as im:
                mask = im.convert("L") if label in info["luminanceMasks"] else im.convert("RGBA").getchannel("A")
                textures[label] = ctx.texture(mask.size,1,mask.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes())
            textures[label].build_mipmaps()
            textures[label].filter = gl.LINEAR_MIPMAP_LINEAR, gl.LINEAR
        vao = ctx.vertex_array(program, [
            (ctx.buffer(vertices),"3f 2f","position","uv"),
            (ctx.buffer(transforms),"4f 4f 4f /i","row_x","row_y","row_z")],ctx.buffer(indices))
        plant = {"Tree 1 Atlas.png":1,"Palm Atlas.png":2,"Bank Foliage.png":3}.get(Path(label).name,0)
        batches.append((vao,len(transforms),textures[label],cutoff,plant))
        if plant or terrain:
            lo,hi = vertices[:,:3].min(axis=0),vertices[:,:3].max(axis=0)
            box = np.array([[x,y,z,1.] for x in (lo[0],hi[0]) for y in (lo[1],hi[1]) for z in (lo[2],hi[2])])
            region.append((transforms @ box.T).transpose(0,2,1).reshape(-1,3))
    points = np.concatenate(region)
    projected = points[:,[0,2]] - points[:,1,None]*slope
    bounds = np.r_[np.floor((projected.min(axis=0)-8)/8)*8, np.ceil((projected.max(axis=0)+8)/8)*8]
    ymin = math.floor((points[:,1].min()-6)/4)*4
    span = math.ceil((points[:,1].max()+6-ymin)/4)*4
    # A roughly metre-wide footprint covers several individual leaves. The crown
    # and frond normals supply finer detail at close range.
    width,height = (2**np.clip(np.rint(np.log2(bounds[2:]-bounds[:2])),8,10)).astype(int)
    program["height_range"].value = (ymin,span)
    program["shear"].value = tuple(slope)
    program["leaf"].value = 0
    # Work in strips so supersampling does not need a full-size high resolution depth buffer.
    strip, samples = 64, 4
    depth = ctx.depth_texture((width*samples,strip*samples))
    framebuffer = ctx.framebuffer(depth_attachment=depth)
    ctx.enable_only(gl.DEPTH_TEST)
    ctx.depth_func = "<="
    result = np.empty((height,width,4),np.float32)
    ranks = [1,5,10,14]
    for y in range(0,height,strip):
        z0,z1 = bounds[1]+np.array([y,y+strip])*(bounds[3]-bounds[1])/height
        program["rect"].value = (bounds[0],z0,bounds[2],z1)
        framebuffer.use()
        framebuffer.clear(depth=1.)
        for vao,count,texture,cutoff,plant in batches:
            texture.use(0)
            program["cutoff"].value,program["plant"].value = cutoff,plant
            vao.render(instances=count)
        elevations = 1-np.frombuffer(depth.read(),np.float32).reshape(strip,samples,width,samples)
        rays = elevations.transpose(0,2,1,3).reshape(strip,width,samples*samples)
        result[y:y+strip] = np.partition(rays,ranks,axis=2)[:,:,ranks]
    # Filter each ordered depth separately; colour mipmapping remains well behaved at distance.
    result = gaussian_filter(result,(.54,.54,0))
    out = project/"Assets/Models/azec/lower terrain/Jungle River/Evening canopy.png"
    Image.fromarray(np.rint(255*result[::-1]).astype(np.uint8)).save(out)
    vec = lambda xs: dict(zip("xyzw",map(float,xs)))
    setup = {"mapST":vec([*(1/(bounds[2:]-bounds[:2])),*(-bounds[:2]/(bounds[2:]-bounds[:2]))]),
             "height":vec([ymin,span,*slope])}
    (work/"built.json").write_text(json.dumps(setup,indent=2))
    print(f"{width} x {height}; height {ymin} to {ymin+span}; {sum(b[1] for b in batches)} placements")


if __name__ == "__main__":
    build(Path(sys.argv[1]).resolve())
