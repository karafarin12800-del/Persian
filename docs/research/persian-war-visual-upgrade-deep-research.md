# Persian War — Deep Visual Upgrade Research (Android / Unity)

Research date: 2026-12-21
Canonical playable baseline: `Persian-war4`
Research-only branch: `feature/pw4-imported-tactical-soldier-20261221`
Status: research and implementation plan only; no gameplay scenes or live prefabs changed by this document.

## Executive decision

Do not replace the game with the generated concept image or a pile of unrelated high-poly assets. Build a coherent real-time asset pipeline:
1. Use a rigged, armored soldier model with a Humanoid Avatar for the player.
2. Keep movement code authoritative and disable animation root motion for this controller-driven character.
3. Use a masked upper-body rifle pose plus two-hand IK to keep the weapon aligned with the hands and aim direction.
4. Use Quaternius animated robot enemies for flying/heavy enemy roles and a humanoid alien only after confirming its weapon-ready combat clips.
5. Upgrade the existing city incrementally with modular building facades, shared 1K PBR materials, low-poly trees, LODs, baked lighting, and limited real-time shadows.
6. Keep the existing isometric camera, player spawn, joystick, firing, health, ammo, wave logic, collision layout, and Stage 2 materials intact.

## A. Current repository inspection

The current canonical branch is `Persian-war4`, HEAD:
`6ac7afb89802e93f8b8bf89f75c4bd4ec77c8a27`.

Its latest GitHub Actions run at research time:
- Run ID: `50678896213`
- Workflow: Unity Android Build
- Run number: `1539`
- Result: success
- Commit message: "Upgrade Stage 1 Android city materials and facade detail"
- The commit is one commit ahead of the previously confirmed baseline `33b51bcc48da1876b65971151472c83f948d6498`.

The current codebase is a procedural Unity runtime presentation, not yet a conventional imported rigged-character project:
- `PlayerController.cs` creates the player visual through `StylizedCharacterVisual.Attach(...)`.
- `PlayerController.Update()` moves the player by changing the root Transform from joystick input and pins Y to the ground plane.
- `WeaponController.cs` creates/attaches the weapon visual and drives an aiming state through `CharacterRig.aiming`.
- `EnemyChase.cs` selects `CharacterStyle` and uses `CharacterModelFactory.Create(...)` for the enemy visual; it also mounts enemy weapons separately.
- The canonical branch tree has no imported `.fbx`, `.glb`, or `.gltf` character/weapon/building files under UnityProject/Assets. The visible models are created by code and small character sprite resources are also present.

This matters: a downloaded mesh cannot simply be dropped into the scene and be expected to inherit the current runtime behaviour. It needs a prefab adapter and explicit binding to the existing scripts.

## B. Player character — selected asset and animation approach

### First candidate: Poly Molly Soldier (male/female variants)
- Male: https://polymolly.dev/characters/soldier
- Female: https://polymolly.dev/characters/soldier-f
- License: Poly Molly Free License v1.2, commercial use, modification, and embedding in a finished game allowed; do not redistribute the raw asset as a standalone model.
- Model is an equipped soldier: helmet, plate carrier, field jacket, trousers, gloves, boots.
- Approx. 3,816 triangles (male) / 3,864 triangles (female) at default settings.
- 25-bone humanoid skeleton with Mixamo-compatible bone names.
- 14 built-in clips; additional Quaternius animation clips are available from the same model page.
- Unity package can arrive with a Humanoid Avatar (22 human bones mapped); FBX, GLB and Unity formats listed.

This is the best first test candidate because it has actual clothing and military silhouette at a mobile-friendly base mesh size, rather than a naked placeholder body. Its low-poly visual style is less photorealistic than the concept render; use material recoloring, modular armor, helmet visor, shoulder plates, knee pads, pouches, and restrained emissive accents to raise the visual quality.

### Animation source: Quaternius Universal Animation Library
- Official source: https://quaternius.itch.io/universal-animation-library
- 120+ animations, compatible with Unity and common humanoid rigs.
- Locomotion in eight directions, jog, sprint, crouch/crawl, combat/gun actions, and death.
- Includes root-motion and root-motion-disabled exports.
- CC0, including commercial projects.

