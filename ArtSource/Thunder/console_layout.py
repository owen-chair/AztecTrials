"""Thunder centre console in chassis metres, including the artist mounts for the Khepri controls.

To refit the editable controls: blender -b "Khepri cockpit.blend" --python console_layout.py -- output.blend
"""

from math import radians, sin
from mathutils import Matrix, Vector

# Positions of the editable donor mechanisms before their installation.
OLD_RESET = Vector((0.0349, 1.410, 0.7959))
OLD_MODE = Vector((0.1579, 1.415, 0.7959))
OLD_BRAKE = Vector((0.126, 1.091, 0.122))

LANE_X = 0.126
RUN_START = 0.323
# Bounds in chassis metres (left, right, aft, front). Both plates use the same side edges.
SWITCH_WELL = (0.008, 0.196, 0.351, 0.583)
PLATE_RECESS = 0.003
PLATE_CORNER = 0.011
BRAKE = Vector((LANE_X, 1.385, 0.005))
BRAKE_ROT = Matrix.Rotation(radians(9), 3, "X")
FORWARD = Vector((0, 0, 1))
NORMAL = Vector((0, 1, 0))
# The level switch plate ends at the transverse fold of the console moulding.
# Measure the grapple face along the incline, from that fold towards the dash.
DECK_HEIGHT = 1.386
FOLD_Z = SWITCH_WELL[3]
RAMP_LENGTH = 0.214
GRAPPLE_AXIS = Vector((0, 1, 1)).normalized()
GRAPPLE_RIGHT = Vector((1, 0, 0))
GRAPPLE_NORMAL = GRAPPLE_AXIS.cross(GRAPPLE_RIGHT)
GRAPPLE_FACE = (Vector(((SWITCH_WELL[0] + SWITCH_WELL[1]) * .5, DECK_HEIGHT, FOLD_Z))
                + GRAPPLE_AXIS * (RAMP_LENGTH * .5))
GRAPPLE_LANE = .008
GRAPPLE_TRACK_CENTER = -.010
GRAPPLE_RUN = .120
BALL_RADIUS = .03125
# The short stalk rakes back in the plane of the rail, towards the left palm.
GRAPPLE_STALK = .106 * GRAPPLE_NORMAL - .022 * GRAPPLE_AXIS
GRAPPLE_OFF = (GRAPPLE_FACE + GRAPPLE_LANE * GRAPPLE_RIGHT
               + (GRAPPLE_TRACK_CENTER - GRAPPLE_RUN * .5) * GRAPPLE_AXIS + GRAPPLE_STALK)
ACROSS = FORWARD.cross(NORMAL).normalized()
OLD_NORMAL = Vector((0, 0.39, -1)).normalized()
OLD_UP = Vector((0, 1, 0.39)).normalized()


def basis(u, v, n):
    return Matrix((u, v, n)).transposed()


PANEL_ROT = (
    basis(-ACROSS, FORWARD, NORMAL) @ basis((1, 0, 0), OLD_UP, OLD_NORMAL).transposed()
)


def cap_mount(x, z):
    # The donor lettering sits 17.5 to 18 mm behind its pivot. The backing
    # castings sit 20 mm behind it, just under the common plate.
    y = DECK_HEIGHT + 0.0184 - PLATE_RECESS
    return Vector((x, y, z))


RESET = cap_mount(0.140, 0.412)
MODE = cap_mount(0.115, 0.503)


def guides():
    return {
        "ConsoleSlideOff": GRAPPLE_OFF,
        "ConsoleSlideOn": GRAPPLE_OFF + GRAPPLE_AXIS * GRAPPLE_RUN,
        "ConsoleSlideRadius": GRAPPLE_OFF + Vector((BALL_RADIUS, 0, 0)),
        "ConsoleReset": RESET,
        "ConsoleMode": MODE,
        "ConsoleNormal": RESET + NORMAL * 0.1,
        "ConsoleUp": RESET + FORWARD * 0.1,
        "ConsoleBrake": BRAKE,
        "ConsoleBrakeNose": BRAKE + BRAKE_ROT @ Vector((0, 0, 0.1)),
    }


