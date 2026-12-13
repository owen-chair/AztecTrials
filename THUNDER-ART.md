# Thunder pickup

The four trucks in Aztec Trials inherit the same visual meshes. The right-hand driver operates the vehicle and grapple, the front-left passenger operates the single-barrel autocannon, and the empty flat bed carries five passengers. Its two rails run along the sides, leaving the rear edge open.

## Right-hand-drive cabin

The truck uses the Khepri buggy’s live green instrument face, glyphs, switch legends, reset and transmission buttons, click sound and centre handbrake. The upper dashboard is a single textured charcoal moulding with a cut-through opening, sloping shoulders and a shallow sun hood. A thin gasket seats the glass in that opening. The steering wheel uses a 386 mm matte rubber rim, three dark spokes and an enclosed olive hub. Its shroud meets the fascia below the cluster. The switch plate sits 3 mm into the level, driver-side top of the console, with a 28 mm olive strip between the plate opening and the front of the handbrake channel. The red RESET is closest to the lever. AUTO/MANUAL sits forward of it. The buttons keep their original legends, cap travel and two-second holds. The olive console extends straight into the dashboard below the charcoal lip. Each LOD has one combined interior trim mesh. The dashboard, seats, inner door panels, footwells and controls share a local visibility switch. The truck enables them on confirmed entry into either front station and hides them when the occupant exits. Players in the bed and on foot see the exterior and glass.

The forward end of the centre console folds up at 45° along the front edge of the horizontal switch panel. The grapple face follows that incline and shares the width, centreline and 3 mm recess of the panel below. The console sides continue to the dashboard, where a short charcoal lip follows the existing sill. The left hand slides the 62.5 mm red knob along its 120 mm guide while the right hand aims. The knob follows the hook on launch, release, a miss or a reset. [Side view of the fold](images/thunder/cabin/grapple-console-side.jpg) · [Driver’s view](images/thunder/cabin/grapple-slide.jpg) · [Upper stop and dashboard joint](images/thunder/cabin/grapple-console-junction.jpg)

The passenger’s straight firing grip mounts beneath the glovebox, centred between the knees for either hand. Its red thumb button travels 4 mm. The two-second CROSSHAIR switch sits on the passenger edge of the console. Both controls use the body atlas. The driver’s grapple sight and the passenger’s head-directed sight share the original 16-vertex, eight-triangle mesh and an unlit, single-pass overlay material with blending disabled. [Passenger grip and switch](images/thunder/cabin/gunner-grip-detail.jpg) · [Passenger sight](images/thunder/cabin/passenger-head-sight.jpg) · [Driver sight](images/thunder/cabin/driver-grapple-sight.jpg)

The barrel slides on its own pivot at all three LODs. A flush, single-pass green LCD above the passenger’s CROSSHAIR button shows five rounds and the reload cycle. The display pages are baked by `ArtSource/Thunder/cannon_display.py` using the project font. The impact puff reuses the Pyramid buggy’s engine plume atlas and shader. [Firing preview with audio](images/thunder/cannon/cannon-preview.mp4) · [Passenger console](images/thunder/cannon/cannon-magazine.jpg)

Smoke rises through the bonnet intake below 50% hull. Below 20%, the smoke thickens and hot cinders appear. The wreck uses the Pyramid buggy’s one-shot fire, rolling smoke and debris. The emitters share the buggy’s two particle atlases. [Engine at 10% hull](images/thunder/damage/engine-at-ten-percent.jpg) · [Wreck burst](images/thunder/damage/wreck-burst.jpg)

A padded armrest sits behind the recessed handbrake. Two lidded compartments fit around the back of the console, with two canvas pouches below the rear window. The compartments are fixed trim. The front buckets use the existing seat mounts and upholstery.

[Driver’s seated view](images/thunder/cabin/console-driver.jpg) · [Passenger’s seated view](images/thunder/cabin/console-passenger.jpg) · [Console overview](images/thunder/cabin/console-overview.jpg) · [Driver’s view of the recessed controls](images/thunder/cabin/console-detail.jpg) · [Behind the seats](images/thunder/cabin/rear-storage.jpg)