Use the root-motion-disabled clips first because the current `PlayerController` directly changes the root Transform. Enabling root motion without redesigning movement would cause double movement, foot sliding, or displacement. The library's root-motion-disabled export is the correct integration path for the existing controller.

### Required player state machine

- Idle: weapon lowered, relaxed but ready.
- Jog/run: lower-body locomotion driven by joystick magnitude; character forward follows aim/facing direction, not blindly the movement vector.
- Strafe left/right and backpedal: use directional locomotion clips or a 2D blend tree.
- Aim/fire: upper-body rifle pose layered over the lower-body locomotion.
- Hit reaction: brief additive or full-body hit state with priority over firing.
- Death: stop input and movement, play one death clip, then allow existing defeat flow.

### Fix the two reported defects

**Sliding while running**
- Keep root motion disabled for the first implementation.
- Use in-place locomotion clips and drive the root from `PlayerController`.
- Blend animation speed to actual planar velocity; do not simply play the run clip at full speed for tiny joystick movement.
- Match character forward and local +Z orientation; confirm model pivot at the feet and consistent Unity metres.
- Use foot-contact review in the Unity animation preview and on device. Do not mask sliding with faster animation playback.

**Weapon rises above the head**
- Do not parent the gun to the character root or a generic chest transform.
- Create a dedicated right-hand weapon socket and align the weapon's grip origin to it.
- Add a left-hand Two Bone IK target at the foregrip; define elbow hints so the elbow bends in the intended plane.
- Use an upper-body Avatar Mask / Animator layer for rifle aiming, not a full-body pose that overrides leg locomotion.
- Confirm the weapon model's local forward axis and grip pivot in a test prefab before wiring gameplay.
- Keep muzzle and projectile direction derived from the weapon muzzle transform, not from an unrelated root-forward vector.
- Blend aiming weight smoothly when target acquisition starts/stops.

Unity documents Humanoid Avatar retargeting as the supported way to reuse animation clips across humanoid skeletons. Animation Rigging provides Two Bone IK for hand targets and Multi-Aim constraints for aiming; use these only after the base avatar mapping is valid.

## C. Enemy faction — recommended roster

### 1. Standard humanoid alien
Candidate: Quaternius Toon Shooter Game Kit
- Official source: https://quaternius.itch.io/toon-shooter-game-kit
- 74 models, characters with 17 animations, enemies and environment assets.
- CC0.
- The library's `q-toonshooter-b-alien.glb` candidate has a humanoid rig and clips for Idle, Run, HitReact, Death and weapon-related poses.
- Visual caution: it is stylized/toon. It must be inspected in Unity at the actual isometric camera distance before choosing it as the primary faction model. Recolor and add armour/visor only if the silhouette remains cohesive.

### 2. Flying scout
Candidate: Quaternius Sci-Fi Essentials — EyeDrone
- Official source: https://quaternius.itch.io/sci-fi-essentials-kit
- 60+ models, including animated robot enemies, guns and props.
- CC0; FBX, OBJ, glTF; source implementation available for Unity URP.
- Inspected library sample: approx. 3,530 triangles, 8 joints, clips Attack, BackFlip, Charging, Hit, Idle, Look.
- Best role: fast ranged drone / scouting enemy, not humanoid infantry.

### 3. Heavy ground enemy
Candidate: Quaternius Sci-Fi Essentials — QuadShell
- Inspected sample: approx. 7,494 triangles, 28 joints, clips Attack, Charge, Hit, Idle, Look, Run, TurnOff, Walk.
- Best role: slow armoured unit with more health, stronger damage, and a distinct charge telegraph.

### 4. Boss
Candidate: Quaternius Sci-Fi Essentials — Trilobite
- Inspected sample: approx. 8,338 triangles, 20 joints, clips Attack, AttackAuto, Hanging, Hit, Idle, Look, Run, TurnOff, Walk.
- Best role: Stage boss or elite wave unit; do not spawn many at once.

