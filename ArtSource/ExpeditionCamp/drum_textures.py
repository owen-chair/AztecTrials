"""Make the camp's 512-pixel drum paint and alpha-cut net from the original supply artwork."""
from pathlib import Path
import sys

from PIL import Image, ImageChops, ImageOps


def make(project):
    source = project / 'Assets/Models/azec/other/crates and barrel'
    destination = project / 'Assets/Models/Expedition Camp'
    size = (512, 512)
    with Image.open(source / 'Barrel_Base_Color.png') as base, Image.open(source / 'Barrel_Mixed_AO.png') as ao:
        # The relief of the recessed lid and rim is already in the original AO.
        # Keep it in the paint so the in-game material needs one texture sample.
        cavities = ao.convert('L').point(lambda value: 180 + 75*value/255)
        paint = ImageChops.multiply(base.convert('RGB'), ImageOps.colorize(cavities, 'black', 'white'))
        paint.resize(size, Image.Resampling.LANCZOS).save(destination / 'Barrel enamel.png', optimize=True)
    with Image.open(source / 'Cloth2_BaseColor_Alpha.png') as net:
        # Premultiplied resampling keeps the colour of the thin cloth strips at their edges.
        cutout = net.convert('RGBa').resize(size, Image.Resampling.LANCZOS).convert('RGBA')
        cutout.save(destination / 'Camouflage net.png', optimize=True)


if __name__ == '__main__':
    default_project = Path(__file__).resolve().parents[2] / 'AztecTrials'
    make(Path(sys.argv[1]) if len(sys.argv) > 1 else default_project)
