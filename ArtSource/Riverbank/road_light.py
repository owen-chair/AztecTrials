"""Regenerate the road's sunlight mask from the exported Aztec scene, outside Unity.

python ArtSource/Riverbank/road_light.py AztecTrials
Dependencies: numpy, Pillow, scipy and moderngl (OpenGL 3.3). The game only uses the section PNGs.
"""
import json
import math
import struct
import sys
from pathlib import Path

import moderngl as gl
import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt, gaussian_filter


SECTION_SIZE = 1024
METRES_PER_TEXEL = 336.0 / SECTION_SIZE
DEPTH_SIZE = (3072, 6144)
OUTPUT = "Assets/Models/azec/lower terrain/Jungle River/Road canopy.png"
DETAIL = "Assets/Models/azec/lower terrain/Jungle River/Leaf penumbra.png"

GEOMETRY = """#version 330
in vec3 position;
in vec2 uv;
in vec4 row_x, row_y, row_z;
uniform vec4 rect;
uniform vec2 shear, height_range;
out vec2 atlas;
out float world_y;
void main() {
    vec4 p = vec4(position, 1.);
    vec3 world = vec3(dot(row_x,p), dot(row_y,p), dot(row_z,p));
    vec2 screen = (world.xz - shear * world.y - rect.xy) / (rect.zw - rect.xy);
    gl_Position = vec4(screen * 2. - 1., 1. - 2. * (world.y-height_range.x)/height_range.y, 1.);
    atlas = uv;
    world_y = world.y;
}
"""
CUTOUT = """#version 330
in vec2 atlas;
in float world_y;
uniform sampler2D leaf;
uniform float cutoff;
uniform int plant, leaves_only;
out vec2 optical_depth;
void main() {
    float coverage = cutoff>0. ? texture(leaf,atlas).r : 1.;
    if (coverage<cutoff) discard;
    // The tree and palm atlases also contain trunks, branches and petioles.
    bool wood = (plant==1 && atlas.x < .25 && atlas.y > .75) ||
                (plant==2 && atlas.x < 352./2048. && atlas.y > 1.-384./1024.);
    bool is_leaf = plant!=0 && !wood;
    if (is_leaf != (leaves_only!=0)) discard;
    float layers = coverage * (plant==3 ? .78 : 1.);
    optical_depth = is_leaf ? vec2(layers,world_y*layers) : vec2(0.);
}
"""
FULLSCREEN = """#version 330
out vec2 uv;
void main() {
    uv = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
    gl_Position = vec4(uv*2.-1.,0.,1.);
}
"""
GATHER = """#version 330
in vec2 uv;
out vec2 result;
uniform sampler2D receivers, blockers, layers;
uniform vec4 road_rect, light_rect;
uniform vec2 height_range, shear;
uniform float source_radius, weight;
float elevation(float d) { return height_range.x + (1.-d)*height_range.y; }
void main() {
    float receiver = texture(receivers,uv).r;
    if (receiver >= .999999) { result = vec2(0.); return; }
    float y = elevation(receiver);
    vec2 p = mix(road_rect.xy,road_rect.zw,uv) - shear*y;
    vec2 st = (p-light_rect.xy)/(light_rect.zw-light_rect.xy);
    float blocker = elevation(texture(blockers,st).r);
    vec2 canopy = texture(layers,st).rg;
    if (canopy.x>.05) blocker = max(blocker, canopy.y/canopy.x);
    // Penumbra expands with the gap between leaf and dirt. Grounded objects stay crisp.
    float radius = clamp(max(0.,blocker-y) * source_radius, .12, 1.05);
    vec2 step_uv = radius/(light_rect.zw-light_rect.xy);
    float bias = clamp(.22 + .72 * fwidth(y), .22, .72);
    float visibility = 0.;
    float foliage_coverage = 0.;
    for (int k=0; k<13; k++) {
        float angle = float(k)*2.399963, r = sqrt((float(k)+.25)/13.);
        vec2 sample_uv = st + vec2(cos(angle),sin(angle))*r*step_uv;
        float surface = elevation(texture(blockers,sample_uv).r);
        float foliage = texture(layers,sample_uv).r;
        // A single leaf spray passes considerably more light than several crowns
        // layered along the same ray. Rock, tent cloth and trunks are opaque.
        float hard_light = smoothstep(-.09,.09,y+bias-surface);
        visibility += exp(-.36*foliage) * hard_light;
        foliage_coverage += smoothstep(.0,1.15,foliage) * hard_light;
    }
    result = weight * vec2(visibility,foliage_coverage) / 13.;
}
"""


