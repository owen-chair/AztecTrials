"""Authored bank-edge clumps. Roots are at grade and +Z points down the bank."""

import math

import numpy as np
from bank_forms import Plant
from bank_leaves import ARUM, FERN, PEPPER

FRINGE = ("Lip fern", "Trailing pepper")


def fringe(index, masks):
    plant = Plant(7306 + index, masks)
    rng = plant.rng
    if index == 0:
        # Unequal crowns create long overlapping arcs and occasional pockets of exposed soil.
        for x, z, scale, phase, leaves in (
            (-0.83, -0.12, 0.88, 0.46, 4),
            (0.08, -0.26, 1.14, -0.19, 6),
            (1.02, -0.32, 0.67, 0.33, 3),
        ):
            root = np.array([x, 0.045, z])
            for j in range(leaves):
                yaw = 0.08 + j * 2.97 / (leaves - 1) + phase + rng.uniform(-0.18, 0.18)
                front = max(0.06, math.sin(yaw))
                length = scale * (0.60 + 1.04 * front) * rng.uniform(0.77, 1.22)
                fall = scale * (0.03 + 1.12 * front) * rng.uniform(0.56, 1.19)
                plant.frond(
                    FERN,
                    root,
                    yaw,
                    length,
                    scale * rng.uniform(0.49, 0.75),
                    -fall,
                    scale * rng.uniform(0.42, 0.75),
                    fold=j % 3 != 1,
                    segments=4,
                    roll=rng.uniform(-0.41, 0.47),
                )
            for j in range(2):
                plant.frond(
                    FERN,
                    root,
                    phase + 3.14 + 1.78 * j,
                    0.57 * scale,
                    0.36 * scale,
                    (0.27 + 0.28 * j) * scale,
                    0.39 * scale,
                    fold=False,
                    segments=2,
                )
    else:
        for strand, (start, length) in enumerate(
            ((-0.91, 0.89), (-0.42, 1.26), (0.09, 1.57), (0.55, 0.83), (0.94, 0.61))
        ):
            curl = 0.20 * math.sin(1.9 * strand + 0.6)
            q = np.array(
                [
                    (start, 0.045, -0.47),
                    (start + 0.08, 0.085, -0.01),
                    (start + 0.13 + curl * 0.40, -0.15, 0.33),
                    (start + 0.09 + curl, -0.58 * length, 0.50),
                    (start + curl * 1.7, -length, 0.59 + 0.08 * math.cos(strand)),
                ]
            )
            plant.stem(q, [0.019, 0.015, 0.013, 0.010, 0.004], True)
            parts = 5
            for j in range(parts):
                t = (
                    (j + 0.32 + 0.22 * math.sin(1.63 * strand + 2 * j))
                    / (parts + 0.08)
                    * 4
                )
                k = min(3, int(t))
                socket = q[k] + (q[k + 1] - q[k]) * (t - k)
                yaw = 0.31 + (j % 2) * 2.43 + 0.26 * math.sin(j + strand)
                plant.frond(
                    PEPPER,
                    socket,
                    yaw,
                    (0.40 + 0.032 * math.sin(strand)) * (1 - 0.085 * t),
                    (0.39 + 0.026 * math.cos(j + strand)) * (1 - 0.10 * t),
                    -0.19 - 0.07 * math.sin(t),
                    0.10,
                    fold=False,
                    segments=2,
                    roll=0.38 * (-1) ** j,
                    warm=0.1 * (j % 3),
                )
            # A small unfurling leaf completes the runner at its tapering tip.
            plant.frond(
                PEPPER,
                q[-1],
                0.6 + strand * 0.49,
                0.12,
                0.12,
                -0.13,
                0.027,
                segments=1,
                fold=False,
                roll=0.24 * math.sin(strand),
            )
            plant.frond(
                ARUM,
                q[0],
                3.3 + strand * 0.64,
                0.61,
                0.39,
                0.30,
                0.27,
                segments=2,
                roll=0.20 * math.sin(strand),
            )
    return plant.mesh
