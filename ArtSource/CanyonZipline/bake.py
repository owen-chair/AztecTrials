"""Rebuild the cableway's shared finish and its short, local acquisition tone."""
from pathlib import Path
import wave

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

OUT = Path(__file__).resolve().parents[2] / "AztecTrials/Assets/Models/azec/other/zipline"
rng = np.random.default_rng(1137)
height, half = 512, 128
y, x = np.mgrid[:height, :half]
def noise(sy, sx):
    data = gaussian_filter(rng.normal(size=(height, half)), (sy, sx), mode="wrap")
    return data / max(1e-6, data.std())

# Both strips repeat along the grain. Geometry supplies the paint, grain direction and light.
grain = x + 3.0 * noise(50, 11) + 0.55 * noise(17, 2)
# The grain sweeps around a few knots. Wrap the longitudinal distance for a seamless tile.
knot = np.zeros_like(grain)
for cx, cy, width, length in [(37,136,6,20), (101,383,4,16), (8,292,3,11)]:
    dx, dy = x-cx, (y-cy+height/2) % height-height/2
    radius = np.sqrt((dx/width)**2 + (dy/length)**2)
    grain += 2.2 * dx * np.exp(-radius**2 * .37)
    knot += np.exp(-radius**2*1.4) * (31+13*np.cos(radius*14))
rings = (0.5 + 0.5 * np.cos(grain * 1.28 + 0.8 * noise(60, 7))) ** 6
checks = np.maximum(noise(35, 0.8) - 1.38, 0) * 31
patina = np.clip(.32 + .27 * noise(47,8), 0, 1)
fibres = 207 + 12*noise(66,3.8) + 8*noise(28,13) + 5*noise(1.4,.7) - 27*rings - checks - knot
wood = np.stack((fibres+7-8*patina, fibres+1+4*patina, fibres-5+11*patina), axis=-1)
oxide = np.maximum(noise(9, 3) - .77, 0)
rolled = 216 + 8*noise(29,9) + 7*noise(8,4) + 4*noise(.45,.5) - 11*oxide
steel = np.stack((rolled+3*oxide, rolled+1, rolled+2-3*oxide), axis=-1)
# The R/H strip is a stranded rope. The pattern is periodic along its length and
# filters down to a single graphite line when the canyon is viewed from the temple.
lay = 2*np.pi*(x[:,76:]/52*8 - y[:,76:]/height*12)
wire = 206 + 16*np.cos(lay) - 26*np.maximum(-np.cos(lay),0)**4 + 2*noise(1,1)[:,76:]
steel[:,76:,:] = wire[:,:,None]
Image.fromarray(np.uint8(np.clip(np.concatenate((wood,steel),axis=1),0,255))).save(OUT/"Cableway finish.png")

rate = 24000
t = np.arange(int(.25*rate))/rate
env = np.minimum(t/.012,1) * np.exp(-12*t) * np.clip((.23-t)/.035,0,1)
phase = 2*np.pi*(785*t + 172*(t-(1-np.exp(-t*52))/52))
tone = .71*env*(np.sin(phase) + .18*np.sin(2*phase) + .045*np.sin(3*phase))
with wave.open(str(OUT/"Hook acquired.wav"),"wb") as f:
    f.setparams((1,2,rate,0,"NONE","not compressed"))
    f.writeframes(np.asarray(tone*32767,dtype="<i2").tobytes())
