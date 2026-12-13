"""Unlit palm pigments. The top of the shared atlas holds bark, petioles and fronds."""

import math
import random

import numpy as np
from foliage_atlas import bleed
from PIL import Image, ImageDraw, ImageFilter

ATLAS_SIZE = (2048, 1024)
BARK = (0, 0, 256, 384)
PETIOLE = (256, 0, 96, 384)
FEATHERS = ((352, 0, 832, 192), (352, 192, 832, 192))
FANS = ((1184, 0, 432, 384), (1616, 0, 432, 384))
MARGIN = 6
FAN_ARC = math.radians(77)


def uv(rect, s, t):
    """Atlas coordinates, with s rightward and t downward in the source tile."""
    x, y, w, h = rect
    return (
        (x + MARGIN + s * (w - 2 * MARGIN)) / ATLAS_SIZE[0],
        1 - (y + MARGIN + t * (h - 2 * MARGIN)) / ATLAS_SIZE[1],
    )


def bark(source, width, height):
    base = Image.open(source).convert("L")
    grain = np.asarray(base.resize((width, height), Image.Resampling.LANCZOS), float)
    large = np.asarray(
        base.resize((width, height)).filter(ImageFilter.GaussianBlur(5)), float
    )
    y, x = np.mgrid[0:height, 0:width]
    px = x / width * math.tau
    py = y / height
    noise = np.random.default_rng(697).normal(0, 1.6, (height, width))
    scalar = (grain - large) * 0.40 + noise
    scalar += (
        5 * np.sin(3 * px + py * 6)
        + 3 * np.sin(13 * px + py * 40)
        + 2 * np.sin(47 * px + py * 5)
    )
    # Slightly irregular rows of leaf scars, with interruptions where old bases tore free.
    rng = random.Random(404)
    for row in range(22):
        centre = (row + 0.3 + rng.uniform(-0.18, 0.18)) / 22
        line = centre + 0.0024 * np.sin(2 * px + row) + 0.004 * np.sin(px - row * 0.4)
        distance = py - line
        continuity = 0.35 + 0.65 * np.clip(1.7 * np.sin(2 * px + row * 2) + 1, 0, 1)
        scalar += continuity * (
            15 * np.exp(-((distance / 0.0034) ** 2))
            - 16 * np.exp(-(((distance - 0.006) / 0.005) ** 2))
        )
    return Image.fromarray(
        np.clip(np.array([121, 111, 89]) + scalar[:, :, None], 0, 255).astype(np.uint8)
    ).convert("RGBA")


def feather_span(t):
    # A narrow butt and terminal tip keep transparent coverage outside the blade small.
    return max(
        0.035,
        min(1.0, 0.11 + 4.1 * t, 0.16 + 2.7 * (1 - t))
        * (0.82 + 0.17 * math.sin(math.pi * t)),
    )


def leaf_tissue(source):
    # Keep the pigment freckles and veins from an authored leaf. Removing broad
    # luminance and sampling both sides symmetrically discards its painted light direction.
    original = Image.open(source).convert("RGBA").crop((464, 345, 570, 660))
    gray = original.convert("L")
    highpass = np.asarray(gray, float) - np.asarray(
        gray.filter(ImageFilter.GaussianBlur(9)), float
    )
    return np.where(
        np.asarray(original)[:, :, 3] > 180, np.clip(highpass, -38, 38), 0.0
    )


def sample_tissue(grain, across, along):
    h, w = grain.shape
    return grain[
        np.mod((along * h).astype(int), h), np.mod((across * w).astype(int), w)
    ]


def feather(index, width, height, grain):
    scale = 3
    image = Image.new("RGBA", (width * scale, height * scale))
    draw = ImageDraw.Draw(image)

    def pixel(p):
        return (round(p[0] * width * scale), round((0.5 + p[1] * 0.5) * height * scale))

    rng = random.Random(389 + index * 91)
    colour = np.array(([92, 112, 59], [103, 118, 63])[index])
    count = (37, 27)[index]
    for sign in (-1, 1):
        for k in range(count):
            root = (
                0.045
                + (k + 0.30 * rng.random()) * (0.915 / count)
                + (0.006 if sign == 1 else 0)
            )
            length = feather_span(root) * rng.uniform(0.78, 1.02)
            tip_x = min(0.992, root + rng.uniform(0.045, 0.136) * (1 - 0.32 * root))
            tip_y = sign * length
            sweep = rng.uniform(-0.013, 0.014)
            stroke = (0.027 if index == 0 else 0.039) * rng.uniform(0.78, 1.13)
            centre = []
            widths = []
            for t in np.linspace(0.0, 1.0, 10):
                centre.append(
                    (
                        root + (tip_x - root) * t**1.5 + sweep * math.sin(math.pi * t),
                        tip_y * (0.82 * t + 0.18 * math.sin(t * math.pi * 0.5)),
                    )
                )
                widths.append(
                    stroke * (0.09 + 0.91 * math.sin(math.pi * t**0.87) ** 0.77)
                    if t < 1
                    else 0.0005
                )
            shape = [pixel((x + w * 0.5, y)) for (x, y), w in zip(centre, widths)]
            shape.extend(
                pixel((x - w * 0.5, y))
                for (x, y), w in zip(reversed(centre), reversed(widths))
            )
            tone = colour * rng.uniform(0.82, 1.13) + [
                rng.uniform(0, 7),
                0,
                -rng.uniform(0, 5),
            ]
            draw.polygon(shape, fill=tuple(tone.astype(int)) + (255,))
            draw.line(
                [pixel(p) for p in centre[:-2]],
                fill=tuple((tone + [12, 11, 2]).astype(int)) + (255,),
                width=scale,
            )
            if rng.random() < 0.22:
                draw.line(
                    [pixel(p) for p in centre[-2:]],
                    fill=(145, 129, 76, 255),
                    width=scale,
                )
    draw.polygon(
        [
            pixel((0.003, -0.020)),
            pixel((0.83, -0.012)),
            pixel((0.998, 0)),
            pixel((0.83, 0.014)),
            pixel((0.003, 0.024)),
        ],
        fill=(144, 151, 79, 255),
    )
    array = np.array(image.resize((width, height), Image.Resampling.LANCZOS))
    y, x = np.mgrid[0:height, 0:width]
    texture = sample_tissue(grain, x / width * 11, abs(y / height - 0.5) * 2.8)
    array[:, :, :3] = np.clip(
        array[:, :, :3] + 0.64 * texture[:, :, None], 0, 255
    ).astype(np.uint8)
    return bleed(Image.fromarray(array), 5)


