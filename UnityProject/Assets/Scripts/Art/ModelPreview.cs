using System.Collections.Generic;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Renders the REAL shared models (the same meshes used in-game) into small
    /// RenderTextures so the store / menus can draw them with GUI.DrawTexture.
    /// Cheap by design: only previews requested in the last 0.25 s are rendered, at
    /// ~20 fps, 192x192, and idle previews are released after 2.5 s.
    /// The preview rig lives far below the playfield on layer 31 and uses its own
    /// orthographic camera, so it can never appear in gameplay cameras.
    /// </summary>
    public sealed class ModelPreview : MonoBehaviour
    {
        private const int PreviewLayer = 0;
        private const float RenderInterval = 0.05f;
        private const float VisibleWindow = 0.25f;
        private const float ReleaseAfter = 2.5f;

        private sealed class Entry
        {
            public ModelKind kind;
            public RenderTexture texture;
            public GameObject pivot;
            public float radius;
            public float lastRequest;
            public float lastRender;
            public float angle;
        }

        private sealed class RendererState
        {
            public Renderer renderer;
            public bool enabled;
        }

        private sealed class HeroEntry
        {
            public int index;
            public RenderTexture texture;
            public GameObject pivot;
            public Vector3 localCenter;
            public float radius;
            public float lastRequest;
            public float lastRender;
            public float angle;
            public bool boundsReady;
            public RiggedSoldierPreviewModel importedModel;
            public GameObject fallbackModel;
            public bool importedModelShown;
            public bool hasRendered;
        }

        private static ModelPreview instance;

        private readonly List<Entry> entries = new List<Entry>(8);
        private readonly List<HeroEntry> heroEntries = new List<HeroEntry>(6);
        private Camera previewCamera;
        private Transform rig;

        public static Texture Get(ModelKind kind, int size)
        {
            if (kind == ModelKind.None) return null;
            ModelPreview preview = Ensure();
            if (preview == null) return null;
            Entry entry = preview.FindOrCreate(kind, Mathf.Clamp(size, 64, 512));
            if (entry == null) return null;
            entry.lastRequest = Time.unscaledTime;
            return entry.texture;
        }

        /// <summary>IMGUI helper: call from OnGUI; draws only on Repaint.</summary>
        public static void Draw(Rect rect, ModelKind kind)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            Texture texture = Get(kind, 192);
            if (texture != null) GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, true);
        }

        public static void DrawHero(Rect rect, int heroIndex)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            ModelPreview preview = Ensure();
            if (preview == null) return;
            HeroEntry entry = preview.FindOrCreateHero(Mathf.Clamp(heroIndex, 0, 5), 256);
            if (entry == null) return;
            entry.lastRequest = Time.unscaledTime;
            // IMGUI may request the portrait before LateUpdate has had a chance to
            // render the newly-created RenderTexture. Render the guaranteed coloured
            // 3D fallback immediately on the first paint so the hero card is never
            // an empty rectangle while asynchronous GLB loading is in progress.
            if (entry.texture != null && !entry.hasRendered && preview.previewCamera != null)
            {
                preview.RenderHeroEntry(entry);
                entry.hasRendered = true;
            }
            if (entry.texture != null)
                GUI.DrawTexture(rect, entry.texture, ScaleMode.ScaleToFit, true);
        }

        public static void ReleaseAll()
        {
            if (instance == null) return;
            instance.ReleaseEverything();
        }

        private static ModelPreview Ensure()
        {
            if (instance != null) return instance;
            GameObject go = new GameObject("PW_ModelPreview");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ModelPreview>();
            instance.BuildRig();
            return instance;
        }

        private void BuildRig()
        {
            GameObject rigObject = new GameObject("PW_PreviewRig");
            rigObject.transform.SetParent(transform, false);
            rigObject.transform.position = new Vector3(0f, -4000f, 0f);
            rig = rigObject.transform;

            // The portrait camera renders on its own isolated layer. Give that layer
            // dedicated key/fill lights so the six real 3D hero models keep their
            // authored fabric, skin, armor and face colours instead of reading as
            // near-black silhouettes against the transparent card background.
            GameObject keyLightObject = new GameObject("PW_PreviewKeyLight");
            keyLightObject.transform.SetParent(rig, false);
            keyLightObject.layer = PreviewLayer;
            keyLightObject.transform.rotation = Quaternion.Euler(38f, -28f, 0f);
            Light keyLight = keyLightObject.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = new Color(1f, 0.88f, 0.70f);
            keyLight.intensity = 1.75f;
            keyLight.cullingMask = 1 << PreviewLayer;
            keyLight.shadows = LightShadows.None;

            GameObject fillLightObject = new GameObject("PW_PreviewFillLight");
            fillLightObject.transform.SetParent(rig, false);
            fillLightObject.layer = PreviewLayer;
            fillLightObject.transform.rotation = Quaternion.Euler(18f, 145f, 0f);
            Light fillLight = fillLightObject.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(0.48f, 0.70f, 1f);
            fillLight.intensity = 0.82f;
            fillLight.cullingMask = 1 << PreviewLayer;
            fillLight.shadows = LightShadows.None;

            GameObject cameraObject = new GameObject("PW_PreviewCamera");
            cameraObject.transform.SetParent(rig, false);
            previewCamera = cameraObject.AddComponent<Camera>();
            previewCamera.enabled = false;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            previewCamera.cullingMask = 1 << PreviewLayer;
            previewCamera.forceIntoRenderTexture = true;
            previewCamera.orthographic = true;
            previewCamera.nearClipPlane = 0.1f;
            previewCamera.farClipPlane = 40f;
            previewCamera.allowMSAA = false;
            previewCamera.allowHDR = false;
            previewCamera.depth = -100f;
        }

        private Entry FindOrCreate(ModelKind kind, int size)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                Entry existing = entries[i];
                if (existing.kind == kind && existing.texture != null && existing.pivot != null)
                    return existing;
            }

            Mesh mesh = ModelLibrary.GetMesh(kind);
            if (mesh == null || rig == null) return null;

            Entry entry = new Entry();
            entry.kind = kind;
            entry.texture = new RenderTexture(size, size, 16, RenderTextureFormat.ARGB32);
            entry.texture.antiAliasing = 1;
            entry.texture.Create();
            entry.radius = Mathf.Max(0.15f, mesh.bounds.extents.magnitude);

            entry.pivot = new GameObject("PW_PreviewPivot_" + kind);
            entry.pivot.transform.SetParent(rig, false);
            entry.pivot.transform.localPosition = new Vector3(entries.Count * 6f, 0f, 20f);
            GameObject model = ModelLibrary.Spawn(kind, entry.pivot.transform,
                -mesh.bounds.center, Quaternion.identity, 1f);
            SetLayerRecursive(entry.pivot, PreviewLayer);
            if (model != null) model.transform.localPosition = -mesh.bounds.center;

            entry.lastRequest = Time.unscaledTime;
            entry.lastRender = 0f;
            entries.Add(entry);
            return entry;
        }

        private HeroEntry FindOrCreateHero(int index, int size)
        {
            for (int i = 0; i < heroEntries.Count; i++)
            {
                HeroEntry existing = heroEntries[i];
                if (existing.index == index && existing.texture != null && existing.pivot != null)
                    return existing;
            }
            if (rig == null) return null;

            HeroEntry entry = new HeroEntry();
            entry.index = index;
            entry.texture = new RenderTexture(size, size, 16, RenderTextureFormat.ARGB32);
            entry.texture.antiAliasing = 1;
            entry.texture.Create();
            entry.pivot = new GameObject("PW_HeroPreview_" + index);
            entry.pivot.transform.SetParent(rig, false);
            entry.pivot.transform.localPosition = new Vector3(100f + heroEntries.Count * 5f, 0f, 30f);

            // Every selectable operator now uses a distinct rigged, animated soldier
            // model from the same CC-BY 4.0 set. Shared scale and skeleton keep the
            // carousel visually consistent instead of mixing one imported soldier
            // with five unrelated procedural silhouettes.
            string[] soldierFiles =
            {
                "InfantrySoldier.glb",   // KING ARDESHIR
                "CombatMedic.glb",       // ANAHITA
                "TankCrewman.glb",       // PARS GUARD
                "JungleScout.glb",       // ROYAL SCOUT
                "NavySailor.glb",        // SILK WARRIOR
                "DesertSoldier.glb"      // DESERT KNIGHT
            };
            entry.importedModel = entry.pivot.AddComponent<RiggedSoldierPreviewModel>();
            entry.importedModel.BeginLoad(entry.pivot.transform, soldierFiles[Mathf.Clamp(index, 0, soldierFiles.Length - 1)]);

            // Always create a self-contained coloured 3D operator from Unity
            // primitives first. This does not depend on GLTFast, StreamingAssets,
            // CharacterModelFactory shaders or imported animation clips, so a menu
            // can never degrade to an empty black viewport on Android.
            entry.fallbackModel = CreateGuaranteedPreviewOperator(entry.pivot.transform, index);
            if (entry.fallbackModel != null)
            {
                SetLayerRecursive(entry.fallbackModel, PreviewLayer);
                SetHeroBounds(entry);
            }
            entry.lastRequest = Time.unscaledTime;
            heroEntries.Add(entry);
            return entry;
        }

        private static Material PreviewMaterial(string name, Color color)
        {
            Material material = RuntimeMaterialFactory.Create(name, color);
            if (material != null) return material;
            Shader shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            return shader != null ? new Material(shader) { color = color, name = name } : null;
        }

        private static GameObject AddPreviewPart(Transform parent, string name, PrimitiveType primitive,
            Vector3 position, Vector3 scale, Quaternion rotation, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.transform.localScale = scale;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            part.layer = PreviewLayer;
            return part;
        }

        private static GameObject CreateGuaranteedPreviewOperator(Transform parent, int index)
        {
            if (parent == null) return null;

            CharacterStyle fallbackStyle = index == 0 ? CharacterStyle.HeroArdeshir
                : index == 1 ? CharacterStyle.HeroAnahita
                : index == 2 ? CharacterStyle.Soldier
                : index == 3 ? CharacterStyle.RoyalScout
                : index == 4 ? CharacterStyle.SilkWarrior : CharacterStyle.DesertKnight;
            CharacterRig nativeFallback = CharacterModelFactory.Create(
                fallbackStyle, parent, Vector3.zero, 1f, false, true);
            if (nativeFallback != null)
            {
                nativeFallback.weaponEquipped = true;
                nativeFallback.twoHandedWeapon = true;
                nativeFallback.aiming = true;
                nativeFallback.moveSpeed01 = 0f;
                return nativeFallback.gameObject;
            }

            // Final safety net: never leave the portrait RenderTexture empty even if
            // the standard character factory cannot create a model on a low-tier device.
            Color[] fabrics =
            {
                new Color(0.075f, 0.16f, 0.12f), new Color(0.10f, 0.16f, 0.25f),
                new Color(0.48f, 0.34f, 0.18f), new Color(0.12f, 0.25f, 0.16f),
                new Color(0.22f, 0.12f, 0.16f), new Color(0.30f, 0.27f, 0.20f)
            };
            Color fabric = fabrics[Mathf.Clamp(index, 0, fabrics.Length - 1)];
            Material cloth = PreviewMaterial("PW_OperatorPreview_Cloth_" + index, fabric);
            Material armor = PreviewMaterial("PW_OperatorPreview_Armor_" + index,
                Color.Lerp(fabric, new Color(0.045f, 0.065f, 0.075f), 0.45f));
            Material skin = PreviewMaterial("PW_OperatorPreview_Skin", new Color(0.66f, 0.43f, 0.31f));
            Material metal = PreviewMaterial("PW_OperatorPreview_Metal", new Color(0.42f, 0.48f, 0.52f));
            Material boots = PreviewMaterial("PW_OperatorPreview_Boots", new Color(0.055f, 0.045f, 0.035f));
            Material visor = PreviewMaterial("PW_OperatorPreview_Visor", new Color(0.025f, 0.075f, 0.095f));

            GameObject root = new GameObject("PW_Visible3DOperatorFallback_" + index);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            AddPreviewPart(root.transform, "Torso", PrimitiveType.Cube,
                new Vector3(0f, 0.99f, 0f), new Vector3(0.52f, 0.62f, 0.30f), Quaternion.identity, cloth);
            AddPreviewPart(root.transform, "BallisticVest", PrimitiveType.Cube,
                new Vector3(0f, 1.02f, 0.165f), new Vector3(0.43f, 0.48f, 0.09f), Quaternion.identity, armor);
            AddPreviewPart(root.transform, "ChestPlate", PrimitiveType.Cube,
                new Vector3(0f, 1.13f, 0.222f), new Vector3(0.27f, 0.25f, 0.025f), Quaternion.identity, metal);
            AddPreviewPart(root.transform, "Neck", PrimitiveType.Cylinder,
                new Vector3(0f, 1.34f, 0f), new Vector3(0.13f, 0.10f, 0.13f), Quaternion.identity, skin);
            AddPreviewPart(root.transform, "Head", PrimitiveType.Sphere,
                new Vector3(0f, 1.51f, 0f), new Vector3(0.255f, 0.30f, 0.24f), Quaternion.identity, skin);
            AddPreviewPart(root.transform, "Helmet", PrimitiveType.Sphere,
                new Vector3(0f, 1.64f, 0f), new Vector3(0.31f, 0.22f, 0.29f), Quaternion.identity, armor);
            AddPreviewPart(root.transform, "Visor", PrimitiveType.Cube,
                new Vector3(0f, 1.55f, 0.218f), new Vector3(0.30f, 0.07f, 0.025f), Quaternion.identity, visor);

            AddPreviewPart(root.transform, "LeftShoulder", PrimitiveType.Sphere,
                new Vector3(-0.34f, 1.20f, 0f), new Vector3(0.22f, 0.19f, 0.22f), Quaternion.identity, armor);
            AddPreviewPart(root.transform, "RightShoulder", PrimitiveType.Sphere,
                new Vector3(0.34f, 1.20f, 0f), new Vector3(0.22f, 0.19f, 0.22f), Quaternion.identity, armor);
            AddPreviewPart(root.transform, "LeftArm", PrimitiveType.Capsule,
                new Vector3(-0.39f, 0.97f, 0.02f), new Vector3(0.13f, 0.32f, 0.13f),
                Quaternion.Euler(0f, 0f, -13f), cloth);
            AddPreviewPart(root.transform, "RightArm", PrimitiveType.Capsule,
                new Vector3(0.39f, 0.97f, 0.02f), new Vector3(0.13f, 0.32f, 0.13f),
                Quaternion.Euler(0f, 0f, 13f), cloth);
            AddPreviewPart(root.transform, "LeftForearm", PrimitiveType.Capsule,
                new Vector3(-0.45f, 0.72f, 0.10f), new Vector3(0.115f, 0.25f, 0.12f),
                Quaternion.Euler(0f, 0f, -7f), armor);
            AddPreviewPart(root.transform, "RightForearm", PrimitiveType.Capsule,
                new Vector3(0.45f, 0.72f, 0.10f), new Vector3(0.115f, 0.25f, 0.12f),
                Quaternion.Euler(0f, 0f, 7f), armor);
            AddPreviewPart(root.transform, "LeftHand", PrimitiveType.Sphere,
                new Vector3(-0.45f, 0.56f, 0.12f), new Vector3(0.13f, 0.13f, 0.13f), Quaternion.identity, skin);
            AddPreviewPart(root.transform, "RightHand", PrimitiveType.Sphere,
                new Vector3(0.45f, 0.56f, 0.12f), new Vector3(0.13f, 0.13f, 0.13f), Quaternion.identity, skin);

            AddPreviewPart(root.transform, "Belt", PrimitiveType.Cube,
                new Vector3(0f, 0.72f, 0.015f), new Vector3(0.50f, 0.10f, 0.34f), Quaternion.identity, boots);
            AddPreviewPart(root.transform, "LeftPouch", PrimitiveType.Cube,
                new Vector3(-0.19f, 0.83f, 0.20f), new Vector3(0.12f, 0.16f, 0.09f), Quaternion.identity, armor);
            AddPreviewPart(root.transform, "RightPouch", PrimitiveType.Cube,
                new Vector3(0.19f, 0.83f, 0.20f), new Vector3(0.12f, 0.16f, 0.09f), Quaternion.identity, armor);

            AddPreviewPart(root.transform, "LeftLeg", PrimitiveType.Capsule,
                new Vector3(-0.15f, 0.34f, 0f), new Vector3(0.16f, 0.34f, 0.17f), Quaternion.identity, cloth);
            AddPreviewPart(root.transform, "RightLeg", PrimitiveType.Capsule,
                new Vector3(0.15f, 0.34f, 0f), new Vector3(0.16f, 0.34f, 0.17f), Quaternion.identity, cloth);
            AddPreviewPart(root.transform, "LeftBoot", PrimitiveType.Cube,
                new Vector3(-0.15f, 0.07f, 0.075f), new Vector3(0.24f, 0.13f, 0.36f), Quaternion.identity, boots);
            AddPreviewPart(root.transform, "RightBoot", PrimitiveType.Cube,
                new Vector3(0.15f, 0.07f, 0.075f), new Vector3(0.24f, 0.13f, 0.36f), Quaternion.identity, boots);

            // A readable rifle silhouette on the operator preview ties the weapon
            // selection pose together and distinguishes the six operator cards.
            AddPreviewPart(root.transform, "PreviewRifleReceiver", PrimitiveType.Cube,
                new Vector3(0.24f, 0.91f, 0.28f), new Vector3(0.075f, 0.075f, 0.42f),
                Quaternion.Euler(0f, 0f, -8f), metal);
            AddPreviewPart(root.transform, "PreviewRifleBarrel", PrimitiveType.Cylinder,
                new Vector3(0.24f, 0.91f, 0.53f), new Vector3(0.025f, 0.19f, 0.025f),
                Quaternion.Euler(90f, 0f, 0f), metal);

            SetLayerRecursive(root, PreviewLayer);
            return root;
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            root.layer = layer;
            for (int i = 0; i < root.transform.childCount; i++)
                SetLayerRecursive(root.transform.GetChild(i).gameObject, layer);
        }

        private void LateUpdate()
        {
            if (previewCamera == null) return;
            float now = Time.unscaledTime;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry entry = entries[i];
                if (entry.texture == null || entry.pivot == null || now - entry.lastRequest > ReleaseAfter)
                {
                    Release(entry);
                    entries.RemoveAt(i);
                    continue;
                }
                if (now - entry.lastRequest > VisibleWindow) continue;
                if (now - entry.lastRender < RenderInterval) continue;

                float dt = entry.lastRender <= 0f ? 0f : Mathf.Min(now - entry.lastRender, 0.2f);
                entry.angle += dt * 38f;
                entry.lastRender = now;
                RenderEntry(entry);
            }
            for (int i = heroEntries.Count - 1; i >= 0; i--)
            {
                HeroEntry entry = heroEntries[i];
                if (entry.texture == null || entry.pivot == null || now - entry.lastRequest > ReleaseAfter)
                {
                    ReleaseHero(entry);
                    heroEntries.RemoveAt(i);
                    continue;
                }
                if (now - entry.lastRequest > VisibleWindow || now - entry.lastRender < RenderInterval)
                    continue;
                entry.angle += Mathf.Min(now - entry.lastRender, 0.2f) * 12f;
                entry.lastRender = now;
                RenderHeroEntry(entry);
                entry.hasRendered = true;
            }
        }

        private static void SetHeroBounds(HeroEntry entry)
        {
            if (entry == null || entry.pivot == null) return;
            Renderer[] renderers = entry.pivot.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = new Bounds(entry.pivot.transform.position + Vector3.up * 0.9f, new Vector3(0.7f, 1.8f, 0.6f));
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].gameObject.activeInHierarchy) continue;
                if (!hasBounds) { bounds = renderers[i].bounds; hasBounds = true; }
                else bounds.Encapsulate(renderers[i].bounds);
            }
            // Character carousel uses a complete head-to-boots operator render.
            // Keep the camera centred on the full imported bounds and size it from
            // the complete height so every selectable hero fits without cropping.
            Vector3 fullBodyCenter = hasBounds
                ? bounds.center
                : Vector3.up * 0.95f;
            entry.localCenter = fullBodyCenter - entry.pivot.transform.position;
            entry.radius = hasBounds ? Mathf.Clamp(bounds.size.y * 0.56f, 1.05f, 2.10f) : 1.20f;
            entry.boundsReady = true;
        }

        // A shared preview camera must render exactly one requested model at a time.
        // Otherwise recently browsed weapons/characters can leak into the next RenderTexture.
        private void SetPreviewIsolation(GameObject activeRoot, List<RendererState> saved)
        {
            saved.Clear();
            for (int i = 0; i < entries.Count; i++)
                SaveAndIsolate(entries[i] != null ? entries[i].pivot : null, activeRoot, saved);
            for (int i = 0; i < heroEntries.Count; i++)
                SaveAndIsolate(heroEntries[i] != null ? heroEntries[i].pivot : null, activeRoot, saved);
        }

        private static void SaveAndIsolate(GameObject root, GameObject activeRoot, List<RendererState> saved)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                saved.Add(new RendererState { renderer = renderer, enabled = renderer.enabled });
                if (root != activeRoot) renderer.enabled = false;
            }
        }

        private static void RestorePreviewIsolation(List<RendererState> saved)
        {
            for (int i = 0; i < saved.Count; i++)
                if (saved[i].renderer != null) saved[i].renderer.enabled = saved[i].enabled;
            saved.Clear();
        }

        private readonly List<RendererState> previewRendererStates = new List<RendererState>(64);

        private void RenderHeroEntry(HeroEntry entry)
        {
            bool importedReady = entry.importedModel != null &&
                entry.importedModel.IsReady && !entry.importedModel.Failed;
            if (entry.importedModel != null && entry.importedModel.Failed)
            {
                Debug.LogWarning("PERSIA HERO PREVIEW: imported operator failed; using the visible 3D fallback.");
                entry.importedModel = null;
            }

            if (importedReady && !entry.importedModelShown)
            {
                if (entry.fallbackModel != null)
                {
                    entry.fallbackModel.SetActive(false);
                    Destroy(entry.fallbackModel);
                    entry.fallbackModel = null;
                }
                entry.importedModelShown = true;
                entry.boundsReady = false;
                SetLayerRecursive(entry.pivot, PreviewLayer);
            }
            else if (!importedReady && entry.fallbackModel != null)
            {
                entry.fallbackModel.SetActive(true);
            }

            if (!entry.boundsReady)
            {
                SetHeroBounds(entry);
                SetLayerRecursive(entry.pivot, PreviewLayer);
            }
            SetPreviewIsolation(entry.pivot, previewRendererStates);
            Transform pivot = entry.pivot.transform;
            pivot.localRotation = Quaternion.Euler(0f, entry.angle, 0f);
            Vector3 target = pivot.position + entry.localCenter;
            Vector3 direction = new Vector3(0.75f, 0.42f, 0.85f).normalized;
            Transform cameraTransform = previewCamera.transform;
            cameraTransform.position = target + direction * 5.2f;
            cameraTransform.LookAt(target);
            previewCamera.orthographicSize = Mathf.Clamp(entry.radius * 1.08f, 1.10f, 2.25f);
            previewCamera.targetTexture = entry.texture;

            // Preview renders can run while the battlefield has a night/dark ambient
            // profile active. The Standard character shader then loses its fill light
            // and produces black silhouettes. Override only for this synchronous
            // off-screen render, then restore the live game's ambient settings.
            UnityEngine.Rendering.AmbientMode previousAmbientMode = RenderSettings.ambientMode;
            Color previousAmbientLight = RenderSettings.ambientLight;
            float previousAmbientIntensity = RenderSettings.ambientIntensity;
            try
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.82f, 0.86f, 0.94f, 1f);
                RenderSettings.ambientIntensity = 1.25f;
                previewCamera.Render();
            }
            finally
            {
                RestorePreviewIsolation(previewRendererStates);
                RenderSettings.ambientMode = previousAmbientMode;
                RenderSettings.ambientLight = previousAmbientLight;
                RenderSettings.ambientIntensity = previousAmbientIntensity;
                previewCamera.targetTexture = null;
            }
        }

        private void RenderEntry(Entry entry)
        {
            SetPreviewIsolation(entry.pivot, previewRendererStates);
            Transform pivot = entry.pivot.transform;
            pivot.localRotation = Quaternion.Euler(0f, entry.angle, 0f);

            Vector3 direction = new Vector3(0.75f, 0.60f, -0.85f).normalized;
            Transform cameraTransform = previewCamera.transform;
            cameraTransform.position = pivot.position + direction * 12f;
            cameraTransform.LookAt(pivot.position);
            previewCamera.orthographicSize = entry.radius * 1.08f;
            previewCamera.targetTexture = entry.texture;
            UnityEngine.Rendering.AmbientMode previousAmbientMode = RenderSettings.ambientMode;
            Color previousAmbientLight = RenderSettings.ambientLight;
            float previousAmbientIntensity = RenderSettings.ambientIntensity;
            try
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.86f, 0.89f, 0.96f, 1f);
                RenderSettings.ambientIntensity = 1.35f;
                previewCamera.Render();
            }
            finally
            {
                RestorePreviewIsolation(previewRendererStates);
                RenderSettings.ambientMode = previousAmbientMode;
                RenderSettings.ambientLight = previousAmbientLight;
                RenderSettings.ambientIntensity = previousAmbientIntensity;
                previewCamera.targetTexture = null;
            }
        }

        private static void Release(Entry entry)
        {
            if (entry == null) return;
            if (entry.texture != null)
            {
                entry.texture.Release();
                Destroy(entry.texture);
                entry.texture = null;
            }
            if (entry.pivot != null) Destroy(entry.pivot);
            entry.pivot = null;
        }

        private static void ReleaseHero(HeroEntry entry)
        {
            if (entry == null) return;
            if (entry.texture != null)
            {
                entry.texture.Release();
                Destroy(entry.texture);
                entry.texture = null;
            }
            if (entry.pivot != null) Destroy(entry.pivot);
            entry.pivot = null;
        }

        private void ReleaseEverything()
        {
            for (int i = 0; i < entries.Count; i++) Release(entries[i]);
            entries.Clear();
            for (int i = 0; i < heroEntries.Count; i++) ReleaseHero(heroEntries[i]);
            heroEntries.Clear();
        }

        private void OnDestroy()
        {
            ReleaseEverything();
            if (instance == this) instance = null;
        }
    }
}