### 5. Alternative humanoid aliens
Polyy.AI 3D Aliens Pack:
https://polyyai.itch.io/3d-aliens-pack
- 16 alien characters, CC0, approx. 2.7k–8.4k triangles each, 52-bone Mixamo-compatible humanoid rig.
- Its listed clips are mostly idle, talk, gestures, sitting, dancing and zero-gravity floating; not enough confirmed gun-combat locomotion for primary wave enemies without retargeting additional combat clips.
- Good for NPCs, background survivors, or later enemy variants, not first choice for the active rifle enemies.

### AI integration
Keep `EnemyChase`, `TargetHealth`, `EnemySpawner`, `WeaponController` and archetype logic authoritative. Add a visual/animation adapter that maps existing archetypes to model prefab + Animator state. Do not duplicate health, target selection, collision, firing, or damage logic inside imported prefabs.

For Generic robot rigs, use the model's own clips and Generic Animator setup. Do not force a mechanical rig into Humanoid retargeting. Use Humanoid retargeting only for bipedal soldier/alien characters.

## D. Environment and surface materials

### Buildings
- Quaternius Downtown City MegaKit: https://quaternius.itch.io/downtown-city-megakit
  - 315 models; 300+ modular pieces; seven prebuilt example buildings; CC0.
  - Source includes Unity URP project, fake window interiors, vertex-colour wear, fake bevels and simple collisions.
  - Standard archive 223 MB; source archive 918 MB. Do not assume the full source project is necessary for the first test.
  - Visual caveat: Boston/NYC brick style is not inherently Persian. Use selected building shells and modify facade palette/details: pale plaster/limestone, turquoise tile strips, Persian arch/window trims, rooftop parapets, and selected brick/stone accents.
- Kenney City Kit Suburban: https://kenney-assets.itch.io/city-kit-suburban
  - 35+ models, CC0, 1.9 MB archive; houses, fences, trees and driveways.
  - Better for low-cost repeated residential background objects.

Recommended strategy: 1–3 detailed hero buildings near the player; repeated lightweight houses for distant blocks; simplified colliders; shared materials; LODs. Keep existing road dimensions and collision footprints.

### Ground materials
Use ambientCG CC0 PBR assets:
- Asphalt 033: https://ambientcg.com/view?id=Asphalt033
- Grass 001: https://ambientcg.com/view?id=Grass001
- Concrete 047 A: https://ambientcg.com/view?id=Concrete047A
- Road 001 optional: https://ambientcg.com/view?id=Road001

Use 1K maps as the initial mobile target. Keep zebra crossings, lane markings, curbs and road edge geometry as separate decals/meshes to preserve crisp readability. Check the actual project's shader support before importing normal/roughness/metallic maps; an albedo-only shader will ignore most PBR channels.

### Trees
- Kenney Nature pack: https://kenney-assets.itch.io/nature-kit
- Quaternius Textured LowPoly Trees: https://quaternius.itch.io/textured-lowpoly-trees

Use a small family of oak, pine, palm and round-canopy trees. Share materials, randomize scale/rotation within safe bounds, use low-cost colliders, and add LODs or billboards for distant trees.

## E. Mobile rendering budget and quality policy

Do not promise a fixed FPS before profiling the actual target device. The device GPU, resolution, thermal throttling, active enemies and render pipeline determine the real budget.

Baseline recommendations:
- Start with 1K textures, ASTC where supported and ETC2 fallback for broader Android compatibility.
- Use shared materials/texture atlases to reduce draw calls.
- Enable SRP Batcher if the current URP shaders are compatible.
- Use GPU instancing for repeated trees/props where supported by the shader.
- Bake lighting for static buildings/roads; keep one main directional light and very few real-time shadow casters.
- Turn off enemy real-time shadow casting for large waves or use blob/fake shadows.
- Reduce render scale / MSAA / additional lights on low-end profile if profiling shows GPU pressure.
- Use LODs on buildings and trees; occlusion culling only if the scene geometry and camera visibility make it beneficial.
- Profile CPU, GPU, memory, draw calls, overdraw and thermal behaviour on actual Android hardware; do not use editor FPS as proof of mobile performance.

