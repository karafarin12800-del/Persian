using System;
using System.Collections;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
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

        public void BeginLoad(Transform parent)
        {
            if (loadRoutine != null || IsReady || Failed || parent == null)
                return;
            loadRoutine = StartCoroutine(LoadModel(parent));
        }

        private IEnumerator LoadModel(Transform parent)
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

            byte[] glbBytes;
            try
            {
                glbBytes = Convert.FromBase64String(encoded.ToString());
            }
            catch (FormatException exception)
            {
                Fail("The bundled tactical soldier data is invalid: " + exception.Message);
                yield break;
            }

            gltfImport = new GltfImport();
            var settings = new ImportSettings
            {
                AnimationMethod = AnimationMethod.Legacy,
                GenerateMipMaps = true,
                AnisotropicFilterLevel = 4
            };
            Task<bool> loadTask = gltfImport.Load(glbBytes, null, settings);
            while (!loadTask.IsCompleted)
                yield return null;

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
            while (!instantiateTask.IsCompleted)
                yield return null;

            if (instantiateTask.IsFaulted || instantiateTask.IsCanceled || !instantiateTask.Result)
            {
                string reason = instantiateTask.Exception != null ? instantiateTask.Exception.GetBaseException().Message : "Tactical soldier scene instantiation failed.";
                Fail(reason);
                yield break;
            }

            legacyAnimation = modelSceneRoot.GetComponentInChildren<Animation>(true);
            if (legacyAnimation == null || legacyAnimation.GetClip("idle") == null)
            {
                Fail("The imported tactical soldier did not expose its expected legacy animation clips.");
                yield break;
            }

            legacyAnimation.playAutomatically = false;
            legacyAnimation.cullingType = AnimationCullingType.AlwaysAnimate;
            SetWrapMode("idle", WrapMode.Loop);
            SetWrapMode("run", WrapMode.Loop);
            SetWrapMode("aim_idle", WrapMode.Loop);
            SetWrapMode("aim_run", WrapMode.Loop);
            SetWrapMode("aim_walk", WrapMode.Loop);
            SetWrapMode("shoot", WrapMode.Once);
            SetWrapMode("reload", WrapMode.Once);
            SetWrapMode("melee", WrapMode.Once);
            SetWrapMode("death", WrapMode.Once);

            Transform[] bones = modelSceneRoot.GetComponentsInChildren<Transform>(true);
            Transform identityAnchor = null;
            // The bundled WeaponSocket is authored with a 100x child scale and a
            // large offset. Bind the runtime weapon to the actual right-hand bone.
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i].name == "mixamorig:RightHand")
                    WeaponMount = bones[i];
                else if (bones[i].name == "mixamorig:Spine2")
                    identityAnchor = bones[i];
            }
            if (WeaponMount == null)
            {
                Fail("The tactical soldier is missing its right-hand weapon socket.");
                yield break;
            }
            if (identityAnchor == null)
            {
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i].name == "mixamorig:Spine1") { identityAnchor = bones[i]; break; }
            }

            var renderers = modelSceneRoot.GetComponentsInChildren<Renderer>(true);
            ApplyAndroidCharacterMaterials(renderers);
            ApplyPersianHeroAccessories(identityAnchor);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderers[i].receiveShadows = true;
            }

            IsReady = true;
            loadRoutine = null;
            PlayLoop("idle");
            StartupCheckpoint.Set("AndroidImportedTacticalSoldierReady");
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

            // Rebind glTFast PBR materials to the project's included mobile shader.
            // This prevents stripped/unsupported glTF shaders from rendering magenta.
            // Force-include the project-owned shader in Android builds; Shader.Find
            // alone can return null after player-build shader stripping.
            Shader mobileShader = Resources.Load<Shader>("PersiaWarMobileLit");
            if (mobileShader == null || !mobileShader.isSupported)
                mobileShader = Shader.Find("PersiaWar/MobileLit");
            if (mobileShader == null || !mobileShader.isSupported)
                mobileShader = Shader.Find("Standard");
            if (mobileShader == null || !mobileShader.isSupported)
                mobileShader = Shader.Find("Legacy Shaders/Diffuse");
            if (mobileShader == null)
            {
                Debug.LogWarning("PersiaWar: no compatible mobile character shader was found.");
                return;
            }

            int globalMaterialIndex = 0;
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                Material[] sourceMaterials = renderer.sharedMaterials;
                if (sourceMaterials == null || sourceMaterials.Length == 0) continue;
                var converted = new Material[sourceMaterials.Length];

                for (int m = 0; m < sourceMaterials.Length; m++)
                {
                    Material source = sourceMaterials[m];
                    Material target = new Material(mobileShader);
                    target.name = source != null ? source.name + "_PWMobile" : "PWMobileCharacter";
                    if (source != null)
                    {
                        Texture texture = source.mainTexture;
                        if (texture == null && source.HasProperty("_BaseColorTexture"))
                            texture = source.GetTexture("_BaseColorTexture");
                        if (texture == null && source.HasProperty("_BaseMap"))
                            texture = source.GetTexture("_BaseMap");
                        if (texture == null && source.HasProperty("_BaseColorMap"))
                            texture = source.GetTexture("_BaseColorMap");
                        if (texture == null && source.HasProperty("_MainTex"))
                            texture = source.GetTexture("_MainTex");
                        if (texture != null && target.HasProperty("_MainTex"))
                            target.SetTexture("_MainTex", texture);
                        if (texture != null && target.HasProperty("_BaseMap"))
                            target.SetTexture("_BaseMap", texture);

                        // glTFast exposes glTF PBR baseColorFactor as _BaseColor
                        // on its imported material. Reading only _Color left every
                        // converted material white, which is why the soldier appeared
                        // untextured/washed out in the Android build.
                        // Prefer glTF's authored PBR factor over a shader's default
                        // _Color value. Some import configurations expose both, with
                        // _Color left white even when the source armor is dark olive/metal.
                        Color tint = Color.white;
                        if (source.HasProperty("_BaseColorFactor"))
                            tint = source.GetColor("_BaseColorFactor");
                        else if (source.HasProperty("_BaseColor"))
                            tint = source.GetColor("_BaseColor");
                        else if (source.HasProperty("_Color"))
                            tint = source.GetColor("_Color");
                        int paletteIndex = globalMaterialIndex++;
                        tint = ApplyPersianSoldierPalette(source.name, tint, paletteIndex);
                        if (target.HasProperty("_Color"))
                            target.SetColor("_Color", tint);
                        if (target.HasProperty("_BaseColor"))
                            target.SetColor("_BaseColor", tint);
                        if (target.HasProperty("_BaseColorFactor"))
                            target.SetColor("_BaseColorFactor", tint);

                        float metallic = source.HasProperty("_Metallic")
                            ? Mathf.Clamp01(source.GetFloat("_Metallic")) : 0f;
                        float smoothness = 0.28f;
                        if (source.HasProperty("_Glossiness"))
                            smoothness = Mathf.Clamp01(source.GetFloat("_Glossiness"));
                        else if (source.HasProperty("_Roughness"))
                            smoothness = 1f - Mathf.Clamp01(source.GetFloat("_Roughness"));
                        if (target.HasProperty("_Metallic"))
                            target.SetFloat("_Metallic", metallic);
                        if (target.HasProperty("_Glossiness"))
                            target.SetFloat("_Glossiness", smoothness);

                        if (texture == null)
                            texture = CreateDetailTexture(source.name);
                        if (texture != null && target.HasProperty("_MainTex"))
                            target.SetTexture("_MainTex", texture);
                    }
                    converted[m] = target;
                }
                renderer.sharedMaterials = converted;

                // glTFast may leave a per-renderer MaterialPropertyBlock on imported
                // skinned meshes. Reapply the mapped colour/surface to each slot so
                // an inherited white block cannot wash out the whole player.
                MaterialPropertyBlock paletteBlock = new MaterialPropertyBlock();
                for (int m = 0; m < converted.Length; m++)
                {
                    Material mapped = converted[m];
                    if (mapped == null)
                        continue;
                    paletteBlock.Clear();
                    renderer.GetPropertyBlock(paletteBlock, m);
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
        }

        private static Color ApplyPersianSoldierPalette(string materialName, Color imported, int materialIndex)
        {
            // Use an intentionally readable Persian field palette. The previous
            // subdued navy/black values collapsed into a near-white/grey silhouette
            // on the low-end Android preview and battlefield ambient profile.
            string name = materialName ?? string.Empty;
            Color palette;
            if (name.IndexOf("Clothes", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 0)
                palette = new Color(0.12f, 0.34f, 0.56f, imported.a);          // deep royal blue cloth
            else if (name.IndexOf("Iron", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 1)
                palette = new Color(0.68f, 0.77f, 0.84f, imported.a);          // bright blue-grey steel
            else if (name.IndexOf("Fabric", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 2)
                palette = new Color(0.66f, 0.19f, 0.25f, imported.a);          // Persian crimson leather
            else if (name.IndexOf("Metal", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 3)
                palette = new Color(0.96f, 0.72f, 0.25f, imported.a);          // warm gold fittings
            else if (name.IndexOf("Elements", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 4)
                palette = new Color(0.13f, 0.18f, 0.25f, imported.a);          // readable graphite
            else if (name.IndexOf("Armor", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 5)
                palette = new Color(0.23f, 0.43f, 0.67f, imported.a);          // visible blue armour plates
            else if (name.IndexOf("Flesh", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 6)
                palette = new Color(0.82f, 0.59f, 0.43f, imported.a);          // warm skin
            else if (name.IndexOf("Shoes", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 7)
                palette = new Color(0.20f, 0.23f, 0.28f, imported.a);
            else if (name.IndexOf("Boots", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 8)
                palette = new Color(0.12f, 0.15f, 0.20f, imported.a);
            else if (name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 9)
                palette = new Color(0.13f, 0.62f, 0.70f, imported.a);
            else if (name.IndexOf("Skin", StringComparison.OrdinalIgnoreCase) >= 0 || materialIndex == 10)
                palette = new Color(0.88f, 0.67f, 0.49f, imported.a);
            else
            {
                // Some exported soldier meshes use generic names such as Material.001
                // and therefore bypass the semantic branches above. Never let those
                // slots fall back to the imported white default: alternate a restrained
                // steel-blue and graphite treatment while keeping the authored texture.
                int fallbackSlot = Mathf.Abs(materialIndex) % 3;
                palette = fallbackSlot == 0
                    ? new Color(0.16f, 0.34f, 0.52f, imported.a)
                    : fallbackSlot == 1
                        ? new Color(0.68f, 0.75f, 0.80f, imported.a)
                        : new Color(0.12f, 0.17f, 0.23f, imported.a);
            }

            // Do not multiply by the source's intentionally near-black factors; the
            // mesh/material names supply the intended visible colour family.
            return palette;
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

        private void PlayLoop(string clipName)
        {
            if (legacyAnimation == null || legacyAnimation[clipName] == null || currentClip == clipName)
                return;
            legacyAnimation[clipName].wrapMode = WrapMode.Loop;
            legacyAnimation.CrossFade(clipName, 0.12f, PlayMode.StopSameLayer);
            currentClip = clipName;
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
            Failed = true;
            loadRoutine = null;
            Debug.LogWarning("PersiaWar: imported tactical soldier unavailable; keep the existing hero presentation. " + reason);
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
        }

        private void OnDestroy()
        {
            if (gltfImport != null)
            {
                gltfImport.Dispose();
                gltfImport = null;
            }
        }
    }
}