def records(path):
    """Each mesh/material batch has one vertex/index buffer and a list of transforms."""
    with path.open("rb") as src:
        def ints(n):
            return struct.unpack("<" + "i"*n, src.read(4*n))

        def array(dtype, n):
            return np.frombuffer(src.read(4*n), dtype)

        if src.read(4) != b"RDC1":
            raise ValueError("Unsupported road geometry export")
        for _ in range(ints(1)[0]):
            label = src.read(ints(1)[0]).decode("utf-8")
            cutoff, receiver, nv, ni, count = struct.unpack("<fiiii", src.read(20))
            vertices = array("<f4", nv*5).reshape(-1,5)
            indices = array("<u4", ni)
            transforms = array("<f4", count*12).reshape(-1,3,4)
            if ni:
                yield label, cutoff, receiver, vertices, indices, transforms
        if src.read(1):
            raise ValueError("Unexpected trailing geometry data")


def leaf_penumbra(project):
    """A metre-scale spray of individual blades, filtered to survive mipmapping."""
    size = 512
    rng = np.random.default_rng(95171)
    rng_range = rng.uniform
    with Image.open(project/"Assets/Models/azec/trees/riverbank/Bank Foliage.png") as atlas:
        alpha = atlas.getchannel("A")
        # The cells hold single specimens. A whole crown card here produces a
        # blunt double-lobed stamp once its internal leaflets reach the mip limit.
        blades = [alpha.crop((x+10, y+10, x+502, y+438))
                  for x, y in ((0,0), (512,448), (1024,0))]
    leaf_shadow = Image.new("L",(3*size,3*size))
    twigs = ImageDraw.Draw(leaf_shadow)
    for _ in range(61):
        root = rng_range(size,2*size,2)
        theta, span, bend = rng_range(-math.pi,math.pi), rng_range(47,105), rng_range(-.8,.8)
        count = int(rng.integers(7,14))
        blade = blades[rng.choice(3, p=(.51,.34,.15))]
        mature = rng_range(17,30)
        aspect = rng_range(.26,.53)
        side = rng.choice((-1,1))
        previous = root
        for k in range(count):
            t = (k+1)/count
            angle = theta + bend*t
            tip = previous + span/count*np.array([math.cos(angle),math.sin(angle)])
            twigs.line((tuple(previous),tuple(tip)),fill=183,width=max(1,round(2.4*(1-t))))
            heading = angle + side*(-1 if k%2 else 1)*rng_range(.62,1.32)
            length = mature*rng_range(.80,1.16)*(1-.36*t)
            width = max(3,length*aspect*rng_range(.84,1.18))
            leaf = blade.resize((round(width),round(length)),Image.Resampling.LANCZOS)
            leaf = leaf.rotate(-90-math.degrees(heading),Image.Resampling.BICUBIC,expand=True)
            centre = tip + .45*length*np.array([math.cos(heading),math.sin(heading)])
            xy = tuple(np.rint(centre - .5*np.array(leaf.size)).astype(int))
            leaf_shadow.paste(255,xy,leaf)
            previous = tip
    # Wrap whole branches at the edges, then remove broad light/dark variation.
    # The sun visibility from the placed geometry supplies that larger pattern.
    shadow = np.array(leaf_shadow,dtype=np.float32).reshape(3,size,3,size).max(axis=(0,2))/255
    soft = .66*gaussian_filter(shadow,1.15,mode="wrap") + .34*gaussian_filter(shadow,2.7,mode="wrap")
    detail = np.clip(.50+.94*(gaussian_filter(soft,11,mode="wrap")-soft),0,1)
    return Image.fromarray(np.rint(detail*255).astype(np.uint8))


