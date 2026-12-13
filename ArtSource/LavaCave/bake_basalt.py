"""Bake the cave's two repeating rock surfaces and the takeoff's sand-worn stone.

Run with Python, NumPy and Pillow. The resulting colour map is shared by the rock
surfaces; incident sunlight, ambient occlusion and lava bounce are baked in Unity.
"""
from pathlib import Path

import numpy as np
from PIL import Image

ASSETS = Path(__file__).resolve().parents[2] / "AztecTrials" / "Assets"
CAVE = ASSETS / "Models/azec/cave"
SIZE = 512
y, x = np.mgrid[:SIZE, :SIZE] / SIZE
rng = np.random.default_rng(21437)


def field(nx, ny):
    """Continuous periodic noise, including across opposite edges of the tile."""
    values = rng.uniform(-1, 1, (ny, nx))
    gx, gy = x * nx, y * ny
    ix, iy = gx.astype(int), gy.astype(int)
    fx, fy = gx - ix, gy - iy
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    lower = (1 - fx) * values[iy, ix] + fx * values[iy, (ix + 1) % nx]
    upper = (1 - fx) * values[(iy + 1) % ny, ix] + fx * values[(iy + 1) % ny, (ix + 1) % nx]
    return lower * (1 - fy) + upper * fy


def sample(path):
    with Image.open(path) as source:
        return np.asarray(source.convert("RGB").resize((SIZE, SIZE), Image.Resampling.LANCZOS), dtype=float)


def loop_edge(image, axis, width=28):
    """Overlap opposite borders. Use an actual cut through the stone rather than averaging costly fine detail."""
    a = np.swapaxes(image, axis, 1)
    start, tail = a[:, :width], a[:, -width:]
    cost = np.square(start - tail).mean(axis=2)
    cost[:, :3] = cost[:, -3:] = 1e8
    previous = np.zeros(cost.shape, dtype=np.int8)
    best = cost[0].copy()
    for row in range(1, len(cost)):
        pad = np.pad(best, 1, constant_values=1e10)
        neighbours = np.stack((pad[:-2], pad[1:-1], pad[2:]))
        previous[row] = neighbours.argmin(axis=0) - 1
        best = neighbours.min(axis=0) + cost[row]
    seam = np.empty(len(cost), dtype=int)
    seam[-1] = best.argmin()
    for row in range(len(cost) - 1, 0, -1):
        seam[row - 1] = seam[row] + previous[row, seam[row]]
    mix = np.clip((np.arange(width) - seam[:, None] + 1.5) / 3, 0, 1)[:, :, None]
    result = a[:, :-width].copy()
    result[:, :width] = tail * (1 - mix) + start * mix
    return np.swapaxes(result, axis, 1)


