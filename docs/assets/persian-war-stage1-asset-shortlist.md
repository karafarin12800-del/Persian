# Persian War — Stage 1 3D Asset Shortlist (Android)

Research date: 2026-12-21  
Target source branch: `feature/pw4-imported-tactical-soldier-20261221`  
Scope: Stage 1 residential city, surface materials, trees, and alien enemy faction.

This is a vetted shortlist, not a claim that the assets have already been placed into the live map. Keep the existing `Persian-war4` camera, road layout, player spawn, collision volumes, and gameplay scripts unchanged while assets are integrated incrementally.

## 1. Buildings and houses

### Primary high-detail option — Quaternius Downtown City MegaKit
- Source: https://quaternius.itch.io/downtown-city-megakit
- Official pack page: https://quaternius.com/packs/downtowncitymegakit.html
- License: CC0.
- The pack contains 300+ modular pieces; the Standard tier provides 153 free models. The source tier contains Unity/URP, Godot, and Unreal implementations.
- The shooter asset library contains three ready-assembled building GLBs:
  - `q-downtown-building-small-1.glb` — approx. 18.3k triangles, 6.1 MB, embedded PBR textures.
  - `q-downtown-building-medium-2-001.glb`
  - `q-downtown-building-large-2.glb`
- Direct sample: https://github.com/Touhid-HZ/shooter-asset-library/blob/main/assets/buildings/q-downtown-building-small-1.glb
- Use these as a small number of close/hero buildings, not as dozens of unique high-detail assets. Verify LODs, collider simplification, texture compression, and draw calls before mass placement.
- Visual limitation: the pack has a Boston/NYC brick style. To keep Persian War's identity, add restrained turquoise tile bands, plaster/limestone variants, Persian window/arch trims, and recolor selected materials rather than copying the pack's palette unchanged.

### Lightweight residential option — Kenney City Kit (Suburban)
- Source: https://kenney-assets.itch.io/city-kit-suburban
- License: CC0 1.0; 35+ models in FBX, OBJ, DAE, STL, and glTF; Unity compatible.
- Includes house/building variants, fences, trees, and driveways.
- Important import caveat: the isolated GLB copy `k-city-suburban-building-type-a.glb` in the repackaged shooter library references an external `Textures/colormap.png`. Do not import that isolated GLB without its original texture atlas. Prefer the complete original Kenney pack or package the matching colormap with the model.
- Use this set for repeated low-poly background homes after confirming the texture atlas and material assignment.

## 2. Ground and road surface materials

All three recommended materials are CC0 PBR assets from ambientCG. Download the 1K-JPG maps for Android; do not use 4K/8K textures on the mobile build.

- Road asphalt — Asphalt 033: https://ambientcg.com/view?id=Asphalt033 (1K-JPG archive approx. 9 MB).
- Grass/lawn — Grass 001: https://ambientcg.com/view?id=Grass001 (1K-JPG archive approx. 10 MB).
- Sidewalk/curb concrete — Concrete 047 A: https://ambientcg.com/view?id=Concrete047A (1K-JPG archive approx. 8 MB).
- Optional patched street surface — Road 001: https://ambientcg.com/view?id=Road001 (1K-JPG archive approx. 7 MB).

Implementation notes:
- Keep road markings, zebra crossings, and lane geometry as separate decals/meshes above the asphalt material so they remain sharp.
- Use Asphalt 033 for asphalt, Concrete 047 A for sidewalks/curbs, and Grass 001 for lawn patches.
- On Android, compress imported maps using ASTC or ETC2, cap the source at 1K, use shared materials, and avoid per-tile material instances.
- Verify that the selected mobile shader reads the intended albedo/normal/roughness maps. The current mobile-lit shader only exposes albedo/emission, so normal-map support may need a targeted shader enhancement before using the full PBR set.

## 3. Trees and vegetation

### Primary mobile option — Kenney Nature
- Source catalog and asset files: https://github.com/Touhid-HZ/shooter-asset-library/tree/main/assets/nature
- Original creator: Kenney; CC0.
- The library lists 329 Kenney Nature models. Recommended low-cost trees:
  - `k-nature-tree-detailed.glb` — approx. 402 triangles.
  - `k-nature-tree-oak.glb` — approx. 196 triangles.
  - `k-nature-tree-pinetalla.glb` — approx. 78 triangles.
  - `k-nature-tree-palmtall.glb` — approx. 190 triangles.
- These GLBs carry their own per-material base colors and do not require external texture images. They are lightweight for repeated Android placement.
- Use a controlled green/brown palette, vary scale/rotation, and create two LOD levels for close vs. distant trees.

