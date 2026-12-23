# Third-party character assets

## Tactical Soldier (player character)

- Source repository: https://github.com/cktang88/3d-fps
- File: `public/assets/models/characters/soldier.glb`
- Original character/rig: **“FREE [Military Soldier] RIGGED” by BAMEN**, Sketchfab, Creative Commons Attribution 4.0 (CC BY 4.0): https://sketchfab.com/3d-models/free-military-soldier-rigged-e9c56308a67d4a3db62e914fafa4d198
- Animation clips: **Quaternius Universal Animation Library 1 & 2**, CC0: https://quaternius.com
- Additional locomotion clips: **100STYLE dataset** by Ian Mason, Sebastian Starke and Taku Komura, CC BY 4.0: https://zenodo.org/records/8127870
- The model includes a 78-joint humanoid rig and animation clips for idle, movement, aiming, shooting, reloading, melee and death. It is bundled in Resources as ordered Base64 text chunks and reconstructed locally at runtime; it does not require a model download after installation.

## glTFast

- Package: `com.atteneder.gltfast` version `6.14.1`
- Author: Andreas Atteneder / glTFast contributors
- License: Apache License 2.0
- Source: https://github.com/atteneder/glTFast

## Stage 1 environment and alien models

The following assets are bundled for the Stage 1 Android environment/enemy test pass. The model files are from the `Touhid-HZ/shooter-asset-library` catalogue, which identifies the original Kenney and Quaternius assets and their CC0 terms.

- Quaternius Downtown City MegaKit — `q-downtown-building-small-1.glb`, CC0: https://quaternius.com/packs/downtowncitymegakit.html
- Kenney Nature — `k-nature-tree-oak.glb`, CC0: https://kenney.nl/assets/nature-kit
- Quaternius Toon Shooter Game Kit — `q-toonshooter-b-alien.glb`, CC0: https://quaternius.com/packs/toonshootergamekit.html
- Quaternius Sci-Fi Essentials — `q-scifi-ess-enemy-eyedrone.glb`, `q-scifi-ess-enemy-quadshell.glb`, `q-scifi-ess-enemy-trilobite.glb`, CC0: https://quaternius.com/packs/scifiessentialskit.html
- AmbientCG Grass001 and Concrete047A 512×512 color previews, CC0: https://ambientcg.com/
- Asset catalogue and original source paths: https://github.com/Touhid-HZ/shooter-asset-library

The original GLB models and texture files are bundled into the application; there is no runtime third-party download. The building GLB is reconstructed from local text chunks before glTFast import. Asset copies are retained in the project for attribution and reproducibility.


## Additional Stage 1 residential houses and asphalt surface

- Kenney City Kit Suburban house models A, B and C: https://kenney-assets.itch.io/city-kit-suburban
- License: CC0 1.0. The copies bundled here have been converted to use a built-in cream plaster PBR base colour because the repackaged GLBs referenced an external colormap image not present in the source catalogue; their model geometry is retained.
- AmbientCG Asphalt003 1K Color map: https://ambientcg.com/view?id=Asphalt003
- License: CC0. Bundled as a 1K albedo map for the Stage 1 road material. Road markings remain separate geometry/decals.


### Additional tree variation
- Quaternius Textured LowPoly Trees — tree round, broad-canopy tree and pine GLBs: https://quaternius.itch.io/textured-lowpoly-trees
- License: CC0. The three lightweight GLBs are bundled locally in StreamingAssets and shared across the eight Stage 1 tree roots; existing occlusion and collision roots are preserved.


## Mint CC0 realistic vehicle models

- Source: Mint free 3D vehicle library — https://mint.gg/
- License: **CC0 1.0**, including commercial use; attribution is not required.
- Five static standard glTF 2.0 GLB vehicle meshes are bundled locally in `UnityProject/Assets/StreamingAssets/PersianWarStageOne/`:
  - 1990s Family Sedan
  - Silver Luxury SUV
  - Electric Pickup Truck
  - Electric Delivery Van
  - Supercar
- Each selected model is approximately 18,600–19,950 triangles and includes three embedded texture images. The files are ordinary GLB/glTF 2.0, without Meshopt, KTX2 or Draco required extensions.
- Source model pages:
  - Sedan: https://mint.gg/3d-model/9d427c92b969bace14d6a8feaa822a13d56051478535ccf874cef4186a0c63f4
  - SUV: https://mint.gg/3d-model/38b3b149411ead610c080575f6fa452e3200ccd548353f73524442b7cd57876b
  - Pickup: https://mint.gg/3d-model/bf70f50f6a764a89d4dfcd3c117e847947750f05ed20ff01c21bbf51b8b43371
  - Van: https://mint.gg/3d-model/c9af9356c88f4cb9d93891d597ad6efbbbce039c4082e62d17492d604bbe9a80
  - Supercar: https://mint.gg/3d-model/aaf9f259c48b347ee9a6cd24e5f0cbcd5926c8b4fe7af542b1937079cbb38166
- These are static environment props (not drivable vehicles); the meshes are loaded offline through the existing glTFast 6.14.1 runtime. They do not require new Unity packages or runtime network access.
