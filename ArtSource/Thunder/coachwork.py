"""Fixed chassis, instrument mounts and assembly of the Thunder outer body."""

from geometry import *
from front_body import front_forms
from turret_art import fixed_mount
from cabin_trim import cabin
from cab_and_bed import CAB_RISE, refined_cab


def deck(p, zs, widths, lows, tops, mat="paint"):
    rows = []
    for z, w, lo, hi in zip(zs, widths, lows, tops):
        cut = min(0.085, (hi - lo) * 0.18)
        rows.append(
            [
                (-w + 0.09, lo),
                (w - 0.09, lo),
                (w, lo + cut),
                (w, hi - cut),
                (w - 0.10, hi),
                (0, hi + 0.012),
                (-w + 0.10, hi),
                (-w, hi - cut),
            ]
        )
    p.section(zs, rows, mat)


def body(l, parts):
    p = parts["Body"]
    near = l == 0
    mid = l < 2
    # Lower centre and boxed ladder frame keep tyre wells open for full steer and bump.
    deck(
        p,
        [-2.67, -2.43, 1.41, 1.83, 2.10, 2.55, 2.64],
        [0.40, 0.66, 0.66, 0.59, 0.51, 0.35, 0.30],
        [0.60, 0.51, 0.51, 0.58, 0.65, 0.73, 0.76],
        [0.73, 0.76, 0.79, 0.79, 0.81, 0.84, 0.84],
        "graphite",
    )
    for s in (-1, 1):
        # Each channel sweeps inboard and rises into the recovery crossmember.
        # Leave open space behind the wheel and on either side of the front skid.
        stations = [
            (-2.61, 0.49, 0.68, 0.081),
            (-2.22, 0.56, 0.58, 0.108),
            (1.45, 0.56, 0.58, 0.108),
            (1.90, 0.53, 0.63, 0.10),
            (2.22, 0.49, 0.70, 0.086),
            (2.66, 0.44, 0.79, 0.072),
        ]
        rail = []
        for z, centre, height, half in stations:
            x = s * centre
            rail.append(
                [
                    (x - 0.062, height - half),
                    (x + 0.062, height - half),
                    (x + 0.062, height + half),
                    (x - 0.062, height + half),
                ]
            )
        p.section([row[0] for row in stations], rail, "graphite")
    if mid:
        for z in [-2.30, -1.33, -0.30, 0.87]:
            p.block((0, 0.58, z), (1.32, 0.13, 0.13), "steel")
        p.block((0, 0.70, 2.20), (1.02, 0.10, 0.11), "steel")
        for z in [-1.724, 1.665]:
            p.tube((-0.59, 0.54, z), (0.59, 0.54, z), 0.105, "graphite", 10)
        p.tube((0, 0.56, -1.73), (0, 0.61, 1.48), 0.068, "steel", 10)
        p.block((0, 0.57, 0.49), (0.45, 0.26, 0.57), "graphite", 0.06)
    front_forms(l, parts)
    refined_cab(l, parts)
    fixed = parts["FixedGear"]
    fixed.height_offset = CAB_RISE
    fixed_mount(fixed, l)
    fixed.height_offset = 0.0
    cabin(l, parts["Interior"])
