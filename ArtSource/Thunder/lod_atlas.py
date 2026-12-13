"""Bake distant surface details into spare cells of the truck's shared opaque atlas."""
from wheel_profile import PRESSED_RIM, SECTION_WIDTH, TREAD_PITCHES, tread_sections

LOD_TILES = ("distance_tread", "lamp_pair", "radiator_face", "bumper_face", "door_grip", "tail_lamp")


def pressed_rim_print(draw):
    from math import sin, cos, pi

    # The UV radius of the printed face corresponds to the 275 mm wheel bowl.
    scale = (118 * 0.49) / 0.275

    def point(radius, angle):
        return (64 + scale * radius * sin(angle), 64 - scale * radius * cos(angle))

    def disc(radius, colour, edge):
        r = scale * radius
        draw.ellipse((64 - r, 64 - r, 64 + r, 64 + r), fill=colour, outline=edge)

    disc(0.300, (59, 60, 54), (75, 76, 66))
    pitch = 2 * pi / 8
    vent = [(r, w) for r, _, w in PRESSED_RIM[1:-1]]
    for i in range(8):
        a = i * pitch
        outline = [point(r, a - w * pitch) for r, w in vent]
        outline += [point(r, a + w * pitch) for r, w in reversed(vent)]
        # The openings reveal the recessed steel brake disc and its rolled lip.
        draw.polygon(outline, fill=(70, 74, 69), outline=(43, 46, 42))
        draw.line([point(r, a - w * pitch) for r, w in vent[1:]], fill=(80, 82, 74))
    disc(0.119, (56, 58, 52), (83, 84, 74))
    disc(0.066, (39, 42, 39), (73, 76, 68))
    disc(0.048, (62, 65, 57), (81, 82, 72))
    for i in range(8):
        x, y = point(0.093, (i + 0.5) * pitch)
        draw.regular_polygon(((x, y), 2.6), 6, fill=(89, 92, 84), outline=(50, 54, 49))


def tread_print(tile, lug_surface):
    """Project the close tread's stagger, contact patches and mould lines onto the casing."""
    from math import ceil, floor

    tile.paste((46, 45, 41), (0, 0, tile.width, tile.height))
    pitch_pixels = tile.width / (TREAD_PITCHES // 7)
    pixels = tile.load()
    for y in range(tile.height):
        axial = (0.5 - (y + 0.5) / tile.height) * SECTION_WIDTH
        for i in range(-1, 5):
            phase = i + (0.48 if axial > 0 else 0)
            centre, shoulder = tread_sections(i)
            for offset, section in ((0, centre), (0.49, shoulder)):
                for j, (start, end) in enumerate(zip(section, section[1:])):
                    if not start[0] <= abs(axial) < end[0]:
                        continue
                    t = (abs(axial) - start[0]) / (end[0] - start[0])
                    lo = phase + offset + start[2] + t * (end[2] - start[2])
                    hi = phase + offset + start[3] + t * (end[3] - start[3])
                    source_y = round((1 - (j + t) / len(section)) * (lug_surface.height - 1))
                    for x in range(max(0, ceil(lo * pitch_pixels - 0.5)),
                                   min(tile.width, floor(hi * pitch_pixels - 0.5) + 1)):
                        u = ((x + 0.5) / pitch_pixels - lo) / (hi - lo)
                        source_x = round(u * (lug_surface.width - 1))
                        pixels[x, y] = lug_surface.getpixel((source_x, source_y))


def distance_tiles(atlas, first):
    from PIL import Image, ImageDraw

    def origin(index):
        return 1536 + 128 * (index % 4), atlas.height - 128 * (index // 4 + 1)

    def sample(index):
        x, y = origin(index)
        return atlas.crop((x + 5, y + 5, x + 123, y + 123))

    for index, name in enumerate(LOD_TILES, first):
        tile = Image.new("RGB", (118, 118), (43, 45, 42))
        draw = ImageDraw.Draw(tile)
        if name == "distance_tread":
            tread_print(tile, sample(2))
        elif name == "lamp_pair":
            lens = sample(12)
            for x,y,r in ((.754,1.485,.075),(.926,1.509,.067)):
                cx, cy = (x-.613)/.527*117, (1.630-y)/.300*117
                rx, ry = r/.527*117, r/.300*117
                box = tuple(round(k) for k in (cx-rx,cy-ry,cx+rx,cy+ry))
                draw.ellipse((box[0]-3,box[1]-2,box[2]+3,box[3]+2),fill=(22,24,23))
                size = box[2]-box[0], box[3]-box[1]
                mask = Image.new("L",size,0)
                ImageDraw.Draw(mask).ellipse((0,0,size[0]-1,size[1]-1),fill=255)
                tile.paste(lens.resize(size,Image.Resampling.LANCZOS),box[:2],mask)
        elif name == "radiator_face":
            half = sample(10).resize((59,118),Image.Resampling.LANCZOS)
            tile.paste(half,(0,0))
            tile.paste(half,(59,0))
            draw.polygon([(53,116),(54,23),(50,14),(51,3),(67,3),(68,14),(63,24),(65,116)],fill=(56,57,52))
            draw.line([(53,115),(55,23),(53,17)],fill=(85,85,73),width=2)
            draw.line([(56,11),(64,11)],fill=(158,148,118),width=2)
        elif name == "bumper_face":
            draw.rectangle((0,0,117,117),fill=(55,57,54))
            for x0,x1 in ((13,38),(83,106)):
                box=[(x0,22),(x1,24),(x1-3,66),(x0+2,71)]
                draw.polygon(box,fill=(29,33,32))
                draw.line(box[1:]+[box[0]],fill=(80,81,71),width=2)
            draw.rounded_rectangle((50,33,63,111),radius=6,outline=(123,119,103),width=3)
            draw.rectangle((53,26,60,48),fill=(75,78,72))
        elif name == "door_grip":
            draw.rounded_rectangle((2,7,115,110),radius=11,fill=(32,34,31))
            draw.rounded_rectangle((10,28,106,72),radius=9,fill=(65,67,60))
            draw.line((18,28,99,28),fill=(91,92,80),width=4)
        else:
            draw.rectangle((0,0,117,117),fill=(42,40,35))
            for a,b,colour in ((4,81,(146,53,40)),(84,98,(192,113,37)),(102,114,(164,158,131))):
                draw.rectangle((4,a,113,b),fill=colour)
                for line in range(a+3,b,6):
                    draw.line((5,line,112,line),fill=tuple(min(255,c+17) for c in colour))
        # Extrude five texels of each edge for mip filtering. The tread also
        # wraps horizontally inside the cell before its bleed margin is filled.
        padded = Image.new("RGB", (128, 128))
        pixels = tile.load()
        clamp = [min(117, max(0, v - 5)) for v in range(128)]
        padded.putdata([pixels[x, y] for y in clamp for x in clamp])
        atlas.paste(padded, origin(index))
