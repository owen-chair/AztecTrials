"""Paint the shared Thunder colour atlas. The 1536-pixel panel field is continuous in chassis space."""

import math
import random
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
from PIL import ImageChops
from lod_atlas import distance_tiles, pressed_rim_print

rng = random.Random(481)
N = 2048
image = Image.new("RGB", (N, N), (86, 88, 62))
canvas = ImageDraw.Draw(image)
# Large hand-shaped woodland polygons stretch diagonally across the bonnet and doors.
patches = [
    (
        (113, 109, 74),
        [(0, 0), (410, 0), (624, 162), (513, 247), (299, 222), (123, 360), (0, 326)],
    ),
    (
        (61, 66, 52),
        [(364, 0), (803, 0), (886, 90), (712, 147), (650, 269), (458, 254), (554, 143)],
    ),
    (
        (103, 84, 64),
        [
            (869, 0),
            (1296, 0),
            (1421, 190),
            (1251, 197),
            (1127, 102),
            (952, 155),
            (815, 98),
        ],
    ),
    (
        (51, 57, 51),
        [
            (0, 390),
            (161, 354),
            (289, 405),
            (400, 363),
            (545, 388),
            (448, 485),
            (262, 493),
            (183, 594),
            (0, 553),
        ],
    ),
    (
        (119, 111, 77),
        [
            (840, 222),
            (1002, 142),
            (1120, 191),
            (1188, 320),
            (1373, 353),
            (1426, 451),
            (1204, 447),
            (1030, 388),
            (961, 414),
            (866, 355),
            (692, 365),
        ],
    ),
    (
        (98, 78, 62),
        [
            (401, 577),
            (569, 487),
            (751, 516),
            (832, 472),
            (1015, 569),
            (932, 660),
            (773, 643),
            (614, 721),
            (463, 692),
            (293, 770),
            (253, 710),
        ],
    ),
    (
        (62, 68, 54),
        [
            (1216, 503),
            (1465, 422),
            (1536, 451),
            (1536, 729),
            (1434, 792),
            (1273, 723),
            (1161, 727),
            (1091, 619),
        ],
    ),
    (
        (121, 118, 83),
        [
            (0, 694),
            (201, 632),
            (296, 706),
            (257, 804),
            (425, 831),
            (519, 950),
            (350, 987),
            (218, 899),
            (0, 962),
        ],
    ),
    (
        (56, 62, 54),
        [
            (661, 736),
            (820, 712),
            (934, 746),
            (1100, 703),
            (1170, 789),
            (1170, 828),
            (983, 849),
            (924, 943),
            (705, 924),
            (561, 1025),
            (465, 973),
        ],
    ),
    (
        (105, 86, 64),
        [
            (1234, 858),
            (1454, 793),
            (1536, 811),
            (1536, 1050),
            (1395, 1108),
            (1285, 1032),
            (1104, 1068),
            (1048, 981),
        ],
    ),
    (
        (92, 98, 64),
        [
            (0, 1102),
            (149, 1020),
            (298, 1050),
            (492, 990),
            (642, 1082),
            (567, 1190),
            (391, 1190),
            (210, 1286),
            (0, 1251),
        ],
    ),
    (
        (58, 62, 52),
        [
            (0, 1250),
            (226, 1197),
            (290, 1247),
            (249, 1334),
            (332, 1396),
            (167, 1444),
            (47, 1408),
            (0, 1443),
        ],
    ),
    (
        (121, 113, 79),
        [
            (789, 985),
            (898, 958),
            (1034, 1036),
            (1220, 1057),
            (1300, 1143),
            (1209, 1207),
            (1045, 1168),
            (869, 1251),
            (729, 1177),
            (581, 1192),
            (602, 1103),
        ],
    ),
    (
        (103, 81, 64),
        [
            (454, 1261),
            (626, 1191),
            (766, 1242),
            (833, 1326),
            (1000, 1365),
            (925, 1475),
            (727, 1432),
            (607, 1507),
            (484, 1457),
            (326, 1487),
            (276, 1405),
        ],
    ),
    (
        (58, 65, 54),
        [
            (1239, 1223),
            (1397, 1134),
            (1536, 1180),
            (1536, 1433),
            (1440, 1483),
            (1274, 1401),
            (1116, 1445),
            (1032, 1358),
        ],
    ),
    (
        (116, 110, 79),
        [
            (0, 1518),
            (208, 1456),
            (395, 1501),
            (446, 1593),
            (631, 1621),
            (589, 1729),
            (389, 1695),
            (243, 1791),
            (92, 1728),
            (0, 1766),
        ],
    ),
    (
        (59, 63, 54),
        [
            (720, 1535),
            (863, 1450),
            (1031, 1489),
            (1193, 1450),
            (1234, 1513),
            (1118, 1621),
            (984, 1620),
            (843, 1718),
            (722, 1691),
            (582, 1783),
            (505, 1692),
        ],
    ),
    (
        (99, 82, 62),
        [
            (1176, 1720),
            (1325, 1607),
            (1536, 1584),
            (1536, 1844),
            (1365, 1915),
            (1201, 1834),
            (1043, 1866),
            (1001, 1794),
        ],
    ),
    (
        (106, 109, 76),
        [
            (0, 1845),
            (217, 1777),
            (358, 1842),
            (517, 1829),
            (653, 1938),
            (619, 2048),
            (0, 2048),
        ],
    ),
    (
        (66, 70, 55),
        [
            (714, 1888),
            (931, 1807),
            (1098, 1885),
            (1228, 1872),
            (1357, 2048),
            (629, 2048),
        ],
    ),
]
# Cowl-to-door diagonals and counter-colour on the opposite flank. These shapes
# lie in the same projected paint field as the swept fenders and the bonnet.
patches.extend(
    [
        (
            (56, 60, 52),
            [
                (703, 501),
                (764, 479),
                (806, 486),
                (845, 461),
                (875, 465),
                (845, 503),
                (837, 539),
                (796, 561),
                (746, 544),
                (720, 551),
            ],
        ),
        (
            (72, 76, 56),
            [
                (883, 581),
                (916, 558),
                (960, 565),
                (995, 554),
                (980, 606),
                (1007, 640),
                (954, 642),
                (924, 620),
                (902, 625),
            ],
        ),
        (
            (109, 106, 72),
            [(777, 598), (812, 577), (848, 594), (866, 627), (828, 639), (797, 624)],
        ),
        (
            (61, 64, 53),
            [
                (925, 419),
                (1004, 380),
                (1054, 407),
                (1093, 398),
                (1081, 439),
                (1017, 450),
                (981, 433),
                (953, 449),
            ],
        ),
        (
            (92, 78, 61),
            [
                (1225, 478),
                (1264, 448),
                (1317, 451),
                (1358, 419),
                (1404, 446),
                (1362, 489),
                (1291, 488),
                (1268, 505),
            ],
        ),
        (
            (63, 65, 53),
            [
                (539, 1298),
                (588, 1256),
                (634, 1273),
                (674, 1250),
                (713, 1265),
                (686, 1305),
                (644, 1307),
                (612, 1336),
                (583, 1318),
            ],
        ),
        (
            (113, 105, 72),
            [
                (641, 1340),
                (681, 1316),
                (720, 1331),
                (753, 1314),
                (746, 1359),
                (707, 1371),
                (674, 1360),
            ],
        ),
    ]
)
# The painted sheet is separate from the 128-pixel accessory swatches.
# Keep their colours, texture details, padding and random seeds independent.
for color, points in patches:
    if max(x for x, y in points) >= 1536:
        canvas.polygon(points, fill=color)

