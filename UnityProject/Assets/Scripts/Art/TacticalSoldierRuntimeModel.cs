using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using GLTFast;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Loads the bundled animated tactical soldier GLB from split Resources text
    /// chunks and exposes its authored right-hand weapon socket.
    /// </summary>
    public sealed class TacticalSoldierRuntimeModel : MonoBehaviour
    {
        private const string ChunkResourcesPath = "PersianCharacters/SoldierChunks";
        private const float ImportTaskTimeoutSeconds = 30f;
        public bool IsReady { get; private set; }
        public bool Failed { get; private set; }
        public Transform WeaponMount { get; private set; }

        private GltfImport gltfImport;
        private Animation legacyAnimation;
        private string currentClip;
        private bool moving;
        private bool aiming;
        private bool combatWalk;
        private float locomotionSpeed01 = 1f;
        private float oneShotUntil;
        private GameObject modelSceneRoot;
        private Coroutine loadRoutine;
        private string externalFileName;
        private Transform loadParent;
        private bool usingEmbeddedRigFallback;
        private float modelScaleMultiplier = 1f;

        private static readonly Dictionary<string, SharedRigTemplate> SharedRigTemplates =
            new Dictionary<string, SharedRigTemplate>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> RejectedExternalFiles =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static GameObject sharedRigCacheRoot;
        private static bool sharedLoadInProgress;

        private bool ownsSharedLoadSlot;
        private string activeCacheKey;

        private sealed class SharedRigTemplate
        {
            public GameObject Root;
            public int[] WeaponMountPath;
            // Keep the importer alive for the lifetime of the shared meshes and textures.
            public GltfImport Import;
        }


        public void BeginLoad(Transform parent)
        {
            BeginLoad(parent, null);
        }

        public void BeginLoad(Transform parent, string soldierFileName, float scaleMultiplier = 1f)
        {
            if (loadRoutine != null || IsReady || Failed || parent == null)
                return;
            modelScaleMultiplier = Mathf.Clamp(scaleMultiplier, 0.5f, 3f);
            externalFileName = soldierFileName;
            loadParent = parent;
            usingEmbeddedRigFallback = false;
            loadRoutine = StartCoroutine(LoadModel(parent));
        }

        private IEnumerator LoadModel(Transform parent)
        {
            // One import at a time prevents nine simultaneous GLTFast allocations.
            // Repeated hero types clone a validated shared hierarchy and reuse its
            // meshes, materials, textures and animation clips.
            if (!usingEmbeddedRigFallback && !string.IsNullOrEmpty(externalFileName) &&
                RejectedExternalFiles.Contains(externalFileName))
                usingEmbeddedRigFallback = true;

            activeCacheKey = BuildCacheKey();
            while (sharedLoadInProgress)
                yield return null;

            if (SharedRigTemplates.TryGetValue(activeCacheKey, out SharedRigTemplate cachedTemplate))
            {
                if (!BindSharedRig(cachedTemplate, parent))
                    Fail("The cached tactical soldier hierarchy could not be cloned or its hand socket was missing.");
                yield break;
            }

            sharedLoadInProgress = true;
            ownsSharedLoadSlot = true;

            byte[] glbBytes = null;
            if (!string.IsNullOrEmpty(externalFileName) && !usingEmbeddedRigFallback)
            {
                string url = Path.Combine(Application.streamingAssetsPath, "PersianCharacters/" + externalFileName);
                using (UnityWebRequest request = UnityWebRequest.Get(url))
                {
                    request.timeout = 45;
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success ||
                        request.downloadHandler == null || request.downloadHandler.data == null ||
                        request.downloadHandler.data.Length < 20)
                    {
                        Fail("Could not read bundled soldier " + externalFileName + ": " + request.error);
                        yield break;
                    }
                    glbBytes = request.downloadHandler.data;
                }
            }
            else
            {
                TextAsset[] chunks = Resources.LoadAll<TextAsset>(ChunkResourcesPath);
                if (chunks == null || chunks.Length == 0)
                {
                    Fail("No bundled tactical soldier model chunks were found.");
                    yield break;
                }
                Array.Sort(chunks, (a, b) => string.CompareOrdinal(a.name, b.name));
                var encoded = new StringBuilder();
                for (int i = 0; i < chunks.Length; i++)
                {
                    if (chunks[i] == null || string.IsNullOrEmpty(chunks[i].text))
                    {
                        Fail("A tactical soldier model chunk is empty.");
                        yield break;
                    }
                    encoded.Append(chunks[i].text.Trim());
                }
                try
                {
                    glbBytes = Convert.FromBase64String(encoded.ToString());
                }
                catch (FormatException exception)
                {
                    Fail("The bundled tactical soldier data is invalid: " + exception.Message);
                    yield break;
                }
            }

            gltfImport = new GltfImport();
            var settings = new ImportSettings
            {
                AnimationMethod = AnimationMethod.Legacy,
                GenerateMipMaps = true,
                AnisotropicFilterLevel = 4
            };
            Task<bool> loadTask = gltfImport.Load(glbBytes, null, settings);
            float importStartedAt = Time.realtimeSinceStartup;
            while (!loadTask.IsCompleted && Time.realtimeSinceStartup - importStartedAt < ImportTaskTimeoutSeconds)
                yield return null;
            if (!loadTask.IsCompleted)
            {
                Fail("GLB import timed out after " + ImportTaskTimeoutSeconds + " seconds.");
                yield break;
            }

            if (loadTask.IsFaulted || loadTask.IsCanceled || !loadTask.Result)
            {
                string reason = loadTask.Exception != null ? loadTask.Exception.GetBaseException().Message : "GLB import failed.";
                Fail(reason);
                yield break;
            }

            modelSceneRoot = new GameObject("ImportedTacticalSoldierScene");
            modelSceneRoot.transform.SetParent(parent, false);
            modelSceneRoot.transform.localPosition = Vector3.zero;
            modelSceneRoot.transform.localRotation = Quaternion.identity;
            modelSceneRoot.transform.localScale = Vector3.one;

            Task<bool> instantiateTask = gltfImport.InstantiateMainSceneAsync(modelSceneRoot.transform);
            float instantiateStartedAt = Time.realtimeSinceStartup;
            while (!instantiateTask.IsCompleted && Time.realtimeSinceStartup - instantiateStartedAt < ImportTaskTimeoutSeconds)
                yield return null;
            if (!instantiateTask.IsCompleted)
            {
                Fail("GLB scene instantiation timed out after " + ImportTaskTimeoutSeconds + " seconds.");
                yield break;
            }

            if (instantiateTask.IsFaulted || instantiateTask.IsCanceled || !instantiateTask.Result)
            {
                string reason = instantiateTask.Exception != null ? instantiateTask.Exception.GetBaseException().Message : "Tactical soldier scene instantiation failed.";
                Fail(reason);
                yield break;
            }

            // Different free soldier GLBs were authored at different scales. Keep the
            // actual player model at a consistent human height as well as the menu preview.
            yield return null;
            Renderer[] visibilityRenderers = modelSceneRoot.GetComponentsInChildren<Renderer>(true);
            bool hasVisibleImportedMesh = false;
            for (int i = 0; i < visibilityRenderers.Length; i++)
            {
                Renderer candidate = visibilityRenderers[i];
                if (candidate != null && candidate.enabled && candidate.gameObject.activeInHierarchy && candidate.bounds.size.sqrMagnitude > 0.0001f)
                {
                    hasVisibleImportedMesh = true;
                    break;
                }
            }
            if (!hasVisibleImportedMesh)
            {
                Fail("Imported GLB has no active visible renderer bounds.");
                yield break;
            }

            // The six StreamingAssets downloads are only acceptable as the playable
            // hero when they contain a genuine skinned humanoid rig. A static low-poly
            // mesh or a renderer with only a handful of bones is not a valid operator:
            // fall back to the original bundled animated soldier instead of showing
            // the rectangular procedural placeholder as the final player character.
            if (!usingEmbeddedRigFallback && !string.IsNullOrEmpty(externalFileName))
            {
                SkinnedMeshRenderer[] skinnedMeshes = modelSceneRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                int maxBoneCount = 0;
                for (int i = 0; i < skinnedMeshes.Length; i++)
                    if (skinnedMeshes[i] != null && skinnedMeshes[i].bones != null)
                        maxBoneCount = Mathf.Max(maxBoneCount, skinnedMeshes[i].bones.Length);
                if (skinnedMeshes.Length == 0 || maxBoneCount < 15)
                {
                    Fail("Selected hero GLB is not a sufficiently rigged skinned humanoid (skinned renderers: " +
                        skinnedMeshes.Length + ", max bones: " + maxBoneCount + ").");
                    yield break;
                }
            }

            // Keep operators just slightly larger than the native human-scale
            // target for this elevated camera; gameplay uses a 1.64 multiplier while
            // menu previews retain the default 1.0 framing.
            NormalizeImportedModelHeight(modelSceneRoot, 1.72f * modelScaleMultiplier);
            StartupCheckpoint.Set("AndroidSelectedHeroVisualScale_" + modelScaleMultiplier.ToString("0.0"));

            legacyAnimation = modelSceneRoot.GetComponentInChildren<Animation>(true);
            if (legacyAnimation != null)
            {
                // glTF exporters preserve clip names with different casing and
                // sometimes add Mixamo prefixes (for example "Mixamo.com|Idle").
                // Never reject a valid skinned 3D soldier just because GetClip("idle")
                // is case-sensitive. Create stable game aliases from the authored clips.
                legacyAnimation.playAutomatically = false;
                legacyAnimation.cullingType = AnimationCullingType.AlwaysAnimate;
                AddAnimationAlias("idle", "idle", "stand", "breathing");
                AddAnimationAlias("walk", "walk", "walking", "move");
                AddAnimationAlias("run", "run", "running", "sprint");
                AddAnimationAlias("aim_idle", "aim_idle", "aim idle", "idle", "stand");
                AddAnimationAlias("aim_walk", "aim_walk", "aim walk", "walk", "walking", "run");
                AddAnimationAlias("aim_run", "aim_run", "aim run", "run", "running", "sprint");
                AddAnimationAlias("shoot", "shoot", "fire", "rifle");
                AddAnimationAlias("reload", "reload", "reloading");
                AddAnimationAlias("melee", "melee", "attack", "slash");
                AddAnimationAlias("death", "death", "die", "fall");

                SetWrapMode("idle", WrapMode.Loop);
                SetWrapMode("walk", WrapMode.Loop);
                SetWrapMode("run", WrapMode.Loop);
                SetWrapMode("aim_idle", WrapMode.Loop);
                SetWrapMode("aim_run", WrapMode.Loop);
                SetWrapMode("aim_walk", WrapMode.Loop);
                SetWrapMode("shoot", WrapMode.Once);
                SetWrapMode("reload", WrapMode.Once);
                SetWrapMode("melee", WrapMode.Once);
                SetWrapMode("death", WrapMode.Once);
            }
            else
            {
                // Keep the imported skinned mesh visible even if a particular free
                // GLB carries no Legacy Animation component. Animation is optional;
                // throwing the whole model away here caused the character to fall
                // back to the old low-detail procedural silhouette.
                Debug.LogWarning("PersiaWar: imported soldier has no Legacy Animation component; retaining its 3D mesh.");
            }

            Transform[] bones = modelSceneRoot.GetComponentsInChildren<Transform>(true);
            Transform identityAnchor = null;
            Transform spineFallback = null;
            Transform rightForearmFallback = null;
            Transform rightUpperArmFallback = null;
            Transform exactRightHand = null;
            Transform wristFallback = null;

            // Resolve the palm, not any of its finger bones. The previous broad
            // "contains righthand" test also matched RightHandIndex/Thumb nodes and
            // the last such match could move the weapon to a fingertip.
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null)
                    continue;
                string leafName = bones[i].name;
                int namespaceSeparator = leafName.LastIndexOf(':');
                if (namespaceSeparator >= 0 && namespaceSeparator < leafName.Length - 1)
                    leafName = leafName.Substring(namespaceSeparator + 1);

                string normalizedBone = leafName.ToLowerInvariant()
                    .Replace("_", "").Replace(".", "").Replace("-", "").Replace(" ", "");
                bool fingerBone = normalizedBone.Contains("finger") ||
                    normalizedBone.Contains("thumb") || normalizedBone.Contains("index") ||
                    normalizedBone.Contains("middle") || normalizedBone.Contains("ring") ||
                    normalizedBone.Contains("pinky") || normalizedBone.Contains("little");
                bool rightHandBone = !fingerBone &&
                    (normalizedBone == "righthand" || normalizedBone.EndsWith("righthand") ||
                     normalizedBone == "handr" || normalizedBone.EndsWith("handright") ||
                     normalizedBone == "rhand" || normalizedBone.EndsWith("rhand"));
                bool rightWristBone = !fingerBone &&
                    (normalizedBone == "rightwrist" || normalizedBone.EndsWith("rightwrist") ||
                     normalizedBone == "wristr" || normalizedBone.EndsWith("wristr"));
                bool rightForearmBone = normalizedBone.Contains("rightforearm") ||
                    normalizedBone.Contains("forearmr") || normalizedBone == "rforearm";
                bool rightUpperArmBone = normalizedBone == "rightarm" ||
                    normalizedBone.EndsWith("rightarm") ||
                    normalizedBone.Contains("rightupperarm") ||
                    normalizedBone.Contains("upperarmr") || normalizedBone == "armr";

                if (rightHandBone)
                    exactRightHand = bones[i];
                else if (wristFallback == null && rightWristBone)
                    wristFallback = bones[i];
                if (rightForearmFallback == null && rightForearmBone)
                    rightForearmFallback = bones[i];
                if (rightUpperArmFallback == null && rightUpperArmBone)
                    rightUpperArmFallback = bones[i];

                if (string.Equals(leafName, "Spine2", StringComparison.OrdinalIgnoreCase))
                    identityAnchor = bones[i];
                else if (spineFallback == null &&
                    (string.Equals(leafName, "Spine1", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(leafName, "Spine", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(leafName, "Chest", StringComparison.OrdinalIgnoreCase)))
                    spineFallback = bones[i];
            }

            // Prefer a real wrist/palm transform, then a clearly named non-finger
            // descendant of the forearm. Never attach to a finger or the upper arm.
            WeaponMount = exactRightHand != null ? exactRightHand : wristFallback;
            if (WeaponMount == null && rightForearmFallback != null)
                WeaponMount = FindPalmOrWristDescendant(rightForearmFallback);
            if (WeaponMount == null && rightUpperArmFallback != null)
                WeaponMount = FindPalmOrWristDescendant(rightUpperArmFallback);

            if (WeaponMount == null && !string.IsNullOrEmpty(externalFileName))
            {
                Transform socketParent = rightForearmFallback != null
                    ? rightForearmFallback
                    : rightUpperArmFallback;
                if (socketParent != null)
                {
                    GameObject socket = new GameObject("RightHand_WeaponMountFallback");
                    socket.transform.SetParent(socketParent, false);
                    socket.transform.localPosition = rightForearmFallback != null
                        ? new Vector3(0f, -0.24f, 0.03f)
                        : new Vector3(0f, -0.48f, 0.05f);
                    WeaponMount = socket.transform;
                    StartupCheckpoint.Set("PlayerWeaponSyntheticPalmSocket_" + socketParent.name);
                }
            }
            if (WeaponMount != null)
                StartupCheckpoint.Set("PlayerWeaponPalmSocketResolved_" + WeaponMount.name);
            if (WeaponMount == null)
            {
                Fail("The tactical soldier is missing its right-hand weapon socket.");
                yield break;
            }
            if (identityAnchor == null)
                identityAnchor = spineFallback;

            var renderers = modelSceneRoot.GetComponentsInChildren<Renderer>(true);
            ApplyAndroidCharacterMaterials(renderers);
            if (string.IsNullOrEmpty(externalFileName) ||
                string.Equals(externalFileName, "InfantrySoldier.glb", StringComparison.OrdinalIgnoreCase))
                ApplyPersianHeroAccessories(identityAnchor);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderers[i].receiveShadows = true;
            }

            // Move the first validated import into a persistent hidden template and
            // instantiate an independent animated skeleton for this participant.
            // Skinned meshes, textures, materials and animation clips remain shared.
            int[] weaponMountPath = BuildChildIndexPath(modelSceneRoot.transform, WeaponMount);
            if (weaponMountPath == null)
            {
                Fail("The imported soldier weapon mount is outside its scene hierarchy.");
                yield break;
            }

            GameObject cacheRoot = EnsureSharedRigCacheRoot();
            modelSceneRoot.transform.SetParent(cacheRoot.transform, false);
            SharedRigTemplate template = new SharedRigTemplate
            {
                Root = modelSceneRoot,
                WeaponMountPath = weaponMountPath,
                Import = gltfImport
            };
            SharedRigTemplates[activeCacheKey] = template;
            gltfImport = null; // owned by the shared cache; do not dispose it per player
            modelSceneRoot = null;
            WeaponMount = null;
            legacyAnimation = null;
            ReleaseSharedLoadSlot();

            if (!BindSharedRig(template, parent))
            {
                Fail("The imported soldier template could not create a playable character instance.");
                yield break;
            }
        }

        private string BuildCacheKey()
        {
            string modelKey = usingEmbeddedRigFallback || string.IsNullOrEmpty(externalFileName)
                ? "embedded-soldier"
                : externalFileName;
            return modelKey + "|" + Mathf.RoundToInt(modelScaleMultiplier * 100f);
        }

        private static GameObject EnsureSharedRigCacheRoot()
        {
            if (sharedRigCacheRoot == null)
            {
                sharedRigCacheRoot = new GameObject("PersiaWar_SharedSoldierRigCache");
                DontDestroyOnLoad(sharedRigCacheRoot);
                sharedRigCacheRoot.SetActive(false);
            }
            return sharedRigCacheRoot;
        }

        private void ReleaseSharedLoadSlot()
        {
            if (!ownsSharedLoadSlot)
                return;
            ownsSharedLoadSlot = false;
            sharedLoadInProgress = false;
        }

        private static int[] BuildChildIndexPath(Transform root, Transform target)
        {
            if (root == null || target == null)
                return null;

            List<int> indices = new List<int>();
            Transform current = target;
            while (current != null && current != root)
            {
                indices.Insert(0, current.GetSiblingIndex());
                current = current.parent;
            }
            if (current != root)
                return null;
            return indices.ToArray();
        }

        private static Transform ResolveChildIndexPath(Transform root, int[] indices)
        {
            if (root == null || indices == null)
                return null;
            Transform current = root;
            for (int i = 0; i < indices.Length; i++)
            {
                int childIndex = indices[i];
                if (childIndex < 0 || childIndex >= current.childCount)
                    return null;
                current = current.GetChild(childIndex);
            }
            return current;
        }

        private bool BindSharedRig(SharedRigTemplate template, Transform parent)
        {
            if (template == null || template.Root == null || parent == null)
                return false;

            modelSceneRoot = Instantiate(template.Root, parent, false);
            modelSceneRoot.name = "ImportedTacticalSoldierScene";
            WeaponMount = ResolveChildIndexPath(modelSceneRoot.transform, template.WeaponMountPath);
            legacyAnimation = modelSceneRoot.GetComponentInChildren<Animation>(true);
            if (WeaponMount == null)
            {
                Destroy(modelSceneRoot);
                modelSceneRoot = null;
                legacyAnimation = null;
                return false;
            }

            IsReady = true;
            Failed = false;
            loadRoutine = null;
            StartupCheckpoint.Set("PlayerWeaponHandMountReady_" + WeaponMount.name);
            StartupCheckpoint.Set("AndroidSharedTacticalSoldierInstanceReady");
            PlayLoop("idle");

            StylizedCharacterVisual ownerVisual = GetComponentInParent<StylizedCharacterVisual>();
            if (ownerVisual != null)
                ownerVisual.NotifyImportedCharacterReady();

            if (!string.IsNullOrEmpty(externalFileName))
            {
                if (usingEmbeddedRigFallback)
                    StartupCheckpoint.Set("AndroidSelectedHeroEmbeddedRigReady_" + externalFileName);
                else
                    StartupCheckpoint.Set("AndroidSelectedHeroGLBReady_" + externalFileName);
            }
            return true;
        }

        private static Transform FindPalmOrWristDescendant(Transform armRoot)
        {
            if (armRoot == null)
                return null;

            Transform[] descendants = armRoot.GetComponentsInChildren<Transform>(true);
            Transform best = null;
            for (int i = 0; i < descendants.Length; i++)
            {
                Transform candidate = descendants[i];
                if (candidate == null || candidate == armRoot)
                    continue;
                string name = candidate.name;
                int separator = name.LastIndexOf(':');
                if (separator >= 0 && separator < name.Length - 1)
                    name = name.Substring(separator + 1);
                string normalized = name.ToLowerInvariant()
                    .Replace("_", "").Replace(".", "").Replace("-", "").Replace(" ", "");
                if (normalized.Contains("finger") || normalized.Contains("thumb") ||
                    normalized.Contains("index") || normalized.Contains("middle") ||
                    normalized.Contains("ring") || normalized.Contains("pinky") ||
                    normalized.Contains("little"))
                    continue;

                bool palmOrWrist = normalized == "righthand" ||
                    normalized.EndsWith("righthand") || normalized == "handr" ||
                    normalized.EndsWith("handright") || normalized == "rhand" ||
                    normalized.EndsWith("rhand") || normalized.Contains("rightwrist") ||
                    normalized == "wristr" || normalized.EndsWith("wristr");
                if (palmOrWrist)
                {
                    best = candidate;
                    break;
                }
            }
            return best;
        }

        private static void NormalizeImportedModelHeight(GameObject root, float targetHeight)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = new Bounds();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled) continue;
                if (!hasBounds) { bounds = renderers[i].bounds; hasBounds = true; }
                else bounds.Encapsulate(renderers[i].bounds);
            }
            if (!hasBounds || bounds.size.y < 0.01f) return;
            float factor = Mathf.Clamp(targetHeight / bounds.size.y, 0.20f, 8f);
            root.transform.localScale *= factor;
        }

        private void Update()
        {
            if (!IsReady || legacyAnimation == null || Time.time < oneShotUntil)
                return;
            string desired = moving
                ? (combatWalk ? "aim_walk" : (aiming ? "aim_run" : "run"))
                : (aiming ? "aim_idle" : "idle");
            PlayLoop(desired);
        }

        public void SetLocomotion(bool isMoving, bool isAiming, float speed01 = 1f, bool isCombatWalk = true)
        {
            moving = isMoving;
            aiming = isAiming;
            combatWalk = isCombatWalk;
            locomotionSpeed01 = Mathf.Clamp01(speed01);
            if (legacyAnimation != null)
            {
                if (legacyAnimation["run"] != null)
                    legacyAnimation["run"].speed = Mathf.Lerp(0.95f, 1.50f, locomotionSpeed01);
                if (legacyAnimation["aim_run"] != null)
                    legacyAnimation["aim_run"].speed = Mathf.Lerp(0.90f, 1.35f, locomotionSpeed01);
                if (legacyAnimation["aim_walk"] != null)
                    legacyAnimation["aim_walk"].speed = Mathf.Lerp(0.78f, 1.02f, locomotionSpeed01);
            }
            if (IsReady && Time.time >= oneShotUntil)
            {
                string desired = moving
                    ? (combatWalk ? "aim_walk" : (aiming ? "aim_run" : "run"))
                    : (aiming ? "aim_idle" : "idle");
                PlayLoop(desired);
            }
        }

        // The imported generic shooting clip is not authored for this rifle grip
        // and raises the weapon over the character's head. Keep the compatible aim
        // pose active for the short firing window instead.
        public void PlayShot()
        {
            if (!IsReady || legacyAnimation == null)
                return;
            oneShotUntil = Time.time + 0.20f;
            aiming = true;
            PlayLoop(moving ? (combatWalk ? "aim_walk" : "aim_run") : "aim_idle");
        }

        public void PlayReload()
        {
            if (!IsReady || legacyAnimation == null || legacyAnimation["reload"] == null)
                return;
            AnimationState state = legacyAnimation["reload"];
            oneShotUntil = Time.time + Mathf.Max(0.2f, state.length);
            PlayOneShot("reload", 0.08f);
        }

        public void PlayMelee()
        {
            if (!IsReady || legacyAnimation == null || legacyAnimation["melee"] == null)
                return;
            AnimationState state = legacyAnimation["melee"];
            oneShotUntil = Time.time + Mathf.Max(0.15f, state.length);
            PlayOneShot("melee", 0.06f);
        }

        private static void ApplyPersianHeroAccessories(Transform anchor)
        {
            if (anchor == null) return;

            // A lightweight crimson shoulder cape and Persian chest crest make the
            // main playable soldier read as Ardeshir rather than a generic olive NPC.
            // Both are proper meshes attached to the animated spine, not screen sprites.
            Color32 white = new Color32(255, 255, 255, 255);

            MeshKit capeKit = new MeshKit();
            capeKit.AddTaper(Vector3.zero,
                new Vector2(0.34f, 0.045f), new Vector2(0.56f, 0.035f),
                0.78f, white, Quaternion.Euler(90f, 0f, 0f));
            Mesh capeMesh = capeKit.Build("PW_Ardeshir_CapeMesh");
            Material capeMaterial = RuntimeMaterialFactory.Create(
                "PW_Ardeshir_Cape", new Color(0.42f, 0.055f, 0.11f));
            AddAccessoryMesh(anchor, "PW_Ardeshir_CrimsonCape", capeMesh, capeMaterial,
                new Vector3(0f, -0.24f, -0.18f));

            MeshKit crestKit = new MeshKit();
            crestKit.AddTaper(Vector3.zero,
                new Vector2(0.16f, 0.19f), new Vector2(0.09f, 0.11f),
                0.045f, white, Quaternion.identity);
            Mesh crestMesh = crestKit.Build("PW_Ardeshir_ChestCrestMesh");
            Material crestMaterial = RuntimeMaterialFactory.Create(
                "PW_Ardeshir_ChestCrest", new Color(0.86f, 0.66f, 0.24f));
            AddAccessoryMesh(anchor, "PW_Ardeshir_PersianChestCrest", crestMesh, crestMaterial,
                new Vector3(0f, 0.12f, 0.16f));

            MeshKit gemKit = new MeshKit();
            gemKit.AddTaper(Vector3.zero,
                new Vector2(0.055f, 0.075f), new Vector2(0.025f, 0.035f),
                0.025f, white, Quaternion.identity);
            Mesh gemMesh = gemKit.Build("PW_Ardeshir_ChestGemMesh");
            Material gemMaterial = RuntimeMaterialFactory.Create(
                "PW_Ardeshir_ChestGem", new Color(0.08f, 0.55f, 0.63f));
            AddAccessoryMesh(anchor, "PW_Ardeshir_TurquoiseChestGem", gemMesh, gemMaterial,
                new Vector3(0f, 0.12f, 0.205f));

            StartupCheckpoint.Set("ArdeshirPersianOutfitDetailsReady");
        }

        private static void AddAccessoryMesh(Transform parent, string objectName,
            Mesh mesh, Material material, Vector3 localPosition)
        {
            if (parent == null || mesh == null || material == null) return;
            GameObject accessory = new GameObject(objectName);
            accessory.transform.SetParent(parent, false);
            accessory.transform.localPosition = localPosition;
            accessory.transform.localRotation = Quaternion.identity;
            accessory.transform.localScale = Vector3.one;

            MeshFilter filter = accessory.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = accessory.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        private void ApplyAndroidCharacterMaterials(Renderer[] renderers)
        {
            if (renderers == null || renderers.Length == 0)
                return;

            // Prefer the bundled material shader, but keep a known-compatible flat
            // fallback. The fallback is still coloured (not the engine's white default).
            Shader mobileShader = Resources.Load<Shader>("PersiaWarMobileLit");
            if (mobileShader == null || !mobileShader.isSupported)
                mobileShader = Resources.Load<Shader>("PersiaWarAndroidFlat");
            if (mobileShader == null || !mobileShader.isSupported)
                mobileShader = RuntimeMaterialFactory.GetShader();
            if (mobileShader == null || !mobileShader.isSupported)
            {
                Debug.LogWarning("PersiaWar: no compatible Android soldier shader was found.");
                return;
            }

            int globalMaterialIndex = 0;
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null)
                    continue;

                Material[] sourceMaterials = renderer.sharedMaterials;
                if (sourceMaterials == null || sourceMaterials.Length == 0)
                    continue;

                Material[] converted = new Material[sourceMaterials.Length];
                for (int m = 0; m < sourceMaterials.Length; m++)
                {
                    Material source = sourceMaterials[m];
                    int paletteIndex = globalMaterialIndex++;
                    string sourceName = source != null && !string.IsNullOrEmpty(source.name)
                        ? source.name : renderer.name;
                    Material target = new Material(mobileShader)
                    {
                        name = sourceName + "_PWMobile",
                        enableInstancing = true
                    };

                    Texture texture = null;
                    Color importedColor = Color.white;
                    float metallic = 0f;
                    float smoothness = 0.30f;
                    if (source != null)
                    {
                        texture = source.mainTexture;
                        if (texture == null && source.HasProperty("_BaseColorTexture"))
                            texture = source.GetTexture("_BaseColorTexture");
                        if (texture == null && source.HasProperty("_BaseColorMap"))
                            texture = source.GetTexture("_BaseColorMap");
                        if (texture == null && source.HasProperty("_BaseMap"))
                            texture = source.GetTexture("_BaseMap");
                        if (texture == null && source.HasProperty("_MainTex"))
                            texture = source.GetTexture("_MainTex");

                        if (source.HasProperty("_BaseColorFactor"))
                            importedColor = source.GetColor("_BaseColorFactor");
                        else if (source.HasProperty("_BaseColor"))
                            importedColor = source.GetColor("_BaseColor");
                        else if (source.HasProperty("_Color"))
                            importedColor = source.GetColor("_Color");

                        metallic = source.HasProperty("_Metallic")
                            ? Mathf.Clamp01(source.GetFloat("_Metallic")) : 0f;
                        if (source.HasProperty("_Glossiness"))
                            smoothness = Mathf.Clamp01(source.GetFloat("_Glossiness"));
                        else if (source.HasProperty("_Roughness"))
                            smoothness = 1f - Mathf.Clamp01(source.GetFloat("_Roughness"));
                    }

                    // Assign a real colour even when glTFast supplied a null/default
                    // material slot. A null slot previously skipped every tint write
                    // and displayed the affected skinned meshes as pure white.
                    Color tint = ApplyPersianSoldierPalette(sourceName, importedColor, paletteIndex, ResolveHeroPaletteIndex());
                    if (texture == null)
                        texture = CreateDetailTexture(sourceName);

                    if (texture != null && target.HasProperty("_MainTex"))
                    {
                        target.SetTexture("_MainTex", texture);
                        if (source != null)
                            target.mainTextureScale = source.mainTextureScale;
                    }
                    if (texture != null && target.HasProperty("_BaseMap"))
                        target.SetTexture("_BaseMap", texture);
                    if (target.HasProperty("_Color"))
                        target.SetColor("_Color", tint);
                    if (target.HasProperty("_BaseColor"))
                        target.SetColor("_BaseColor", tint);
                    if (target.HasProperty("_BaseColorFactor"))
                        target.SetColor("_BaseColorFactor", tint);
                    if (target.HasProperty("_Metallic"))
                        target.SetFloat("_Metallic", metallic);
                    if (target.HasProperty("_Glossiness"))
                        target.SetFloat("_Glossiness", smoothness);

                    converted[m] = target;
                }

                renderer.sharedMaterials = converted;

                // Clear imported property blocks before writing our palette. This
                // prevents a glTFast per-submesh white _BaseColor/_Color override
                // from masking the converted material on Android.
                MaterialPropertyBlock paletteBlock = new MaterialPropertyBlock();
                for (int m = 0; m < converted.Length; m++)
                {
                    Material mapped = converted[m];
                    if (mapped == null)
                        continue;

                    paletteBlock.Clear();
                    if (mapped.HasProperty("_Color"))
                        paletteBlock.SetColor("_Color", mapped.GetColor("_Color"));
                    if (mapped.HasProperty("_BaseColor"))
                        paletteBlock.SetColor("_BaseColor", mapped.GetColor("_BaseColor"));
                    if (mapped.HasProperty("_BaseColorFactor"))
                        paletteBlock.SetColor("_BaseColorFactor", mapped.GetColor("_BaseColorFactor"));
                    if (mapped.HasProperty("_Metallic"))
                        paletteBlock.SetFloat("_Metallic", mapped.GetFloat("_Metallic"));
                    if (mapped.HasProperty("_Glossiness"))
                        paletteBlock.SetFloat("_Glossiness", mapped.GetFloat("_Glossiness"));
                    renderer.SetPropertyBlock(paletteBlock, m);
                }
            }

            StartupCheckpoint.Set("AndroidTacticalSoldierPaletteApplied");
            Debug.Log("PERSIA_PLAYER: Android tactical soldier materials converted and coloured.");
        }

        private int ResolveHeroPaletteIndex()
        {
            string file = (externalFileName ?? string.Empty).ToLowerInvariant();
            if (file.Contains("combatmedic")) return 1;
            if (file.Contains("tankcrewman")) return 2;
            if (file.Contains("junglescout")) return 3;
            if (file.Contains("navysailor")) return 4;
            if (file.Contains("desertsoldier")) return 5;
            return 0;
        }

        private static Color HeroFabricColor(int heroIndex, float alpha)
        {
            switch (Mathf.Clamp(heroIndex, 0, 5))
            {
                case 1: return new Color(0.82f, 0.84f, 0.91f, alpha);
                case 2: return new Color(0.24f, 0.28f, 0.32f, alpha);
                case 3: return new Color(0.13f, 0.31f, 0.18f, alpha);
                case 4: return new Color(0.10f, 0.22f, 0.40f, alpha);
                case 5: return new Color(0.62f, 0.45f, 0.25f, alpha);
                default: return new Color(0.62f, 0.075f, 0.13f, alpha);
            }
        }

        private static Color HeroArmorColor(int heroIndex, float alpha)
        {
            switch (Mathf.Clamp(heroIndex, 0, 5))
            {
                case 1: return new Color(0.16f, 0.36f, 0.62f, alpha);
                case 2: return new Color(0.34f, 0.38f, 0.42f, alpha);
                case 3: return new Color(0.20f, 0.39f, 0.23f, alpha);
                case 4: return new Color(0.16f, 0.31f, 0.48f, alpha);
                case 5: return new Color(0.59f, 0.43f, 0.25f, alpha);
                default: return new Color(0.10f, 0.30f, 0.58f, alpha);
            }
        }

        private static Color ApplyPersianSoldierPalette(string materialName, Color imported, int materialIndex, int heroIndex)
        {
            string name = (materialName ?? string.Empty).ToLowerInvariant();

            // Semantic material names take priority over slot order. This keeps skin,
            // boots and metal recognisable even if the exporter changes submesh order.
            if (name.Contains("skin") || name.Contains("flesh") || name.Contains("face"))
                return new Color(0.88f, 0.66f, 0.49f, imported.a);
            if (name.Contains("boot") || name.Contains("shoe") || name.Contains("rubber"))
                return new Color(0.055f, 0.065f, 0.075f, imported.a);
            if (name.Contains("glass") || name.Contains("visor"))
                return new Color(0.10f, 0.55f, 0.66f, imported.a);
            if (name.Contains("gold") || name.Contains("metal") || name.Contains("iron") || name.Contains("steel"))
                return new Color(0.72f, 0.77f, 0.82f, imported.a);
            if (name.Contains("fabric") || name.Contains("cloth") || name.Contains("cape"))
                return HeroFabricColor(heroIndex, imported.a);
            if (name.Contains("armor") || name.Contains("armour") || name.Contains("vest"))
                return HeroArmorColor(heroIndex, imported.a);

            // Exporters sometimes rename every slot to Material.00x. Use a deliberate
            // repeating field palette instead of trusting an often-white source factor.
            switch (Mathf.Abs(materialIndex + heroIndex * 3) % 8)
            {
                case 0: return new Color(0.10f, 0.30f, 0.58f, imported.a); // royal blue
                case 1: return new Color(0.68f, 0.75f, 0.81f, imported.a); // steel
                case 2: return new Color(0.65f, 0.09f, 0.16f, imported.a); // crimson
                case 3: return new Color(0.94f, 0.70f, 0.23f, imported.a); // gold
                case 4: return new Color(0.12f, 0.17f, 0.24f, imported.a); // graphite
                case 5: return new Color(0.22f, 0.43f, 0.68f, imported.a); // armour blue
                case 6: return new Color(0.88f, 0.66f, 0.49f, imported.a); // skin
                default: return new Color(0.055f, 0.065f, 0.075f, imported.a); // boots
            }
        }