The instrument face is centred at 1.770 m above the chassis origin, tilted 22°, with the steering pivot at 1.5395 m. Both the calibrated driver eye and the tracked ClientSim head have a clear forward sightline. Geometry checks swept the wheel through a full turn and sampled 4,686 active readout points from 54 eye positions. The printed labels and live readouts remained visible. The wheel clears the dash by at least 104 mm and the display gasket by at least 141 mm. At each LOD, 154 downward probes and 23,328 rays from the seats to the front tyres found closed footwells.

Editor ClientSim exercised the live speed, gear and RPM display while steering, both clock states, the handbrake, a canceled selector press, a full two-second press and the righting button. The live instruments update while either front seat is occupied locally. Exiting the station, respawning the player or wrecking the truck hides them. ClientSim tested the relocated controls on one production truck using simulated hand, squeeze and desktop mouse input. The handbrake retained its 27° travel. Each switch responded at its own visible cap, and the previous dashboard position had no active target.

## Truck engine audio

Each of the six forward gears has its own acceleration take. A gear change or a fresh press of the accelerator starts the matching take. A steady loop carries a long pull or a held gear, and backing off the pedal softens the exhaust. The truck sets pitch from live RPM. The engine sources retain 3D distance and panning, with Doppler disabled to keep the moving cab’s viewpoint stable. At most two sources play during a transition. The eight mono clips share 1.36 MiB of 32 kHz PCM across the trucks. [Listen to the six-speed drive from the driver’s seat](images/thunder/cabin-engine-drive.mp3).

