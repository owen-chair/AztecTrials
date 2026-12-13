"""Grapple face let into the console fold and its sliding handle. Chassis +Z is forward."""

from math import cos, pi, sin
from mathutils import Vector
from console_layout import (
    GRAPPLE_FACE,
    GRAPPLE_AXIS,
    GRAPPLE_NORMAL,
    GRAPPLE_OFF,
    GRAPPLE_RUN,
    GRAPPLE_RIGHT,
    GRAPPLE_LANE,
    BALL_RADIUS,
    GRAPPLE_STALK,
    GRAPPLE_TRACK_CENTER,
    PLATE_CORNER,
    PLATE_RECESS,
    RAMP_LENGTH,
    SWITCH_WELL,
)
from geometry import V

RIGHT = GRAPPLE_RIGHT
U, N = GRAPPLE_AXIS, GRAPPLE_NORMAL
FACE_WIDTH = SWITCH_WELL[1] - SWITCH_WELL[0]
LANE = GRAPPLE_LANE


def point(x, y, depth=0):
    return GRAPPLE_FACE + x * RIGHT + y * U + depth * N


def corners(w, h, k):
    return [
        (-w + k, -h),
        (w - k, -h),
        (w, -h + k),
        (w, h - k),
        (w - k, h),
        (-w + k, h),
        (-w, h - k),
        (-w, -h + k),
    ]


def ring(w, h, bevel, depth, x0=0, y0=0):
    return [point(x0 + x, y0 + y, depth) for x, y in corners(w, h, bevel)]


def plate(p, rings, finishes, face):
    for index, (a, b) in enumerate(zip(rings, rings[1:])):
        for j in range(8):
            k = (j + 1) % 8
            mid = (a[j] + a[k] + b[j] + b[k]) * 0.25
            center = sum(b, V((0, 0, 0))) / 8
            outward = mid - center
            p.face((a[j], a[k], b[k], b[j]), finishes[index], outward + N * 0.01)
    if face:
        p.face(rings[-1], face, N)


def console_face(p, lod, deck_left, deck_right):
    # These four boundaries are the console skin itself. The bottom edge is
    # shared with the horizontal switch well; the top meets the dash return.
    hw, hh = FACE_WIDTH * .5, RAMP_LENGTH * .5
    border = corners(hw, hh, PLATE_CORNER)
    for rail, side in ((deck_left, (0, 7, 6, 5)), (deck_right, (1, 2, 3, 4))):
        rail -= GRAPPLE_FACE.x
        for j, k in zip(side, side[1:]):
            a, b = border[j], border[k]
            land = [(rail, a[1]), a, b, (rail, b[1])]
            uv = [((x + GRAPPLE_FACE.x - deck_left) / (deck_right - deck_left),
                   (y / hh + 1) * .5) for x, y in land]
            p.face([point(x, y) for x, y in land], "cab_enamel", N, uv=uv)

    # Match the lower plate's stamped bevel, narrow seal and seated edge.
    w, h = hw - .005, hh - .005
    skin = ring(hw, hh, PLATE_CORNER, 0)
    seat = ring(hw - .0035, hh - .0035, PLATE_CORNER - .00175, -PLATE_RECESS - .0006)
    edge = ring(w, h, PLATE_CORNER - .0025, -PLATE_RECESS)
    for a, b, finish in ((skin, seat, "cab_enamel"), (seat, edge, "gasket")):
        for j in range(8):
            k = (j + 1) % 8
            p.face((a[j], a[k], b[k], b[j]), finish, N)
    outer = corners(w, h, PLATE_CORNER - .0025)
    hole = [(LANE + x, GRAPPLE_TRACK_CENTER + y)
            for x, y in corners(.0105, GRAPPLE_RUN * .5 + .011, .004)]

    def print_uv(x, y):
        return ((x / w + 1) * 0.5, (y / h + 1) * 0.5)

    for j in range(8):
        k = (j + 1) % 8
        quad = [outer[j], outer[k], hole[k], hole[j]]
        p.face(
            [point(x, y, -PLATE_RECESS) for x, y in quad],
            "slide_print",
            N,
            uv=[print_uv(x, y) for x, y in quad],
        )
        a, b = hole[j], hole[k]
        p.face(
            (
                point(*a, -PLATE_RECESS),
                point(*b, -PLATE_RECESS),
                point(*b, -.010),
                point(*a, -.010),
            ),
            "steel",
            point(LANE, 0, 0.018) - point(*a),
        )
    p.face([point(x, y, -.010) for x, y in hole], "shadow", N)
    if lod < 2:
        from cabin_trim import screw

        for x in (-w + 0.009, w - 0.009):
            for y in (-h + 0.009, h - 0.009):
                screw(p, point(x, y, -PLATE_RECESS + .0006), RIGHT, -U, 0.0055)


def carriage(p):
    y = GRAPPLE_TRACK_CENTER - GRAPPLE_RUN * .5
    plate(
        p,
        [
            ring(0.009, 0.010, 0.003, -0.001, LANE, y),
            ring(0.012, 0.012, 0.004, 0.009, LANE, y),
            ring(0.010, 0.010, 0.003, 0.013, LANE, y),
        ],
        ["shadow", "steel"],
        "graphite",
    )
    foot = point(LANE, y, .011)
    shaft = GRAPPLE_OFF - foot
    p.tube(foot, foot + .85 * shaft, .007, "graphite", 12)
    p.tube(foot + .06 * shaft, foot + .19 * shaft, .0095, "steel", 12)
    # Even latitude rings with shared smooth normals; poles have one triangle per sector.
    rows = []
    around = 24
    for j in range(1, 12):
        lat = pi * (j / 12 - 0.5)
        rows.append(
            [
                GRAPPLE_OFF
                + BALL_RADIUS
                * (
                    cos(lat)
                    * (cos(2 * pi * k / around) * RIGHT + sin(2 * pi * k / around) * U)
                    + sin(lat) * N
                )
                for k in range(around)
            ]
        )

    def ball_face(points):
        normal = sum(points, V((0, 0, 0))) / len(points) - GRAPPLE_OFF
        # A subtle, broad finish highlight remains readable in the unlit cab.
        # Both coordinates come from the round surface and are continuous at the poles.
        glow = (0.16 * RIGHT + 0.71 * U + 0.68 * N).normalized()
        gleam = (-0.21 * RIGHT + 0.55 * U + 0.81 * N).normalized()
        normals = [(pnt - GRAPPLE_OFF).normalized() for pnt in points]
        uv = [(0.5 + 0.5 * n.dot(glow), 0.5 + 0.5 * n.dot(gleam)) for n in normals]
        p.face(points, "slide_red", normal, True, uv=uv)

    for k in range(around):
        m = (k + 1) % around
        ball_face((GRAPPLE_OFF - BALL_RADIUS * N, rows[0][k], rows[0][m]))
        for a, b in zip(rows, rows[1:]):
            ball_face((a[k], a[m], b[m], b[k]))
        ball_face((rows[-1][k], rows[-1][m], GRAPPLE_OFF + BALL_RADIUS * N))