def ramp_surface(cooled, weathered):
    """One metre-scaled swatch covers the sill. Joints fork across the fall line,
    while the remainder of the sandy tunnel floor is caught in the low spots."""
    r, s = 11*x - 5.5, 5.35*(1-y) - .75
    low, mid, grit = field(5, 4), field(13, 7), field(49, 27)
    rr = r + .12*mid + .05*grit
    ss = s + .09*mid + .04*grit
    faults = [
        [(-5.5,3.8),(-4.1,3.35),(-3.25,3.26),(-2.4,2.73),(-.75,2.34),(.08,2.41),(1.27,1.86),(2.65,1.65),(3.4,1.81),(5.6,1.28)],
        [(-5.6,.0),(-3.8,.33),(-3.1,.16),(-1.64,.56),(-.76,.51),(.38,.86),(1.81,.73),(2.66,.88),(4.48,.29)],
        [(-2.4,2.73),(-2.8,3.34),(-2.71,3.63),(-3.76,4.76)],
        [(1.27,1.86),(1.04,2.60),(1.2,3.31),(.85,3.83),(.91,4.88)],
        [(-1.64,.56),(-1.40,1.02),(-1.63,1.49),(-1.40,1.81),(-1.46,2.47)],
        [(3.4,1.81),(3.76,2.32),(3.62,2.63),(4.66,3.65),(4.79,4.65)],
    ]
    gap = np.full_like(x, 20)
    for line in faults:
        for (ax, ay), (bx, by) in zip(line, line[1:]):
            dx, dy = bx-ax, by-ay
            t = np.clip(((rr-ax)*dx+(ss-ay)*dy)/(dx*dx+dy*dy),0,1)
            gap = np.minimum(gap, np.hypot(rr-ax-t*dx,ss-ay-t*dy))
    # A plate carries weathered grain across its top and a narrow chipped edge.
    # Use the existing basalt textures so its fractures meet the rock on the nose.
    a = np.asarray(cooled, dtype=float)
    folded = a[(SIZE*(.17*ss+.075*rr+.046*mid)).astype(int)%SIZE,
               (SIZE*(.113*rr-.078*ss+.05*low)).astype(int)%SIZE]
    broad = np.asarray(weathered,dtype=float)
    rock = .48*folded + .52*broad + (7.5*low+3.2*grit)[:,:,None]
    width = np.maximum(.021,.049+.027*mid+.018*grit)
    crevice = np.exp(-(gap/width)**2)
    chipped = np.exp(-((gap-width*1.48)/(.065+.011*mid))**2)
    fissure = np.clip(.81+.25*mid+.26*grit, .42, 1)
    rock = rock*(1-(.74*crevice*fissure)[:,:,None]) + (13*chipped*fissure)[:,:,None]
    sand = sample(ASSETS/'Materials/Environment/Sand008/Sand_008_basecolor.png') * np.array([.73,.73,.79])
    sand += (4.6*grit + 2.4*field(113,61))[:,:,None]
    exposed = s-1.20 + .21*r + .48*low+.24*mid+.08*grit
    dust = np.clip(.54-.67*exposed+.20*chipped-.41*crevice,0,1)
    dust = dust*dust*(3-2*dust)
    combined = rock + (sand-rock)*dust[:,:,None]
    return Image.fromarray(np.uint8(np.clip(combined,0,255)))


def bake():
    basalt = sample(CAVE / "magma_rock.png")
    slate = sample(ASSETS / "Materials/Environment/Slate_Rock_01/Slate_Rock_001_COLOR.jpg")
    weights = np.array([.23, .65, .12])
    grain = basalt @ weights
    slate_grain = np.clip((slate @ weights - np.median(slate @ weights)) / 17, -2, 2)
    large = field(5, 4)
    edges = field(12, 9)
    bend = .34 * field(4, 3) + .105 * edges + .088 * np.sin(2 * np.pi * x)
    phase = 2 * y + bend
    seam = abs((phase + .5) % 1 - .5)
    continuity = np.clip(.55 + .94 * field(6, 5), 0, 1)
    parting = np.exp(-(seam / .039) ** 2) * continuity
    edge_light = np.exp(-(((phase + .52) % 1 - .5) / .033) ** 2) * continuity
    brightness = (87 + .67 * (grain - np.median(grain)) + 7.4 * slate_grain + 8 * large
                  + 4.3 * edges + 4 * np.cos(2 * np.pi * phase) - 21 * parting + 5.5 * edge_light)
    iron = np.clip((basalt[:, :, 0] - basalt[:, :, 2] - 9) * .19, -1, 8) + 2.8 * large
    rgb = np.stack((brightness + iron + 1, brightness, brightness - .67 * iron - 2), axis=-1)
    output = CAVE / "Lava Cave" / "Weathered basalt.png"
    output.parent.mkdir(parents=True, exist_ok=True)
    weathered = Image.fromarray(np.uint8(np.clip(rgb, 0, 255)))
    weathered.save(output, optimize=True)

    folds = sample(Path(__file__).with_name("Cooled lava source.png"))
    folds = loop_edge(loop_edge(folds, 1), 0)
    cooled = Image.fromarray(np.uint8(np.clip(folds, 0, 255))).resize((SIZE, SIZE), Image.Resampling.LANCZOS)
    layers = Image.new("RGB", (SIZE * 3, SIZE))
    layers.paste(weathered, (0, 0))
    layers.paste(cooled, (SIZE, 0))
    layers.paste(ramp_surface(cooled, weathered), (SIZE * 2, 0))
    layers.save(output.with_name("Basalt layers.png"), optimize=True)


if __name__ == "__main__":
    bake()