The gear takes and cruising loop were edited from alexftw123’s in-car acceleration recording. The idle uses a settled section of mmplisskin’s Porsche recording. Both originals are CC0. [In-cabin acceleration](https://freesound.org/people/alexftw123/sounds/152661/) · [Porsche idle and revs](https://freesound.org/people/mmplisskin/sounds/90404/)

## Wheels and suspension

The tyres have a 1.25 m outside diameter and a 454 mm section width. With the wheels straight, the outer shoulder sits 68 mm beyond the flare at each axle. That is 15% of the section width on both sides. The main concept view set the diameter. Its smaller side inset depicts a smaller tyre relative to the wheelbase.

![Approved concept, previous truck and updated wheels from the locked camera](images/thunder/ride/concept-and-wheels.jpg)

The upper shock eyes sit at the arch crowns, 347 mm higher at the front and 236 mm higher at the rear. The lower mounts follow the wishbones. The dampers telescope and the coils compress as the hubs move. The front and rear wheel wells have enough room for the larger tread at full compression, extension and steering lock. [Front and rear coilovers](images/thunder/ride/coilovers.jpg) · [Flare overhang](images/thunder/ride/tyre-overhang.jpg) · [In the world](images/thunder/ride/world.jpg)

All three Blender LODs cleared 2,400 sampled tyre poses in total across 365 mm of travel and ±44° of front steering. In the isolated Unity editor, all four trucks had four grounded tyres. The largest measured parked tyre-to-ground gap on the driven truck was 0.6 mm. A scripted ClientSim drive covered 12.24 m, exercising wheel spin, individual front steering angles, braking and 162 mm of suspension movement. Destruction and respawn also passed.

## Body seams and rear bumper

The running board turns up into the sill and front wing. Each side has two boxed mounts on the frame. Inside the front arches, a continuous wheel tub closes the view into the body around the coilover. The roof edge and its recessed centre now face outwards along the entire surround. The inner window frames also have visible returns at the middle and far LODs.

The upper bedside narrows towards the lamp. At the tail its outside edge moved in by 165 mm per side compared with the projecting cap in the reported view. The lens follows the rear chamfer with a 4 mm seal. The grab rail lands on the same top flange on either side of the bed. The rear bumper rises at the corners to meet the bedsides below the lamps. Its outer corner sits further inboard than the concept. Its centre meets the open bed threshold, and the numberplate and bracket have been removed. The close-ups below use the same Unity camera and lighting for each pair. The wheel is hidden only in the neutral underside inspection views.

[Running board and wheel well](images/thunder/seams/arch-and-step.jpg) · [Bumper and roof](images/thunder/seams/bumper-and-roof.jpg) · [Rear corner from above](images/thunder/seams/bedside-top.jpg) � [Rear profile against the concept](images/thunder/seams/bumper-profile.jpg) · [Underside construction](images/thunder/seams/construction.jpg) · [Aztec scene views](images/thunder/seams/in-world.jpg)

The isolated Unity editor loaded all four truck instances and retained the mesh references, seat and equipment bindings. Only the three body mesh entries changed in the baked Unity asset. Editor Play Mode exercised destruction and respawn. The new front liners cleared 820 sampled poses of the moving arms, springs and dampers. With all three LODs assembled, the wheel and turret clearance sweeps covered 2,400 and 2,664 poses respectively.

## Intake, bonnet and wheel arches

The triangular air intake sits in the fixed panel between the door and the rear bonnet seam. The panel follows the bonnet edge and the mesh sits 15 mm below the painted face. The near LOD has open perforations and a backing plate. The two lower LODs use the shared grille atlas in the same recess. Ahead of the bonnet intake, the centre profile descends through 6.8° to 12.1° before a 36.4° leading chamfer over the grille. Across the crown, the upper front flare matches the rear plate’s side profile. Its vertical depth runs from 165 to 168 mm, with the higher spring clearance behind it. The front repeater sits on a forward-facing facet. The raised rear opening meets the bedside at each LOD. [Current concept comparison](images/thunder/flare-and-vent/concept-and-model.jpg) · [Front wing in Aztec Trials](images/thunder/flare-and-vent/front-wing-in-world.jpg)

The close-ups use the original wheel-registered camera. Each column is a uniform crop of the same part of the frame. The arch overlay follows the physical edges of the mounting flange, armour folds and tyre openings. [Panel comparison](images/thunder/detail/panel-comparison.jpg) · [Wheel-arch overlay](images/thunder/detail/arch-overlay.jpg) · [Bonnet cross-sections](images/thunder/detail/bonnet-sections.png) · [Mirror and bonnet close-ups](images/thunder/detail/joints.jpg) · [Front and rear arch close-ups](images/thunder/detail/arch-details.jpg) · [Neutral mesh](images/thunder/detail/neutral.jpg) · [True side](images/thunder/detail/side.jpg) · [In the world](images/thunder/detail/world.jpg)

In the main concept view, the front sloping cheek improved from 15.9 to 2.3 pixels of median contour deviation. At the rear, the mounting edge improved from 29.6 to 0.7 pixels and the tyre opening from 21.4 to 0.7 pixels. The smaller side illustration shows a lower rear opening. Against that inset the deviation grew from 2.5 to 7.9 pixels. The rear arch follows the main view. [Side inset comparison](images/thunder/detail/arch-side.jpg) · [Measurements](images/thunder/detail/arch-metrics.json)

The isolated Unity editor loaded all four production truck instances with their existing mesh references. At that stage the nominal wheel radius was 0.4747345 m. Across the three LODs, the assembled body cleared 2,400 wheel poses and 2,664 turret poses in Blender. Unity passed all 144 pane-winding checks. The editor Play Mode test exercised destruction and respawn through the truck controller. The current visual refinement was accepted in the editor.

## Earlier cab and front-body contour study

The previous generator varied the bonnet slope continuously in two directions and raised the outer shoulder beside the windscreen. The new cross-sections set the cowl, mid-bonnet, brow and nose separately. The bonnet runs from the scuttle through a raised centre pressing, two longitudinal creases and flatter shoulder planes. The intake is a backed opening in that pressing. A folded leading edge lands on the grille frame. The wings wrap into the sloping lamp brows and the thick front flares return into the wheel wells. The paired circular reflectors sit inside a single angular pocket on each side. A folded radiator support closes the gap above the bumper and clears the existing fairlead.

The previous aperture used rounded outlines with 78–104 mm corner radii and smoothed successive bevel bands. The revised surrounds use straight panel runs with local chamfers. The cab has flat A-pillar faces, trapezoidal glass openings and short corner chamfers. The rear roof corners meet inclined side panels beside the bed rails. The raised outer eaves taper into a recessed pad under the original turret ring. Its seating surface is 2.327 m above the chassis origin. Each glass pane is a single outward-facing opaque surface with baked reflections, backface culling and shadow casting off. The interior retains the right-hand steering wheel and its original station alignment.

The 1500 × 940 Unity camera is at chassis coordinates (11.1057, 2.3870, 10.1547) m, looking at (0.0574, 1.3914, 0) m with a 16.4059° vertical field of view. Wheel hubs, contact extents and longitudinal perspective cues determined the camera before editing. The near hubs land within two source pixels, and the partly obscured far-front hub differs by 16 pixels. The hidden rear hub was excluded. The reference image uses one uniform scale and translation. All iterations use the same Unity studio pose, lighting and camera.

The table records the earlier angular rebuild. It shows the median two-way distance between the hand trace and actual projected mesh edges, measured in pixels of the original 1672 × 941 artwork. The reference itself is generated and its main view and side inset give slightly different proportions. Small distances reflect agreement at this camera and depend on the edge selected. [Camera registration](images/thunder/contours/calibration.jpg) · [Structural overlay](images/thunder/contours/registered.jpg) · [All feature measurements](images/thunder/contours/errors.csv)

| Structural contour | Before, px | After, px |
| --- | ---: | ---: |
| Bonnet shoulder | 69.0 | 4.1 |
| Longitudinal bonnet crease | 65.3 | 7.1 |
| Bonnet leading edge | 51.4 | 7.7 |
| Headlight pocket | 54.3 | 1.5 |
| Grille perimeter | 37.9 | 2.2 |
| Roof outline | 38.5 | 19.5 |
| Near windscreen edge | 52.2 | 23.1 |
| Far windscreen edge | 72.9 | 30.9 |
| Windscreen base | 50.1 | 31.6 |
| Side window | 34.2 | 17.1 |

At the time of that comparison, the largest differences were the cab height and the tyre-to-wheelbase ratio. Raising and advancing the glass further would cut into the lower seated sightline or the turret’s downward sweep. That model had a 0.4747345 m contact radius, 418 mm tyre width and 3.3892 m wheelbase. The updated wheels above address the tyre difference. The original ring and single-barrel mount also give the roof equipment a different silhouette.

## Earlier contour study gallery

| Matched studio views | Details | Production world |
| --- | --- | --- |
| [Before and after](images/thunder/contours/before-after.jpg) | [Bonnet and shoulder creases](images/thunder/contours/contours-shoulders.jpg) | [Jungle camp](images/thunder/jungle-front.jpg) |
| [Neutral geometry](images/thunder/contours/release-clay-target.jpg) | [Windscreen and A-pillars](images/thunder/contours/contours-cab.jpg) | [Right-hand driver](images/thunder/driver.jpg) |
| [True front](images/thunder/contours/release-front.jpg) | [Grille, lamps and bumper](images/thunder/contours/contours-fascia.jpg) | [Front passenger](images/thunder/gunner.jpg) |
| [True side and concept inset](images/thunder/contours/side.jpg) | [Front and rear arches](images/thunder/contours/contours-arches.jpg) | [Temple lighting](images/thunder/temple.jpg) |
| [Matte front](images/thunder/contours/release-clay-front.jpg) | [Door and sill](images/thunder/contours/contours-side.jpg) | [Four trucks](images/thunder/fleet.jpg) |
| [Matte side](images/thunder/contours/release-clay-side.jpg) | [Steering lock and suspension](images/thunder/steering-lock.jpg) | [Grapple deployed](images/thunder/grapple.jpg) |
| [Truck LODs](images/thunder/lods.jpg) | [Coilover linkage](images/thunder/suspension.jpg) | [Empty flat bed](images/thunder/bed.jpg) |

## Imported cost

| Approximate distance | Wheel treatment | Vertices outside / in cab | Triangles outside / in cab | Renderers outside / in cab |
| --- | --- | ---: | ---: | ---: |
| Under 3.5 m | Full tread and original recessed hub | 97,282 / 64,745 | 70,176 / 41,608 | 12 / 15 |
| 3.5–5 m | Full wheels on the medium-detail body | 52,872 / 31,419 | 45,680 / 22,165 | 12 / 9 |
| 5–7.5 m | Original hub and simpler centre and shoulder tread blocks | 48,116 / 31,419 | 41,200 / 22,165 | 12 / 9 |
| 7.5–15 m | Textured tread and a simplified recessed hub with eight openings | 34,256 / 31,419 | 27,376 / 22,165 | 12 / 9 |
| Beyond 15 m | Reduced wheel with printed lug nuts and textured body details | 21,096 / 18,372 | 16,248 / 12,543 | 12 / 8 |

Unity selects the body and wheel meshes by projected size. Both groups share a reference point. At a 60° vertical field of view and LOD bias 2, the wheels switch at about 5, 7.5 and 15 m. At 90° and the same bias, the wheel transitions are about 2.9, 4.3 and 8.7 m. The body still switches at 3.5 and 15 m in the 60° view. The first two wheel meshes share the same recessed steel pressing, raised centre, rim lip and eight lug nuts. [Matched wheel views](images/thunder/wheel-lod-hubs.jpg)

The counts include imported normal and UV splits and the stowed hook. Cabin instruments, crosshairs and effects are counted separately. The local driver and front passenger hide the wheels, suspension and turret housing while the barrel stays visible. The fixed suspension mounts and turret base share the existing suspension renderer. The printed details use the truck’s existing 2048 × 2048 atlas and material.

The previous and revised wheel counts are whole-frame ClientSim measurements from the same three camera positions, quality settings and truck placements. Each value is the median of 11 settled frames. The first column of counts records the earlier camp benchmark before the truck LOD work. [Matched camp screenshots](images/thunder/camp-lod-comparison.jpg)

| Camp viewpoint | Vertices before truck LOD work | Vertices with previous wheels | Vertices with revised wheels | Draws previous / revised |
| --- | ---: | ---: | ---: | ---: |
| Tent doorway | 441,421 | 232,024 | 243,905 | 141 / 141 |
| Beside the tent | 406,071 | 179,030 | 192,842 | 134 / 134 |
| Camp track | 333,480 | 220,979 | 224,064 | 110 / 110 |

## Earlier platform and client verification

The working project uses the editor-validated model. Two earlier local test exports made with Unity 2022.3.22f1 and VRChat Worlds SDK 3.10.4 contained all 23 truck meshes, the shared compiled shader and matching truck Udon bytecode. Their isolated scene had a different active flag on an unrelated network event object. They served as asset checks only. The table measures their compressed textures against the Blender source in 8-bit colour levels per channel.

| Local test export | Bundle bytes | Atlas format | Atlas bytes | Mean atlas error |
| --- | ---: | --- | ---: | ---: |
| Windows | 49,059,726 | DXT1 | 2,796,216 | 0.88 |
| Android | 50,118,380 | ASTC_RGB_6x6 | 2,497,712 | 0.40 |

- All three LODs cleared 2,400 sampled wheel poses and 2,664 sampled turret poses in Blender. The dedicated cab sweep additionally sampled 4,392 turret poses per LOD. The original wheel and turret pivots, stations, chassis colliders, grapple and muzzle bindings are inherited by all four production trucks.
- The nominal seated height cleared 18/18 horizontal rays past the bonnet. At 70 mm below nominal, 4/18 horizontal and 18/18 rays at 3° elevation cleared it. Unity passed 144 pane-winding checks from 18 head positions. [Forward ray tests](images/thunder/contours/measurements/headlamp-and-horizon.json)
- The course envelope sampled 212 poses on 16 marked approaches, with 58,512 ceiling probes. The smallest swept turret margin was 0.408 m on the crushing-walls approach. The smallest margin with the turret level was 1.484 m.
- Two native Windows VRChat clients used scripted driver and gunner inputs. The clients reported 25 and 25 samples and ammo lows of 827 and 827 from 900. Both observed separate wheel steering, wheel spin, moving suspension and grapple attachment followed by release. Both finished with zero halted Udon behaviours. ClientSim verified that destruction hides the visible truck and respawn restores the hull to 1,000. [Native run](images/thunder/contours/measurements/native-clients.json)
- Standalone Quest frame times, tracked-headset comfort and a driven traversal of the entire course remain unverified. The performance samples above were collected on Windows.

## Editing

Open the [packed Blender source](ArtSource/Thunder/Thunder.blend) to edit the three LOD collections. The display wheels are linked copies. Named component origins and metre guides define the Unity coordinate frame. Export edits from the repository root with Blender on the command path.

```powershell
blender --background "ArtSource/Thunder/Thunder.blend" --python "ArtSource/Thunder/export_fbx.py" -- "AztecTrials/Assets/Editor/Thunder Authoring/Thunder.fbx"
```

The [cabin generator](ArtSource/Thunder/cabin_trim.py) builds the fixed trim in chassis coordinates. The [instrument fascia](ArtSource/Thunder/instrument_fascia.py) defines the aperture and its surrounding dashboard surface at each LOD. To regenerate its atlas, run `py -3.13 ArtSource/Thunder/Atlas.py "<output-directory>/Thunder Atlas.png"` with Pillow installed. The [editable Khepri controls](<ArtSource/Thunder/Khepri cockpit.blend>) contain the seven mounted control meshes, including the truck-specific steering wheel, column shroud and display seal. The [wheel and seal builder](ArtSource/Thunder/workshop_wheel.py) regenerates the truck-specific shapes on the editable assembly. The [console layout](ArtSource/Thunder/console_layout.py) defines the switch mounts, handbrake pivot and grapple detents exported to Unity. The [grapple pod generator](ArtSource/Thunder/grapple_pod.py) builds the recessed face and moving carriage. The tunnel generator joins the face to the level deck and the dashboard sill. After adjusting that layout, run the following command and regenerate the coachwork with the same layout. To rebake the control meshes, export from the repository root and select the resulting file in **Aztec Trials → Rebake cockpit mechanisms...**.

```powershell
blender --background "ArtSource/Thunder/Khepri cockpit.blend" --python-exit-code 1 --python "ArtSource/Thunder/console_layout.py" -- "ArtSource/Thunder/Khepri cockpit.blend"
blender --background "ArtSource/Thunder/Khepri cockpit.blend" --python-exit-code 1 --python "ArtSource/Thunder/export_cockpit.py" -- cockpit.json
```

**Aztec Trials → Rebuild cabin controls** fits the existing shared meshes and updates the four truck instances, including their Aztec course-clock references.

Use **Aztec Trials → Rebake Thunder meshes from FBX** to update existing Unity mesh sub-assets in place. To regenerate the three body LODs and four wheel LODs, put `Thunder Atlas.png` in the output directory and run Blender with `--background --python ArtSource/Thunder/make_thunder.py -- <output-directory>`. Inspect new visual revisions in a separate Unity editor using the production prefab, locked cameras and material settings. [Cab and bed](ArtSource/Thunder/cab_and_bed.py) · [Front panels](ArtSource/Thunder/front_body.py) · [Running gear](ArtSource/Thunder/running_gear.py) · [Atlas](ArtSource/Thunder/Atlas.py) · [Distance textures](ArtSource/Thunder/lod_atlas.py)

[Production prefab](<AztecTrials/Assets/prefabs/Aztec Truck.prefab>) · [Authoring FBX](<AztecTrials/Assets/Editor/Thunder Authoring/Thunder.fbx>) · [Unity meshes and material](AztecTrials/Assets/Models/AztecThunder) · [Controls, networking and ownership](TRUCKS.md)
