Canyon escarpments

The four sector assets are imported directly by the Aztec Unity project. Their
instances live under the two original canyon culling roots and the two hill
groups. Each section has three visual LODs and fixed stone collision. Stone and
distant creepers share one opaque material. Along the drive, the near and middle
LODs also draw the riverbank ferns and trailing pepper in a single batch per
planted section. The middle section of the zipline bank keeps the original
Default2 collision assignment.

Canyon guide.npz contains the transformed authoring surfaces of the 105 wall
rocks, their tier and collision classifications, and the hill-climb road. The
seven isolated rocks in the river are separate scenery. Positions are in Unity
world metres. The zipline pedestal takes its top grade from the road. The inward-
facing terrace follows the hill-climb shoulder. Its visible mesh includes the road
face and a narrow return at the crest. The full outboard slope remains in the fixed
collider. Ferns along the crest are rooted against both detailed LODs. The
zipline planting tool clears the graded driving line, finds the dirt/rock seams
and grounds the staggered tree groups against the dirt and visible rock LODs.
On the hidden downhill slope the trees take their planting grade from the collider.

To bake geometry, run python ArtSource/OutdoorCliffs/bake_cliffs.py from the
repository. It uses NumPy, SciPy, scikit-image and meshoptimizer. To bake the
textures, run python ArtSource/OutdoorCliffs/bake_surfaces.py with Pillow,
NumPy and SciPy. Refresh Unity to update existing instances. The Tools > Aztec
> Exterior > Install canyon escarpments menu installs the four sectors in the
world scene, retires the original wall renderers/colliders and fits the approach
planting. To refit just the plants, use Tools > Aztec > Exterior > Refit zipline
approach planting in the open world scene.

After regenerating both the cliffs and ArtSource/CanyonRiver/bake_rapids.py
output, run python ArtSource/OutdoorCliffs/canyon_evening.py from the repository
with NumPy and embreex. This final pass lowers the entire zipline rim and the
top of the adjoining climb, then traces sunset and skylight into the cliff and
river vertex colours. It needs fresh exports for both banks, Upper ascent and
Canyon river. For iteration, --source can point to a folder containing copies
of those four raw files. Do not mix lit and unlit inputs.

The scene's treetopbillboards are fitted to the lowered crest. If the profile
changes, recheck the trees from both ends of the cable. Refresh Unity, export
the road and evening canopy with AztecRoadLightExport, then regenerate the
affected ground sections and canopy using the Riverbank lighting tools.

The two image-generated source tiles are Karst bedding.jpg (a 24-metre
orthographic sample of buff, grey-streaked cenote limestone with eroded beds)
and Climbing leaves.jpg (a dense hanging mat of olive broadleaves and fern
tips). The surface bake quilts their borders and packs the vegetation breakup
mask into the rock's alpha. Baked vertex colour carries the evening illumination
and broad plant coverage. Both projected surfaces share the same opaque pass.
