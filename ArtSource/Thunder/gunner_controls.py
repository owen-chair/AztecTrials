"""Passenger's fixed ambidextrous stick and the console sight switch, in chassis metres."""
from math import cos, pi, sin
from geometry import V, ringrect
from console_layout import DECK_HEIGHT

GRIP = V((-.511, 1.486, .445))
FIRE = V((GRIP.x, 1.554, GRIP.z - .003))
SIGHT = V((-.126, DECK_HEIGHT + .012, .356))
UP = V((0, 1, 0))


def guides():
    return {"ConsoleGunnerGrip": GRIP, "ConsoleGunnerFire": FIRE, "ConsoleGunnerSight": SIGHT}


def disc(p, pivot, rows, materials, sides):
    """Concentric turned sections; the cap, lip and rubber each catch their own light."""
    rings = [[pivot + V((r*cos(2*pi*j/sides), h, r*sin(2*pi*j/sides)))
              for j in range(sides)] for r, h in rows]
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        for j in range(sides):
            k = (j + 1) % sides
            radial = (a[j] + a[k]) * .5 - pivot
            radial.y = 0
            normal = radial.normalized() * (rows[i+1][1] - rows[i][1]) + UP * (rows[i][0] - rows[i+1][0])
            p.face((a[j], a[k], b[k], b[j]), materials[i], normal, True)
    finish = materials[-1]
    crown_uv = [(.62, .52)] * sides if finish == "slide_red" else None
    p.face(rings[-1], finish, UP, uv=crown_uv)


def caps(fire, sight):
    disc(fire, FIRE, [(.016, -.007), (.0175, -.003), (.0175, .0015), (.015, .005), (.007, .006)],
         ["gasket", "slide_red", "slide_red", "slide_red"], 20)
    disc(sight, SIGHT, [(.022, -.007), (.024, -.005), (.024, -.001), (.021, .002)],
         ["gasket", "steel", "steel"], 24)
    # Four stamped sight marks make the toggle legible at a glance.
    for dx, dz in ((1,0),(-1,0),(0,1),(0,-1)):
        along = V((dx,0,dz))
        across = V((-dz,0,dx)) * .00115
        a, b = SIGHT + UP * .0023 + along * .0036, SIGHT + UP * .0023 + along * .012
        sight.face([a-across,b-across,b+across,a+across],"edge",UP)


def fittings(p, lod):
    from cabin_trim import screw
    x, _, z = GRIP
    # Cast bracket folded back to the passenger fascia, narrow where it passes between the knees.
    rows = []
    for depth, half, bottom, top in (
        (.382, .040, 1.339, 1.353), (.399, .052, 1.315, 1.370),
        (.510, .052, 1.302, 1.370), (.555, .042, 1.288, 1.343),
        (.698, .042, 1.266, 1.311), (.710, .058, 1.252, 1.323),
        (.755, .058, 1.251, 1.322)):
        bevel = min(.007, (top - bottom) * .23)
        rows.append([(x+dx, h, depth) for dx,h in (
            (-half+bevel,bottom),(half-bevel,bottom),(half,bottom+bevel),
            (half,top-bevel),(half-bevel,top),(-half+bevel,top),(-half,top-bevel),(-half,bottom+bevel))])
    p.skin(rows, "cab_enamel")
    n = (16, 12, 8)[lod]
    base = V((x, 1.370, z))
    disc(p, base, [(.043,-.003),(.043,.005),(.037,.009),(.032,.010),(.029,.023),(.019,.030)],
         ["graphite","steel","gasket","rubber","rubber"], n)
    # One vertical oval grip, with a flared heel and a thumb shelf on either side.
    rows = []
    for h,w,d,offset in ((.025,.014,.015,0),(.041,.015,.016,0),(.043,.023,.024,0),
                         (.050,.025,.024,0),(.059,.020,.020,0),(.092,.018,.021,.002),
                         (.140,.021,.024,.002),(.153,.025,.024,0),(.168,.026,.024,-.002),
                         (.177,.020,.020,-.003)):
        rows.append([(x+w*cos(2*pi*j/n),base.y+h,z+offset+d*sin(2*pi*j/n)) for j in range(n)])
    p.skin(rows, lambda k,j: "steel" if k < 2 else "graphite" if k in (2,3,7,8) else "rubber")
    disc(p, FIRE, [(.021,-.008),(.021,-.004),(.018,-.002)], ["gasket","steel"], n)
    if lod == 0:
        for dx in (-.037,.037):
            screw(p, (x+dx,base.y+.0007,z-.031), (1,0,0), (0,0,-1), .0045)
    # Gauge plate and sight switch share the finish, engraved legend and shallow rim used by the driver.
    left,right = -.195,-.022
    back,front = .312,.431
    p.skin([ringrect(left+.002,right-.002,DECK_HEIGHT+.0003,back+.002,front-.002,.008),
            ringrect(left,right,DECK_HEIGHT+.002,back,front,.009),
            ringrect(left+.002,right-.002,DECK_HEIGHT+.004,back+.002,front-.002,.008)], "graphite")
    # The print is a flush inset just above the backing skin, oriented along +Z like RESET.
    a,b,c,d = -.184,-.033,.383,.423
    p.face([(a,DECK_HEIGHT+.0045,c),(b,DECK_HEIGHT+.0045,c),(b,DECK_HEIGHT+.0045,d),(a,DECK_HEIGHT+.0045,d)],
           "sight_print",UP,uv=[(0,0),(1,0),(1,1),(0,1)])
    disc(p, SIGHT, [(.030,-.008),(.031,-.005),(.027,-.002),(.024,-.002)], ["gasket","steel","gasket"], n)
    if lod == 0:
        for dx in (left+.009,right-.009):
            for dz in (back+.009,front-.009):
                screw(p, (dx, DECK_HEIGHT+.0048, dz), (1,0,0), (0,0,-1), .004)


    # Flush instrument sealing lip, on the passenger deck just beyond the sight switch.
    p.skin([ringrect(-.199,-.018,DECK_HEIGHT+.0005,.437,.561,.007),
            ringrect(-.198,-.019,DECK_HEIGHT+.004,.438,.560,.006),
            ringrect(-.195,-.022,DECK_HEIGHT+.005,.441,.557,.004)], "graphite")