paint_width = 1536
field = Image.new("RGB", (paint_width, N), (78, 81, 62))
spray = ImageDraw.Draw(field)
layout = random.Random(8254)
light_olive = (96, 97, 72)
juniper = (63, 69, 53)
earth = (89, 70, 54)
charcoal = (46, 50, 45)
# Each shape is traced from a distinct authored polygon. On the side panels,
# one metre along the wheelbase covers 186 px and one metre upwards covers 291 px.
# The stencil changes aspect and heading as it passes from bonnet to doors.
motifs = [patches[i][1] for i in (3, 4, 5, 8, 12, 13, 16, 17, 20, 21, 22, 23)]
colours = [charcoal, light_olive, earth, juniper, charcoal, earth, light_olive, juniper]
for row in range(-1, 16):
    for column in range(-1, 11):
        if layout.random() < 0.055:
            continue
        cx = column * 181 + 78 * (row % 2) + layout.uniform(-30, 30)
        cy = row * 158 + layout.uniform(-27, 27)
        shape = layout.choice(motifs)
        left, right = min(x for x, y in shape), max(x for x, y in shape)
        top, bottom = min(y for x, y in shape), max(y for x, y in shape)
        width = layout.uniform(211, 337) * layout.choice((-1, 1))
        height = layout.uniform(113, 191)
        tilt = layout.uniform(-0.75, 0.46)
        direction = math.cos(tilt), math.sin(tilt)
        corners = []
        for x, y in shape:
            u = ((x - left) / (right - left) - 0.5) * width
            v = ((y - top) / (bottom - top) - 0.5) * height
            corners.append(
                (
                    round(cx + u * direction[0] - v * direction[1]),
                    round(cy + u * direction[1] + v * direction[0]),
                )
            )
        spray.polygon(
            corners,
            fill=colours[
                (column * 3 + row * 5 + layout.choice((0, 0, 1))) % len(colours)
            ],
        )