private static Texture2D CreateDetailTexture(string materialName)
        {
            // Small shared grayscale detail maps preserve the glTF material's
            // authored base colour while adding visible fabric/metal surface breakup.
            const int size = 96;
            string key = string.IsNullOrEmpty(materialName) ? "generic" : materialName.ToLowerInvariant();
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
            texture.name = "PW_CharacterDetail_" + key;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            bool fabric = key.Contains("cloth") || key.Contains("fabric") || key.Contains("shoe") || key.Contains("boot");
            bool skin = key.Contains("flesh");
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float wave = fabric
                        ? 0.94f + (((x + y) % 5 == 0 || (x - y + size) % 7 == 0) ? 0.10f : 0f)
                        : (skin ? 0.97f : 0.91f + (((x * 17 + y * 31) % 13) / 120f));
                    byte value = (byte)Mathf.Clamp(Mathf.RoundToInt(wave * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(value, value, value, 255);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private void AddAnimationAlias(string alias, params string[] tokens)
        {
            if (legacyAnimation == null || legacyAnimation.GetClip(alias) != null)
                return;

            AnimationClip match = null;
            foreach (AnimationState state in legacyAnimation)
            {
                if (state == null || state.clip == null) continue;
                string clipName = state.name ?? state.clip.name ?? string.Empty;
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (clipName.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        match = state.clip;
                        break;
                    }
                }
                if (match != null) break;
            }

            // If exporters give the only looping idle/action clip a generic name,
            // use the first authored clip as a safe static/idle fallback.
            if (match == null && (alias == "idle" || alias == "aim_idle"))
            {
                foreach (AnimationState state in legacyAnimation)
                {
                    if (state != null && state.clip != null)
                    {
                        match = state.clip;
                        break;
                    }
                }
            }

            if (match != null && legacyAnimation.GetClip(alias) == null)
                legacyAnimation.AddClip(match, alias);
        }

        private void PlayLoop(string clipName)
        {
            if (legacyAnimation == null) return;
            string resolved = clipName;
            if (legacyAnimation[resolved] == null)
            {
                string token = clipName.IndexOf("idle", StringComparison.OrdinalIgnoreCase) >= 0 ? "idle"
                    : clipName.IndexOf("walk", StringComparison.OrdinalIgnoreCase) >= 0 ? "walk" : "run";
                resolved = null;
                foreach (AnimationState state in legacyAnimation)
                {
                    if (state != null && state.clip != null &&
                        state.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        resolved = state.name;
                        break;
                    }
                }
                if (string.IsNullOrEmpty(resolved)) return;
            }
            if (currentClip == resolved) return;
            legacyAnimation[resolved].wrapMode = WrapMode.Loop;
            legacyAnimation.CrossFade(resolved, 0.12f, PlayMode.StopSameLayer);
            currentClip = resolved;
        }

        private void PlayOneShot(string clipName, float blendTime)
        {
            if (legacyAnimation == null || legacyAnimation[clipName] == null)
                return;
            legacyAnimation[clipName].wrapMode = WrapMode.Once;
            legacyAnimation.CrossFade(clipName, blendTime, PlayMode.StopSameLayer);
            currentClip = clipName;
        }

        private void SetWrapMode(string clipName, WrapMode wrapMode)
        {
            if (legacyAnimation != null && legacyAnimation[clipName] != null)
                legacyAnimation[clipName].wrapMode = wrapMode;
        }

        private void Fail(string reason)
        {
            ReleaseSharedLoadSlot();
            if (!usingEmbeddedRigFallback && !string.IsNullOrEmpty(externalFileName))
                RejectedExternalFiles.Add(externalFileName);

            Debug.LogWarning("PersiaWar: selected external hero model rejected. " + reason);
            if (modelSceneRoot != null)
            {
                Destroy(modelSceneRoot);
                modelSceneRoot = null;
            }
            if (gltfImport != null)
            {
                gltfImport.Dispose();
                gltfImport = null;
            }

            // Never leave the player on the box-built CharacterModelFactory stand-in
            // merely because an external asset is missing or not truly rigged. Retry
            // with the original animated soldier embedded in Resources/SoldierChunks.
            if (!usingEmbeddedRigFallback && !string.IsNullOrEmpty(externalFileName) && loadParent != null)
            {
                usingEmbeddedRigFallback = true;
                StartupCheckpoint.Set("AndroidSelectedHeroEmbeddedRigFallbackRequested_" + externalFileName);
                loadRoutine = StartCoroutine(LoadModel(loadParent));
                return;
            }

            Failed = true;
            loadRoutine = null;
            if (!string.IsNullOrEmpty(externalFileName))
                StartupCheckpoint.Set("AndroidSelectedHeroGLBFailed_" + externalFileName);
            StylizedCharacterVisual ownerVisual = GetComponentInParent<StylizedCharacterVisual>();
            if (ownerVisual != null)
                ownerVisual.NotifyImportedCharacterFailed();
            Debug.LogError("PersiaWar: both external hero and embedded animated soldier failed. " + reason);
        }

        private void OnDestroy()
        {
            ReleaseSharedLoadSlot();
            if (gltfImport != null)
            {
                gltfImport.Dispose();
                gltfImport = null;
            }
        }
    }
}
