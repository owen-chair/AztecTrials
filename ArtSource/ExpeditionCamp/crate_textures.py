"""Bake the crate boards and open hessian weave to two 512px camp textures."""
from pathlib import Path
import sys

import numpy as np
from PIL import Image

FILTER = Image.Resampling.LANCZOS
SIZE = 512


def wood(source, output):
    def face(filename, mode):
        with Image.open(source/filename) as image:
            # The crate FBX maps every face into this half of the sheet.
            square = image.crop((0, 0, image.width//2, image.height))
            return np.asarray(square.convert(mode).resize((SIZE, SIZE), FILTER), dtype=np.float32)

    boards = face('Crate_Base_Color.png', 'RGB')
    ao = face('Crate_Mixed_AO.png', 'L') / 255
    normal = face('Crate_Noraml_Map.png', 'RGB')/127.5 - 1
    relief = 1 + .15*normal[:,:,1] - .08*normal[:,:,0]
    lit = boards * ((.84+.16*ao)*relief)[:,:,None]
    Image.fromarray(np.uint8(np.clip(lit, 0, 255))).save(output/'Crate timber.png')


def cloth(source, output):
    size = SIZE*3
    with Image.open(source/'Cloth_BaseColor_Alpha.png') as source_image:
        original = np.asarray(source_image.convert('RGBA').resize((size,size), FILTER), dtype=np.float32)
    with Image.open(source/'Cloth_Mixed_AO.png') as ao_image:
        ao = np.asarray(ao_image.convert('L').resize((size,size), FILTER), dtype=np.float32) / 255

    v, u = (np.arange(size, dtype=np.float32)+.5)/size, (np.arange(size, dtype=np.float32)+.5)/size
    u, v = u[None,:], v[:,None]
    sin = lambda a: np.sin(2*np.pi*a)
    warp = 71*u + .36*sin(2*v+.3*u) + .23*sin(6*v-2*u) + .095*sin(13*v+5*u)
    weft = 76*v + .38*sin(2*u+v) + .20*sin(7*u-3*v) + .09*sin(15*u+4*v)
    bunching = .042*sin(2.8*u+1.5*v)*sin(3.2*v-u)
    warp_width = .248 + bunching + .035*sin(4*v+6*u) + .033*sin(13*u-9*v)
    weft_width = .252 + bunching + .045*sin(5*u-7*v) + .035*sin(8*v+14*u)
    # Build colour and edge coverage separately. Yarns pass over and under at
    # alternate crossings; the original art supplies worn areas and torn hems.
    du = abs(warp - np.rint(warp))
    dv = abs(weft - np.rint(weft))
    warp_yarn = np.clip(.5+(warp_width-du)*21, 0, 1)
    weft_yarn = np.clip(.5+(weft_width-dv)*21, 0, 1)
    coverage = np.maximum(warp_yarn, weft_yarn)
    warp_top = ((np.rint(warp).astype(int)+np.rint(weft).astype(int)) % 2) == 0
    show_warp = (warp_yarn > .5) & ((weft_yarn <= .5) | warp_top)
    radius = np.where(show_warp, du/warp_width, dv/weft_width)
    roundness = np.sqrt(np.maximum(0, 1-np.minimum(radius,1)**2))
    twist = np.where(show_warp, sin(2.1*weft+warp), sin(2.35*warp-weft))
    thread = (.835+.215*roundness+.045*twist) * (.75+.25*ao)
    rgb = (original[:,:,:3]*np.array([1.045,1.065,.92])+np.array([4,4,3]))*thread[:,:,None]
    pixels = np.empty(original.shape, dtype=np.uint8)
    pixels[:,:,:3] = np.clip(rgb,0,255)
    pixels[:,:,3] = original[:,:,3]*coverage
    Image.fromarray(pixels).resize((SIZE,SIZE), FILTER).save(output/'Woven cargo net.png')


if __name__ == '__main__':
    project = Path(sys.argv[1]) if len(sys.argv)>1 else Path(__file__).resolve().parents[2]/'AztecTrials'
    assets = project/'Assets/Models'
    source = assets/'azec/other/crates and barrel'
    output = assets/'Expedition Camp'
    wood(source, output)
    cloth(source, output)