image.paste(field, (0, 0))


def vary(c, v):
    return tuple(max(0, min(255, int(a + v))) for a in c)


# Weathering is deliberately shallow; the panelling and large colour masses stay legible.
for i in range(16000):
    x = rng.randrange(1530)
    y = rng.randrange(N)
    v = rng.choice([-12, -7, 7, 10])
    base = image.getpixel((x, y))
    canvas.line(
        (x, y, x + rng.choice([1, 1, 2, 3]), y + rng.choice([0, 1, 1, 2])),
        fill=vary(base, v),
        width=1,
    )
for i in range(620):
    x = rng.randrange(1520)
    y = rng.randrange(N)
    v = rng.uniform(-8, 12)
    canvas.line(
        (x, y, x + rng.randrange(3, 15), y + rng.randrange(-1, 4)),
        fill=vary(image.getpixel((x, y)), v),
    )
# Tiles from lower left in UV space. All have a 5-pixel painted border.
palette = {
    "graphite": (54, 57, 55),
    "rubber": (45, 46, 43),
    "tread": (59, 57, 50),
    "steel": (85, 90, 87),
    "edge": (112, 112, 99),
    "shadow": (29, 32, 32),
    "seat": (70, 72, 65),
    "olive": (92, 94, 67),
    "coil": (136, 140, 130),
    "bright": (157, 153, 128),
    "grille": (37, 40, 38),
    "glass": (47, 57, 59),
    "headlamp": (196, 189, 143),
    "amber": (197, 122, 38),
    "red": (151, 57, 46),
    "label": (71, 74, 63),
    "liner": (60, 62, 57),
    "rim": (65, 66, 59),
    "screen": (42, 52, 51),
    "gasket": (40, 43, 41),
    "dirt": (101, 88, 65),
    "sipe": (54, 54, 48),
    "reflect": (187, 185, 162),
    "badge": (53, 56, 49),
    "rimface": (52, 53, 48),
    "sidewall": (48, 47, 43),
}
names = list(palette)
for i, k in enumerate(names):
    x = 1536 + 128 * (i % 4)
    y = N - 128 * (i // 4 + 1)
    col = palette[k]
    tile = Image.new("RGB", (128, 128), col)
    q = ImageDraw.Draw(tile)
    for yy in range(128):
        v = 4 * math.sin(yy / 123 * math.pi) - 2
        if k == "glass":
            v += 15 * (1 - yy / 128) - 11 * yy / 128
        q.line((0, yy, 127, yy), fill=vary(col, v))
    if k == "glass":
        q.polygon(
            [(0, 39), (56, 14), (103, 8), (127, 0), (127, 10), (48, 31), (0, 58)],
            fill=(60, 71, 72),
        )
        q.polygon(
            [(0, 95), (84, 50), (125, 43), (127, 49), (31, 89), (0, 106)],
            fill=(50, 63, 64),
        )
        q.polygon(
            [
                (0, 99),
                (13, 92),
                (25, 94),
                (37, 85),
                (51, 90),
                (63, 77),
                (69, 80),
                (78, 71),
                (93, 78),
                (101, 71),
                (111, 75),
                (123, 65),
                (127, 67),
                (127, 128),
                (0, 128),
            ],
            fill=(43, 54, 54),
        )
    if k == "grille":
        for row in range(11):
            for c in range(13):
                cx = c * 13 + (row % 2) * 6
                cy = row * 11
                pts = [
                    (
                        cx + 6 * math.cos(math.pi * n / 3),
                        cy + 5 * math.sin(math.pi * n / 3),
                    )
                    for n in range(6)
                ]
                q.polygon(pts, fill=(20, 24, 22), outline=(66, 68, 60))
    if k in ("seat", "liner"):
        for row in range(0, 128, 5 if k != "liner" else 12):
            q.line((1, row, 125, row), fill=vary(col, -4))
            q.line((1, row + 1, 125, row + 1), fill=vary(col, 4))
    if k in ("sipe", "tread"):
        for j in [32, 82]:
            q.line(
                [(18, j + 10), (52, j), (72, j + 4), (112, j - 5)],
                fill=vary(col, -14),
                width=3,
            )
            q.line(
                [(18, j + 13), (52, j + 3), (72, j + 7), (112, j - 2)],
                fill=vary(col, 6),
            )
    if k in ("amber", "red"):
        for j in range(4, 128, 8):
            q.line((4, j, 124, j), fill=vary(col, -22), width=2)
            q.line((4, j + 2, 124, j + 2), fill=vary(col, 22))
    if k == "headlamp":
        # Convex lens, reflector facets and one off-centre softbox reflection.
        for py in range(128):
            for px in range(128):
                u, v = (px - 64) / 59.0, (py - 64) / 59.0
                radius = math.hypot(u, v)
                if radius > 1:
                    tile.putpixel((px, py), (43, 46, 45))
                    continue
                angle = math.atan2(v, u)
                scallop = (0.5 + 0.5 * math.cos(angle * 14 + radius * 1.8)) ** 1.55
                bowl = (
                    54
                    + 65 * radius**1.4
                    + (16 + 23 * v) * scallop
                    + 33 * max(0.0, 0.35 - v)
                )
                if v > 0.27:
                    bowl += 29 * max(0, math.sin(angle * 28)) * radius
                if 0.92 < radius < 0.975:
                    bowl += 39
                hot = 117 * math.exp(
                    -((u + 0.31) ** 2 / 0.041 + (v + 0.43) ** 2 / 0.014)
                )
                filament = 102 * math.exp(-(u * u / 0.013 + (v - 0.09) ** 2 / 0.005))
                tile.putpixel((px, py), vary((16, 11, 1), bowl + hot + filament))
        q.arc((9, 9, 119, 119), 205, 298, fill=(222, 224, 209), width=2)
    if k == "sidewall":
        # Raised sidewall mould bands, fine diagonal ribs and broken shoulder
        # guards. Local relief is subtle against the dusty running surface.
        for yy in (16, 24, 77, 99):
            q.line((0, yy, 127, yy), fill=(39, 39, 36), width=2)
            q.line((0, yy + 2, 127, yy + 2), fill=(65, 63, 54))
        for xx in range(-20, 143, 7):
            q.line((xx, 31, xx + 7, 44), fill=(64, 62, 53), width=2)
            q.line((xx + 1, 32, xx + 8, 45), fill=(42, 42, 38))
        for xx in (-15, 49, 113):
            rib = [(xx, 84), (xx + 23, 84), (xx + 32, 91), (xx + 40, 91)]
            q.line(rib, fill=(66, 64, 56), width=3)
            q.line([(x, y + 2) for x, y in rib], fill=(40, 40, 37), width=2)
    if k == "rimface":
        pressed_rim_print(q)
    if k == "badge":
        q.polygon(
            [(21, 39), (61, 57), (106, 35), (106, 52), (64, 79), (21, 57)],
            fill=(182, 173, 139),
        )
        q.polygon([(44, 71), (64, 83), (85, 70), (65, 94)], fill=(154, 149, 123))
    if k == "label":
        q.line((8, 35, 120, 35), fill=(136, 126, 91), width=2)
        q.line((8, 91, 120, 91), fill=(136, 126, 91), width=2)
        try:
            ft = ImageFont.truetype("C:/Windows/Fonts/consolab.ttf", 24)
        except OSError:
            ft = ImageFont.load_default()
        q.text((63, 61), "AT / 04", font=ft, anchor="mm", fill=(183, 176, 142))
    if k == "screen":
        for j in range(6, 120, 15):
            q.line((j, 66, j, 75), fill=(130, 143, 122))
    for j in range(180):
        xx, yy = rng.randrange(128), rng.randrange(128)
        q.point((xx, yy), fill=vary(tile.getpixel((xx, yy)), rng.randint(-5, 5)))
    image.paste(tile, (x, y))
# Fine painted grain and wide, low-contrast dust variation survive mip filtering.
field = image.crop((0, 0, 1536, 2048))
noise = Image.frombytes(
    "L", (96, 128), bytes(rng.randrange(124, 133) for _ in range(96 * 128))
).resize(field.size, Image.Resampling.BICUBIC)
field = ImageChops.add(field, Image.merge("RGB", (noise, noise, noise)), offset=-128)
image.paste(field, (0, 0))
# Gravel nicks and residual ochre along the lower body. Both flanks are
# projected with the same formula as geometry.Part.face's paint field.
mud = random.Random(1827)
for side in (-1.0, 1.0):
    for mark in range(7400):
        z = mud.uniform(-2.68, 2.54)
        height = 0.64 + 0.61 * (mud.random() ** 2.35)
        x = 1.105 * side
        px = int(2048 * (0.365 + 0.091 * z + 0.037 * x))
        py = int(2048 * (1.0 - 0.384 - 0.171 * x - 0.142 * height - 0.018 * z))
        if not (0 < px < 1533 and 0 < py < 2045):
            continue
        base = image.getpixel((px, py))
        opacity = mud.uniform(0.15, 0.49) * max(0.15, 1.40 - height)
        tone = mud.choice([(138, 115, 82), (144, 131, 102), (52, 50, 43)])
        ink = tuple(round(v + (t - v) * opacity) for v, t in zip(base, tone))
        radius = 2 if mud.random() < 0.06 else 1
        canvas.line((px, py, px + radius, py - radius + 1), fill=ink, width=1)
from cabin_atlas import CABIN_TILES, cabin_tiles, grapple_print, sight_print
from turret_finish import TURRET_TILES, turret_tiles

cabin_tiles(image, len(names))
turret_tiles(image, len(names) + len(CABIN_TILES))
distance_tiles(image, len(names) + len(CABIN_TILES) + len(TURRET_TILES))
grapple_print(image)
sight_print(image)
out = Path(sys.argv[-1])
out.parent.mkdir(parents=True, exist_ok=True)
image.save(out, optimize=True)