def fit_handbrake_trim(foot, lever):
    # The original bright floor pedestal was taller than the entire console
    # channel. The pin and arm keep the Khepri pivot and swept grip coordinates.
    from workshop_wheel import Builder, replace_mesh

    shell = Builder(OLD_BRAKE, OLD_BRAKE, 0, False)
    rows = []
    for z, width, crown in (
        (-0.032, 0.020, -0.003),
        (-0.023, 0.024, 0.010),
        (0.006, 0.024, 0.011),
        (0.044, 0.021, -0.008),
        (0.067, 0.017, -0.022),
    ):
        rows.append(
            [
                (-width + 0.003, -0.036, z),
                (width - 0.003, -0.036, z),
                (width, -0.031, z),
                (width, crown - 0.005, z),
                (width - 0.005, crown, z),
                (-width + 0.005, crown, z),
                (-width, crown - 0.005, z),
                (-width, -0.031, z),
            ]
        )
    shell.face(rows[0], (0, 0, -1), "seam")
    shell.face(rows[-1], (0, 0, 1), "seam")
    normals = [
        (0, -1, 0),
        (1, -1, 0),
        (1, 0, 0),
        (1, 1, 0),
        (0, 1, 0),
        (-1, 1, 0),
        (-1, 0, 0),
        (-1, -1, 0),
    ]
    for first, last in zip(rows, rows[1:]):
        shell.bridge(first, last, "outer", lambda i, face: normals[i])
    replace_mesh(foot, shell.mesh("Handbrake cassette"), foot.data.materials[0])

    # Keep the original rubber grip and trigger silhouette. Use the dark
    # workshop-atlas finishes for the arm and grip, and a satin release button.
    mesh = lever.data
    uv = mesh.uv_layers.active.data
    for polygon in mesh.polygons:
        if polygon.center.y < 0.158:
            u, v = 0.270, 0.545
        elif (
            polygon.center.y > 0.265
            and max(abs(mesh.vertices[j].co.x) for j in polygon.vertices) < 0.011
        ):
            u, v = 0.865, 0.700
        else:
            u, v = 0.522, 0.175
        for li in polygon.loop_indices:
            point = mesh.vertices[mesh.loops[li].vertex_index].co
            uv[li].uv = (
                u + 0.005 * sin(23 * point.y),
                v + 0.014 * sin(25 * point.x + 4 * point.z),
            )


def fit_artist_controls(output):
    import bpy
    from pathlib import Path
    import sys

    sys.path.insert(0, str(Path(__file__).resolve().parent))
    scene = bpy.context.scene
    fit_handbrake_trim(scene.objects["Brake foot"], scene.objects["Handbrake"])
    cast = scene.objects["Castings"]
    reset_bank = scene.objects.get("Console reset casting")
    mode_bank = scene.objects.get("Console selector casting")
    if reset_bank is None or mode_bank is None:
        # The castings are disconnected islands in the original Khepri mesh.
        # These planes fall in the measured gaps between them. Move both
        # printed legends with their own bezels and retain the steering column.
        def select_islands(test):
            bpy.ops.object.select_all(action="DESELECT")
            bpy.context.view_layer.objects.active = cast
            cast.select_set(True)
            bpy.ops.object.mode_set(mode="EDIT")
            bpy.ops.mesh.select_all(action="DESELECT")
            bpy.ops.object.mode_set(mode="OBJECT")
            for vert in cast.data.vertices:
                vert.select = test((cast.matrix_world @ vert.co).x)
            bpy.ops.object.mode_set(mode="EDIT")

        def separate(label, test):
            objects = set(scene.objects)
            select_islands(test)
            bpy.ops.mesh.separate(type="SELECTED")
            bpy.ops.object.mode_set(mode="OBJECT")
            (result,) = set(scene.objects) - objects
            result.name = label
            return result

        reset_bank = separate("Console reset casting", lambda x: -0.095 < x < 0.077)
        mode_bank = separate("Console selector casting", lambda x: 0.077 < x < 0.30)
        select_islands(lambda x: x < -0.095)
        bpy.ops.mesh.delete(type="VERT")
        bpy.ops.object.mode_set(mode="OBJECT")

    swap = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0))).to_4x4()
    for name, members, original, target, rotation in (
        (
            "Console reset installation",
            (reset_bank, scene.objects["ResetButton"]),
            OLD_RESET,
            RESET,
            PANEL_ROT,
        ),
        (
            "Console selector installation",
            (mode_bank, scene.objects["ModeButton"]),
            OLD_MODE,
            MODE,
            PANEL_ROT,
        ),
        (
            "Console brake installation",
            (scene.objects["Brake foot"], scene.objects["Handbrake"]),
            OLD_BRAKE,
            BRAKE,
            BRAKE_ROT,
        ),
    ):
        mount = scene.objects.get(name)
        if mount is None:
            mount = bpy.data.objects.new(name, None)
            scene.collection.objects.link(mount)
            mount.empty_display_size = 0.07
            for obj in members:
                rest = obj.matrix_world.copy()
                obj.parent = mount
                obj.matrix_parent_inverse = Matrix.Identity(4)
                obj.matrix_basis = rest
        install = (
            Matrix.Translation(target)
            @ rotation.to_4x4()
            @ Matrix.Translation(-original)
        )
        mount.matrix_world = swap @ install @ swap
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path(output).resolve()), compress=True, relative_remap=False
    )


if __name__ == "__main__":
    import sys

    fit_artist_controls(sys.argv[sys.argv.index("--") + 1])