def fan_coords(angle, radius):
    return (
        0.5 + 0.475 * radius * math.sin(angle),
        0.93 - 0.895 * radius * math.cos(angle),
    )


def fan(index, width, height, grain):
    scale = 2
    y, x = np.mgrid[0 : height * scale, 0 : width * scale]
    side = ((x + 0.5) / (width * scale) - 0.5) / 0.475
    forward = (0.93 - (y + 0.5) / (height * scale)) / 0.895
    angle = np.arctan2(side, forward)
    dist = np.hypot(side, forward)
    rng = np.random.default_rng(922 + index)
    count = (27, 33)[index]
    edges = np.linspace(-FAN_ARC, FAN_ARC, count + 1)
    edges[1:-1] += rng.uniform(-0.016, 0.016, count - 1)
    blade = np.searchsorted(edges, angle, side="right").clip(1, count) - 1
    u = np.clip((angle - edges[blade]) / (edges[blade + 1] - edges[blade]), 0.0, 1.0)
    pleat = 1 - abs(2 * u - 1)
    direction = (edges[1:] + edges[:-1]) * 0.5
    blade_len = rng.uniform(0.85, 0.99, count) * (
        1
        - 0.11 * (abs(direction) / FAN_ARC) ** 1.8
        + 0.035 * np.sin(3 * direction + 0.4)
    )
    splits = rng.uniform(0.39, 0.75, count)
    splits[::6] *= 0.59
    reach = blade_len[blade] * (splits[blade] + (1 - splits[blade]) * pleat**0.42)
    inside = (dist < reach) & (abs(angle) < FAN_ARC) & (forward > 0)
    base = np.array(([89, 109, 64], [102, 119, 72])[index])
    # Rib pigment and fibre variation are symmetric across the fold. Directional relief comes from mesh normals.
    veins = 3 * np.cos(2 * math.pi * u * 5 + dist * 1.5) + 2 * np.cos(
        2 * math.pi * u * 16
    )
    tissue = sample_tissue(grain, abs(u - 0.5) * 2.3, dist * 1.8 + blade * 0.21)
    midrib = 13 * np.exp(
        -(((u - 0.5) / (0.045 + 0.055 * (1 - np.minimum(dist, 1)))) ** 2)
    )
    colour = (
        base
        + (
            rng.normal(0, 7, count)[blade]
            + pleat * 7
            + veins * dist
            + midrib
            + 0.72 * tissue
            + rng.normal(0, 1.8, dist.shape)
        )[..., None]
    )
    wear = (
        np.clip((dist / blade_len[blade] - 0.78) * 4.0, 0, 1)
        * rng.uniform(0.1, 0.9, count)[blade]
    )
    colour += wear[..., None] * [26, 6, -10]
    rgb = np.clip(colour, 0, 255).astype(np.uint8)
    alpha = np.where(inside, 255, 0).astype(np.uint8)
    return bleed(
        Image.fromarray(np.dstack((rgb, alpha))).resize(
            (width, height), Image.Resampling.LANCZOS
        ),
        5,
    )


def surface(tree_folder):
    atlas = Image.new("RGBA", ATLAS_SIZE)
    grain = leaf_tissue(tree_folder / "palm1/leaf03.png")
    for rect, make in [
        (BARK, lambda w, h: bark(tree_folder / "palm1/Image_0.001.png", w, h)),
        (PETIOLE, lambda w, h: Image.new("RGBA", (w, h), (130, 137, 76, 255))),
        *[
            (r, lambda w, h, i=i: feather(i, w, h, grain))
            for i, r in enumerate(FEATHERS)
        ],
        *[(r, lambda w, h, i=i: fan(i, w, h, grain)) for i, r in enumerate(FANS)],
    ]:
        x, y, w, h = rect
        tile = make(w - 2 * MARGIN, h - 2 * MARGIN)
        # Duplicate edge texels into the gutter before generating the texture mip chain.
        array = np.pad(
            np.asarray(tile), ((MARGIN, MARGIN), (MARGIN, MARGIN), (0, 0)), mode="edge"
        )
        atlas.paste(Image.fromarray(array), (x, y))
    return atlas