Unity URP's own guidance identifies render scale, render textures, extra light passes, draw calls and SRP Batcher as important levers. Android's game-development guidance recommends ASTC for modern devices and ETC2 as a fallback, and emphasizes texture atlases to reduce draw calls. Android's Unity lighting guidance recommends baked lights as the least expensive mobile lighting path for static scenes.

## F. Integration and acceptance gates

### Phase 0 — preserve the known-good game
- Work only in `feature/pw4-imported-tactical-soldier-20261221`.
- Keep `Persian-war4` untouched until a complete test build passes.
- Preserve the latest known-good APK and current branch HEAD.
- Do not change Stage 2 materials or camera framing as part of Stage 1 art replacement.

### Phase 1 — player test prefab
- Import Poly Molly Soldier FBX/Unity package and verify texture/material dependencies.
- Configure Humanoid Avatar; validate T-pose and bone mapping.
- Add idle, walk/run, strafe, aim, fire, hit, death clips.
- Keep root motion disabled.
- Add weapon hand socket, two-hand IK, upper-body mask.
- Test movement + aim + firing simultaneously.

Acceptance:
- no foot sliding at normal joystick speeds;
- rifle grip remains inside right hand;
- left hand stays on foregrip;
- muzzle direction matches shot direction;
- weapon never crosses above head;
- hit/death animation does not break movement or match defeat flow.

### Phase 2 — enemy test prefabs
- Test EyeDrone, QuadShell, Trilobite individually in an isolated test scene.
- Confirm clip loops, root orientation, scale, collider size and attack telegraph.
- Add prefab adapter to existing EnemyChase/TargetHealth.
- Test 1, 4, then maximum intended wave count on Android.

Acceptance:
- AI navigation, damage, health bars, scoring, loot and death flow unchanged;
- no enemy mesh clipping through floor;
- animation state does not reset every AI retarget tick;
- performance remains stable at the actual wave count.

### Phase 3 — environment test block
- Build one representative city block using Downtown hero building + Kenney background houses + Kenney trees.
- Apply Asphalt/Grass/Concrete materials.
- Keep road markings and collision geometry.
- Test camera occlusion, visibility, walkable area, and minimap alignment.

Acceptance:
- no collision holes or invisible blockers;
- camera sees the player and targets clearly;
- existing minimap/world coordinates remain valid;
- no texture dependency missing or magenta materials.

### Phase 4 — integration build
- Build APK from the research branch.
- Install over the known-good app only if signing key/version compatibility is verified; otherwise use a separate package ID for the test build.
- Test startup, stage selection, touch controls, shooting, reload/swap, damage, wave progression, pause/resume, and Android thermal/performance.
- Merge into `Persian-war4` only after all acceptance checks pass.

## G. Source and license register

- Quaternius Sci-Fi Essentials: CC0, commercial use: https://quaternius.com/packs/scifiessentialskit.html
- Quaternius Toon Shooter: CC0, commercial use: https://quaternius.com/packs/toonshootergamekit.html
- Quaternius Downtown City: CC0, commercial use: https://quaternius.com/packs/downtowncitymegakit.html
- Quaternius Universal Animation Library: CC0, commercial use: https://quaternius.itch.io/universal-animation-library
- Poly Molly Free License: commercial embedding/modification allowed; no standalone redistribution: https://polymolly.dev/license
- Kenney City Kit Suburban: CC0: https://kenney-assets.itch.io/city-kit-suburban
- ambientCG: CC0: https://ambientcg.com/

## H. Final recommendation

First integration candidate:
1. Poly Molly Soldier (player) + Quaternius Universal Animation Library (in-place clips).
2. Quaternius Sci-Fi Essentials EyeDrone + QuadShell + Trilobite for distinct enemy roles.
3. Downtown City MegaKit for one or two hero buildings, Kenney Suburban for repeated houses.
4. Kenney Nature for trees.
5. ambientCG 1K asphalt/grass/concrete PBR surfaces.

The first deliverable should be a separate player test prefab and isolated test scene. It must prove the run cycle and rifle grip/aim before the production player is replaced. This directly targets the two defects reported by the user and avoids another cosmetic-only regression.

No game scene, production prefab, camera, or gameplay script was changed by this research report.