def render(project):
    work = project/"Library/RoadCanopy"
    data = json.loads((work/"scene.json").read_text(encoding="utf-8-sig"))
    if not data.get("sections"):
        raise ValueError("Export the placed canopy again to include the terrain section bounds.")
    sections = np.array([[rect[axis] for axis in "xyzw"] for rect in data["sections"]])
    centres = (sections[:, :2] + sections[:, 2:]) * .5 / METRES_PER_TEXEL
    centres = np.rint(centres / 12).astype(int) * 12
    lengths = (sections[:, 2:] - sections[:, :2]).max(axis=1) + 16
    radii = np.maximum(SECTION_SIZE // 2, np.ceil(lengths / (2 * METRES_PER_TEXEL)).astype(int))
    starts, ends = centres - radii[:, None], centres + radii[:, None]
    origin, limit = starts.min(axis=0), ends.max(axis=0)
    bounds = tuple(np.r_[origin, limit] * METRES_PER_TEXEL)
    size = tuple(map(int, limit - origin))
    sun = np.array([data["sun"][k] for k in "xyz"])
    ctx = gl.create_standalone_context(require=330)
    geometry = ctx.program(vertex_shader=GEOMETRY, fragment_shader=CUTOUT)
    gather = ctx.program(vertex_shader=FULLSCREEN, fragment_shader=GATHER)
    quad = ctx.vertex_array(gather, [])
    white = ctx.texture((1,1), 1, b"\xff")
    masks = {"": white}
    batches, road_vertices, heights = [], [], []
    for label, cutoff, road, vertices, indices, transforms in records(work/"geometry.bin"):
        if label not in masks:
            with Image.open(project/label) as source:
                alpha = source.convert("L") if label in data["luminanceMasks"] else source.convert("RGBA").getchannel("A")
                alpha = alpha.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                masks[label] = ctx.texture(alpha.size,1,alpha.tobytes())
            masks[label].build_mipmaps()
            masks[label].filter = gl.LINEAR_MIPMAP_LINEAR, gl.LINEAR
        vao = ctx.vertex_array(geometry, [
            (ctx.buffer(vertices), "3f 2f", "position", "uv"),
            (ctx.buffer(transforms), "4f 4f 4f /i", "row_x", "row_y", "row_z")
        ], ctx.buffer(indices))
        plant = {"Tree 1 Atlas.png":1, "Palm Atlas.png":2, "Bank Foliage.png":3}.get(Path(label).name,0)
        batches.append((vao, len(transforms), road, masks[label], cutoff, plant))
        # Use the transformed local box for conservative near/far depth bounds.
        lo, hi = vertices[:,:3].min(axis=0), vertices[:,:3].max(axis=0)
        corners = np.array([[x,y,z,1.] for x in [lo[0],hi[0]] for y in [lo[1],hi[1]] for z in [lo[2],hi[2]]])
        h = transforms[:,1,:] @ corners.T
        heights.extend([h.min(), h.max()])
        if road:
            for matrix in transforms:
                road_vertices.append(vertices[:,:3] @ matrix[:,:3].T + matrix[:,3])
    road = np.vstack(road_vertices)
    height_range = (min(heights)-2., max(heights)-min(heights)+4.)
    for program in [geometry, gather]:
        program["height_range"].value = height_range
    geometry["leaf"].value = 0
    gather["receivers"].value, gather["blockers"].value, gather["layers"].value = 0, 1, 2
    gather["road_rect"].value = bounds

    def depth_target(size, colors=()):
        tex = ctx.depth_texture(size)
        tex.compare_func = ""
        tex.filter = gl.NEAREST, gl.NEAREST
        tex.repeat_x = tex.repeat_y = False
        return tex, ctx.framebuffer(colors, depth_attachment=tex)

    receivers, ground_fbo = depth_target(size)
    layers = ctx.texture(DEPTH_SIZE,2,dtype="f2")
    layers.repeat_x = layers.repeat_y = False
    layers.filter = gl.LINEAR, gl.LINEAR
    blockers, shadow_fbo = depth_target(DEPTH_SIZE,[layers])
    total = ctx.texture(size, 2, dtype="f2")
    sum_fbo = ctx.framebuffer([total])
    sum_fbo.clear()
    ctx.depth_func = "<="
    ctx.blend_func = gl.ONE, gl.ONE

    def draw_depth(target, rect, shear, ground_only):
        target.use()
        target.clear(depth=1.)
        ctx.enable_only(gl.DEPTH_TEST)
        geometry["rect"].value, geometry["shear"].value = rect, shear
        for leaf_pass in range(1 if ground_only else 2):
            target.depth_mask = leaf_pass==0
            if leaf_pass:
                ctx.enable_only(gl.DEPTH_TEST | gl.BLEND)
            geometry["leaves_only"].value = leaf_pass
            for vao, count, is_ground, alpha, cutoff, plant in batches:
                if (ground_only and not is_ground) or (leaf_pass and not plant):
                    continue
                alpha.use(0)
                geometry["cutoff"].value, geometry["plant"].value = cutoff, plant
                vao.render(instances=count)
        target.depth_mask = True

    draw_depth(ground_fbo, bounds, (0.,0.), True)
    inside = np.frombuffer(receivers.read(),np.float32).reshape(size[::-1]) < .999999
    direct = sun[[0,2]]/sun[1]
    # Most energy follows the same sun as the foliage. The softer skylight reaches
    # into overlapping crowns and gives their interiors a gradient on the ground.
    directions = [(direct, .42, .012), (direct+[.011,-.008], .18, .016), (direct+[-.012,.009], .18, .016)]
    for azimuth, slope, share in [(18,.75,.05),(92,.65,.04),(167,.85,.04),(235,.66,.04),(310,.8,.03),(0,.08,.02)]:
        phi = math.radians(azimuth)
        directions.append((slope*np.array([math.cos(phi),math.sin(phi)]),share,.045))
    for shear, weight, radius in directions:
        projected = road[:,[0,2]] - road[:,1,None]*shear
        rect = (*tuple(projected.min(axis=0)-2.), *tuple(projected.max(axis=0)+2.))
        draw_depth(shadow_fbo, rect, shear, False)
        sum_fbo.use()
        ctx.enable_only(gl.BLEND)
        receivers.use(0)
        blockers.use(1)
        layers.use(2)
        gather["light_rect"].value, gather["shear"].value = rect, shear
        gather["weight"].value, gather["source_radius"].value = weight, radius
        quad.render(vertices=3)
    raw = np.frombuffer(total.read(), np.float16).reshape(*size[::-1],2).astype(np.float32)
    # Flood values a few texels beyond the mesh boundary for bilinear filtering and
    # mip levels at joins. The remaining unused atlas area is uniformly sunlit.
    dist, nearest = distance_transform_edt(~inside, return_indices=True)
    edge = (~inside) & (dist <= 18)
    raw[edge] = raw[nearest[0][edge], nearest[1][edge]]
    raw[~inside & ~edge] = (1.,0.)
    raw = gaussian_filter(raw, sigma=(.48,.48,0))
    for number, (start, end) in enumerate(zip(starts, ends), 1):
        left, bottom = start - origin
        right, top = end - origin
        tile = raw[bottom:top, left:right][::-1]
        channels = np.rint(np.clip(tile, 0, 1) * 255).astype(np.uint8)
        image = Image.merge("RGB", (Image.fromarray(channels[:, :, 0]), Image.fromarray(channels[:, :, 1]),
                                    Image.new("L", channels.shape[1::-1])))
        if image.width != SECTION_SIZE:
            image = image.resize((SECTION_SIZE, SECTION_SIZE), Image.Resampling.LANCZOS)
        out = project/OUTPUT
        if number > 1:
            out = out.with_name(f"{out.stem} {number}.png")
        temporary = work/out.name
        image.save(temporary, optimize=True)
        temporary.replace(out)
        rect = np.r_[start, end] * METRES_PER_TEXEL
        data["sections"][number - 1] = dict(zip("xyzw", map(float, rect)))
        print(f"{out.name}: {image.width} x {image.height}, {(rect[2]-rect[0])/image.width:.3f} m per texel")
    leaf_penumbra(project).save(project/DETAIL, optimize=True)
    (work/"built.json").write_text(json.dumps(data))
    print(f"{inside.sum():,} terrain texels, {len(batches)} geometry batches")


if __name__ == "__main__":
    render(Path(sys.argv[1] if len(sys.argv)>1 else "AztecTrials").resolve())

