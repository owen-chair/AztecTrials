Aztec jungle palms

The five palm prefabs share a bark and frond atlas and one instanced material. The named forms, measured stem paths, radii and crown sizes live in palm_forms.py. Their original planting positions and prefab orientations define the coordinate frame. The near meshes retain the existing root renderers on the four FBX prefab variants.

Run the generator from the repository root with Python 3.10+, NumPy and Pillow.

python ArtSource/Palms/build_palms.py AztecTrials

In Unity choose Tools > Environment > Import Palms. The generator writes to the project's Temp/PalmAuthoring directory. The importer updates the meshes, textures, materials and five prefabs in place. The shared cutout shader uses the forest’s world-space sun direction and hemisphere colours. The Plant Material Shade Tool can assign the sibling Palm Canopy_shade material.

Three mesh levels retain individual leaves. The far level keeps the stem in 3D and draws the crown from eight headings and two elevations. The 2048 × 1024 atlas stores leaf pigment and cutout coverage. A 512 × 256 linear texture stores the object-space normals for the far crowns. Both import with mipmaps and ASTC 6×6 compression on Android. LOD transitions occur at 48%, 24% and 9.5% projected height, subject to the camera and Unity’s LOD bias.

The fan and feather shapes take their cues from the palms of the Yucatán Peninsula. Centro de Investigación Científica de Yucatán, Palmas. https://www.cicy.mx/Documentos/CICY/Sitios/Biodiversidad/pdfs/Cap4/16%20Palmas.pdf