### Higher-variety option — Quaternius Textured LowPoly Trees
- Source: https://quaternius.itch.io/textured-lowpoly-trees
- License: CC0; 45 models and 18 leaf/bark textures; FBX/OBJ/Blend formats.
- Import the complete source pack with its texture files. Do not assume the flattened GLB samples in third-party catalogs include all original texture dependencies.

## 4. Alien and sci-fi enemy models

### Recommended combat set — Quaternius Sci-Fi Essentials Kit
- Source: https://quaternius.itch.io/sci-fi-essentials-kit
- License: CC0; includes 60+ models in the full/source kit, with animated robot enemies; FBX/OBJ/glTF.
- The source implementation targets Unity URP 2022.3.4, but materials and shaders still need checking against this project's renderer and Android target.
- Three actual GLB candidates inspected from the CC0 shooter asset library:

| Enemy role | GLB | Triangles | Rig | Available clips |
|---|---|---:|---:|---|
| Flying scout/drone | `q-scifi-ess-enemy-eyedrone.glb` | ~3,530 | 8 joints | Attack, BackFlip, Charging, Hit, Idle, Look |
| Armored walker | `q-scifi-ess-enemy-quadshell.glb` | ~7,494 | 28 joints | Attack, Charge, Hit, Idle, Look, Run, TurnOff, Walk |
| Heavy/boss unit | `q-scifi-ess-enemy-trilobite.glb` | ~8,338 | 20 joints | Attack, AttackAuto, Hanging, Hit, Idle, Look, Run, TurnOff, Walk |

- Source files:
  - https://github.com/Touhid-HZ/shooter-asset-library/blob/main/assets/sci-fi/q-scifi-ess-enemy-eyedrone.glb
  - https://github.com/Touhid-HZ/shooter-asset-library/blob/main/assets/sci-fi/q-scifi-ess-enemy-quadshell.glb
  - https://github.com/Touhid-HZ/shooter-asset-library/blob/main/assets/sci-fi/q-scifi-ess-enemy-trilobite.glb
- These are mechanical/sci-fi enemies rather than humanoid aliens. They are a strong fit for drone, heavy walker, and boss roles. Preserve the animation/rig and tint their accent colors toward the game's dark teal/cyan enemy faction.

### Humanoid alien option — Quaternius Toon Shooter Game Kit
- Source: https://quaternius.itch.io/toon-shooter-game-kit
- Official page: https://quaternius.com/packs/toonshootergamekit.html
- License: CC0; 70+ models, characters, enemies, and environment pieces.
- Candidate `q-toonshooter-b-alien.glb`: approx. 7,676 triangles, 43-bone humanoid rig, with Death, HitReact, Idle, Punch, Run, Wave, and Weapon clips.
- Related enemy variants in the same library: `q-toonshooter-b-demon.glb`, `q-toonshooter-b-orc.glb`, `q-toonshooter-b-yeti.glb`. These share the same 43-joint animation structure and may be adapted as brute/scout variants; they are more stylized/cartoonish than the mechanical sci-fi set.
- Alien GLB: https://github.com/Touhid-HZ/shooter-asset-library/blob/main/assets/enemies/q-toonshooter-b-alien.glb

### Alternative variety pack — Polyy.AI 3D Aliens
- Source: https://polyyai.itch.io/3d-aliens-pack
- License: CC0; 16 alien characters, about 4k triangles average, 52-bone Mixamo humanoid rig, and 20 animations each.
- The listed animations are mostly idle, talk, gestures, sitting, dancing, and zero-gravity floating; it does not include the same combat/run set as the Quaternius shooter alien. Better for alien NPCs or after retargeting combat clips, not the first choice for the current gunfight enemies.

## 5. Integration order recommended

1. Add Asphalt/Grass/Concrete 1K PBR surfaces to shared mobile materials and validate the existing markings/curbs.
2. Replace 1–2 foreground buildings with the detailed Downtown City GLBs; retain a low-poly background set and simplify colliders.
3. Replace the main visible tree with Kenney's detailed/oak tree and add a pine/palm variant for controlled variation.
4. Integrate EyeDrone, QuadShell, and Trilobite as new enemy classes; retarget their attack/run/hit/death clips to the existing enemy AI and health logic.
5. Integrate the humanoid Quaternius alien as the standard enemy infantry only after checking weapon hand sockets and the shooting pose.
6. Build APK, inspect Unity import/material warnings, test on Android, and keep the existing enemy/player prefabs as fallback until device validation succeeds.

## License and source notes

The selected models in the linked shooter asset library are catalogued as CC0 assets originating from Kenney and Quaternius. The original ambientCG PBR materials are CC0. The full list of pack sources and license statements is in:
- https://github.com/Touhid-HZ/shooter-asset-library/blob/main/ATTRIBUTION.md
- https://github.com/Touhid-HZ/shooter-asset-library/blob/main/LICENSE

No game scenes or gameplay code were changed by this research note.
