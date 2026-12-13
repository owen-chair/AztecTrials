Aztec riverbank understory

The six ground plants, two bank-edge plants and two understory beds share the meshes and cutout atlas in Assets/Models/azec/trees/riverbank. The Bank fringe children hold the original lip ferns, pepper runners and broadleaf colonies. The Bank understory children hold the interlocking shrub and fern beds and the plants rooted on shelves between them. Both are editable instances under the nine river sections.

Use Python 3.10 or newer with Pillow and NumPy to regenerate the artwork from the repository root.

    python ArtSource/Riverbank/build_banks.py AztecTrials

In Unity choose Tools > Environment > Import Riverbank Plants. This reads Temp/RiverbankAuthoring and updates the same mesh subassets, materials and prefabs. Placement belongs to the world scene and survives mesh regeneration.

The five outdoor driving surfaces and the temple plateau each use a 1024 × 1024 sunlight mask. The renderer projects the placed canopy, shelters, masonry and rock onto one world grid before cutting out the six overlapping sections. To update them after moving the canopy, open the world and choose Tools > Environment > Jungle river > Canopy shadows > 1. Export placed canopy. Run this command from the repository root.

    python ArtSource/Riverbank/road_light.py AztecTrials

The offline renderer uses NumPy, Pillow, SciPy and ModernGL with OpenGL 3.3. Choose 2. Apply finished road map to register each map on its section, then save the scene. To update leaf shade assignments, run the Plant Material Shade Tool with the outdoor ground meshes selected. It reads each section's canopy map and assigns Bank Leaves or Bank Leaves_shade. The scanned pigment and leaf veins are direction-neutral. The cutout shader applies the world-space evening light after each plant has been rotated.

ClientSim and world scene processing partition the existing occlusion areas into native LODGroups. Nearby plants share their detailed meshes and use one atlas sample. Each distant plant uses up to ten vertices around the combined silhouette of eight headings and three elevations. A patch packs the outlines and each instance's shade into one renderer. Patches in the same occlusion area share a static vertex buffer. The distant material also samples a small object-space leaf-normal atlas. Both eyes use the same view selection in stereo.

The edge meshes grow along local -Y before the imported planting rotation. Their crowns are placed at the soil surface. The leaf plates, stems and hanging tips are shaped in bank_forms.py and bank_fringe.py. bank_leaves.py prepares the individual leaves. bank_understory.py cups and overlaps the four cutout branches from understory-sprays.png on the existing plants and the two new bed meshes. The lower ten rows of the same 2048-pixel atlas each hold one plant's 24 distance views.

The original cutout artwork is understory-sprays.png. Its PNG Description metadata contains the prompt used with the built-in ImageGen tool.

Forest behind the banks

Run `python ArtSource/Riverbank/forest_interior.py` to rebuild the shared forest atlas. It uses the original shit_test_A treeline, the nearby leaf sprays, individual leaf scans and two depth slices of Tree 1. The three layers of foliage follow the existing soil surface. The tree slices use the same world-space sun direction as the surrounding growth.

In the open world use Tools > Environment > Jungle river > Refit forest interior. This updates the native meshes, material, river prefab and visibility bounds. The full river rebuild also generates them. The understory follows the existing visibility sectors. The more distant groves are grouped separately so they can still cover the horizon after the nearby plants unload.

The same operation plants the overhanging road canopy. AztecRoadCanopy fits nested Tree 1 prefabs into the existing visibility sectors, using the bank crests, the width of the driving lane and the lookout sightline to place their trunks.
