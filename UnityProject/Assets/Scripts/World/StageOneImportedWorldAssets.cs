using System.Collections;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Stage 1 visual-only environment asset pass. It preserves the authored house
    /// footprints/doors and all tree collision/occlusion colliders while upgrading
    /// visible tree meshes and adding three Kenney residential houses plus two
    /// Quaternius landmark buildings on unused blocks.
    /// </summary>
    public sealed class StageOneImportedWorldAssets : MonoBehaviour
    {
        private Transform worldRoot;
        private GameBootstrap bootstrap;
        private StageOneGltfRuntime runtime;

        public static void Build(Transform worldRoot, GameBootstrap owner)
        {
            if (worldRoot == null || owner == null || worldRoot.Find("PW_StageOneImportedWorldAssets") != null)
                return;

            GameObject host = new GameObject("PW_StageOneImportedWorldAssets");
            host.transform.SetParent(worldRoot, false);
            StageOneImportedWorldAssets pass = host.AddComponent<StageOneImportedWorldAssets>();
            pass.worldRoot = worldRoot;
            pass.bootstrap = owner;
            pass.runtime = StageOneGltfRuntime.Ensure(worldRoot);
        }

        private IEnumerator Start()
        {
            // Let the complete procedural city finish creating its tree roots,
            // colliders, minimap landmarks and interactive house interiors first.
            yield return null;
            ReplaceTreeMeshes();
            SpawnLandmarkBuildings();
            SpawnResidentialHouses();
        }

        private void ReplaceTreeMeshes()
        {
            Transform[] all = worldRoot.GetComponentsInChildren<Transform>(true);
            int treeCount = 0;

            for (int i = 0; i < all.Length; i++)
            {
                Transform treeRoot = all[i];
                if (treeRoot == null || treeRoot.name != "Tree_OcclusionRoot")
                    continue;

                Transform oldCanopy = treeRoot.Find("TreeCanopy_MeshKit");
                if (oldCanopy == null)
                    continue;

                Vector3 ground = oldCanopy.position;
                ground.y = bootstrap.GetStageOneVisualGroundHeight(ground.x, ground.z);

                Renderer[] previousRenderers = treeRoot.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < previousRenderers.Length; r++)
                    if (previousRenderers[r] != null)
                        previousRenderers[r].enabled = false;

                GameObject anchor = new GameObject("PW_ImportedOakTree_" + treeCount);
                anchor.transform.SetParent(worldRoot, false);
                anchor.transform.position = Vector3.zero;
                int index = treeCount++;

                string treeAsset = index % 3 == 0 ? "TreeRound"
                    : (index % 3 == 1 ? "TreeBroad" : "TreePine");
                float treeHeight = index % 3 == 0 ? 5.0f : (index % 3 == 1 ? 5.6f : 6.2f);
                runtime.RequestModel(treeAsset, anchor.transform,
                    (sceneRoot, animation) =>
                    {
                        FitSceneToHeight(sceneRoot, treeHeight);
                        ApplyTreePalette(sceneRoot, treeAsset, index);
                        sceneRoot.name = "PW_Quaternius_" + treeAsset + "_Mesh";
                        anchor.transform.position = ground;
                        anchor.transform.rotation = Quaternion.Euler(0f, (index * 47f) % 360f, 0f);
                        StartupCheckpoint.Set("StageOneTree_" + treeAsset + "_" + (index + 1) + "_Ready");
                    },
                    reason =>
                    {
                        Debug.LogWarning("PERSIA_STAGE1_ASSETS: oak tree replacement failed; retaining the original tree. " + reason);
                        for (int r = 0; r < previousRenderers.Length; r++)
                            if (previousRenderers[r] != null)
                                previousRenderers[r].enabled = true;
                        Destroy(anchor);
                    });
            }

            Debug.Log("PERSIA_STAGE1_ASSETS: requested " + treeCount + " varied low-poly tree models.");
        }

        private static void ApplyTreePalette(GameObject sceneRoot, string assetKey, int variant)
        {
            if (sceneRoot == null)
                return;

            // These three GLBs ship with one neutral grey material and no texture.
            // Their leaves and bark are separate named meshes, so tint each renderer
            // independently while preserving the original geometry and tree colliders.
            Color leafTint = assetKey == "TreePine"
                ? new Color(0.24f, 0.66f, 0.31f)
                : assetKey == "TreeBroad"
                    ? new Color(0.38f, 0.76f, 0.30f)
                    : new Color(0.50f, 0.80f, 0.29f);
            float variation = (variant % 3) * 0.035f;
            leafTint = new Color(
                Mathf.Clamp01(leafTint.r + variation),
                Mathf.Clamp01(leafTint.g - variation * 0.35f),
                Mathf.Clamp01(leafTint.b),
                1f);
            Color barkTint = new Color(0.78f, 0.52f, 0.29f, 1f);

            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                string nodeName = renderer.gameObject.name;
                Transform parent = renderer.transform.parent;
                while (parent != null && parent != sceneRoot.transform)
                {
                    nodeName += "_" + parent.name;
                    parent = parent.parent;
                }

                bool leaves = nodeName.IndexOf("Leaf", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool bark = nodeName.IndexOf("Bark", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nodeName.IndexOf("Trunk", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!leaves && !bark)
                    leaves = i == 0;

                Material[] materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null || !material.HasProperty("_Color"))
                        continue;

                    Color source = material.GetColor("_Color");
                    Color tint = leaves ? leafTint : barkTint;
                    block.Clear();
                    renderer.GetPropertyBlock(block, m);
                    block.SetColor("_Color", new Color(
                        source.r * tint.r,
                        source.g * tint.g,
                        source.b * tint.b,
                        source.a));
                    if (material.HasProperty("_Metallic"))
                        block.SetFloat("_Metallic", 0.02f);
                    if (material.HasProperty("_Glossiness"))
                        block.SetFloat("_Glossiness", leaves ? 0.18f : 0.22f);
                    renderer.SetPropertyBlock(block, m);
                }
            }

            StartupCheckpoint.Set("StageOneTreePaletteReady_" + assetKey + "_" + variant);
        }

        private void SpawnLandmarkBuildings()
        {
            // These are intentionally empty block centers in the original 30-house
            // layout. Existing houses, doors, rescue room, loot positions and their
            // collision footprints are not moved or replaced.
            Vector3[] landmarks =
            {
                new Vector3(-7f, 0f, -79f),
                new Vector3(-31f, 0f, -31f)
            };

            for (int i = 0; i < landmarks.Length; i++)
            {
                Vector3 position = landmarks[i];
                position.y = bootstrap.GetStageOneVisualGroundHeight(position.x, position.z);

                GameObject landmark = new GameObject("PW_ImportedDowntownLandmark_" + (i + 1));
                landmark.transform.SetParent(worldRoot, false);
                landmark.transform.position = Vector3.zero;

                int index = i;
                runtime.RequestModel(StageOneGltfRuntime.CityBuildingAsset, landmark.transform,
                    (sceneRoot, animation) =>
                    {
                        FitSceneToHeight(sceneRoot, 10.4f);
                        ApplyImportedHousePalette(sceneRoot, index + 3);
                        sceneRoot.name = "PW_Quaternius_DowntownBuilding_Mesh";
                        landmark.transform.position = position;
                        landmark.transform.rotation = Quaternion.Euler(0f, index == 0 ? 90f : 0f, 0f);

                        // One simple collider for the whole imported landmark. The
                        // detailed source building has no per-trim colliders, so enemy
                        // navigation and player movement get a bounded, predictable shape.
                        BoxCollider collider = landmark.AddComponent<BoxCollider>();
                        collider.center = new Vector3(0f, 5.2f, 0f);
                        collider.size = new Vector3(7.7f, 10.4f, 9.0f);
                        StartupCheckpoint.Set("StageOneLandmarkBuilding_" + (index + 1) + "_Ready");
                    },
                    reason =>
                    {
                        Debug.LogWarning("PERSIA_STAGE1_ASSETS: Downtown landmark not loaded; existing city houses remain unchanged. " + reason);
                        Destroy(landmark);
                    });
            }
        }

        private void SpawnResidentialHouses()
        {
            // Three free block centers between the original procedural buildings.
            // These do not overlap an existing door, rescue interior, loot point,
            // or street lane; each new model receives a simple navigation collider.
            Vector3[] positions =
            {
                new Vector3(-31f, 0f, -79f),
                new Vector3(-7f, 0f, -55f),
                new Vector3(-55f, 0f, 89f)
            };
            string[] assets = { "KenneyHouseA", "KenneyHouseB", "KenneyHouseC" };
            float[] heights = { 4.2f, 5.2f, 4.5f };

            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 position = positions[i];
                position.y = bootstrap.GetStageOneVisualGroundHeight(position.x, position.z);

                // Replace the small closed KenneyHouseA placeholder with a larger,
                // genuinely enterable villa built from wall sections and an open door.
                // Its interior and matching doorway colliders are supplied by bootstrap.
                if (i == 0)
                {
                    bootstrap.CreateStageOneEnterableHouse(position, i);
                    continue;
                }

                GameObject house = new GameObject("PW_KenneyResidentialHouse_" + (i + 1));
                house.transform.SetParent(worldRoot, false);
                house.transform.position = Vector3.zero;

                int index = i;
                runtime.RequestModel(assets[i], house.transform,
                    (sceneRoot, animation) =>
                    {
                        FitSceneToHeight(sceneRoot, heights[index] + 0.65f);
                        ApplyImportedHousePalette(sceneRoot, index);
                        sceneRoot.name = "PW_KenneyResidentialHouseMesh_" + (index + 1);
                        house.transform.position = position;
                        house.transform.rotation = Quaternion.Euler(0f, index * 90f, 0f);

                        Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
                        if (renderers == null || renderers.Length == 0)
                        {
                            Debug.LogWarning("PERSIA_STAGE1_ASSETS: house renderer missing for " + assets[index]);
                            Destroy(house);
                            return;
                        }

                        Bounds bounds = renderers[0].bounds;
                        for (int r = 1; r < renderers.Length; r++)
                            if (renderers[r] != null)
                                bounds.Encapsulate(renderers[r].bounds);

                        BoxCollider collider = house.AddComponent<BoxCollider>();
                        collider.center = house.transform.InverseTransformPoint(bounds.center);
                        collider.size = bounds.size;
                        StartupCheckpoint.Set("StageOneResidentialHouse_" + (index + 1) + "_Ready");
                    },
                    reason =>
                    {
                        Debug.LogWarning("PERSIA_STAGE1_ASSETS: Kenney house kept out of the scene because import failed. " + reason);
                        Destroy(house);
                    });
            }
        }

        private static void ApplyImportedHousePalette(GameObject sceneRoot, int variant)
        {
            if (sceneRoot == null)
                return;

            Color[] facades =
            {
                new Color(0.78f, 0.28f, 0.19f, 1f), // Persian terracotta
                new Color(0.10f, 0.48f, 0.53f, 1f), // turquoise
                new Color(0.78f, 0.54f, 0.27f, 1f), // ochre sandstone
                new Color(0.25f, 0.39f, 0.63f, 1f), // lapis blue
                new Color(0.58f, 0.27f, 0.20f, 1f)  // brick red
            };
            Color facade = facades[Mathf.Abs(variant) % facades.Length];
            Color upper = Color.Lerp(facade, new Color(0.93f, 0.79f, 0.60f, 1f), 0.34f);
            Color roof = new Color(0.30f, 0.095f, 0.075f, 1f);
            Color tile = new Color(0.025f, 0.43f, 0.47f, 1f);
            Color glass = new Color(0.012f, 0.055f, 0.085f, 1f);
            Color wood = new Color(0.19f, 0.085f, 0.045f, 1f);
            Color gold = new Color(0.72f, 0.48f, 0.17f, 1f);

            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = new Bounds();
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null)
                    continue;

                if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                else bounds.Encapsulate(renderer.bounds);

                string nodeName = GetHouseNodePath(renderer.transform, sceneRoot.transform);
                Material[] materials = renderer.materials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null)
                        continue;

                    string materialName = material.name.ToLowerInvariant();
                    Color target = facade;
                    if (nodeName.Contains("window") || nodeName.Contains("glass") ||
                        materialName.Contains("window") || materialName.Contains("glass"))
                        target = glass;
                    else if (nodeName.Contains("door") || materialName.Contains("door"))
                        target = wood;
                    else if (nodeName.Contains("roof") || nodeName.Contains("tile") ||
                        materialName.Contains("roof") || materialName.Contains("tile"))
                        target = roof;
                    else if (nodeName.Contains("trim") || nodeName.Contains("frame") ||
                        nodeName.Contains("pillar") || materialName.Contains("trim"))
                        target = tile;
                    else if (nodeName.Contains("upper") || nodeName.Contains("top") ||
                        materialName.Contains("upper"))
                        target = upper;

                    // Assign on an instantiated material, not only a PropertyBlock.
                    // Several imported glTF materials use BaseColorFactor or a baked
                    // cream tint that ignored the old renderer-only colour override.
                    if (material.HasProperty("_BaseColor"))
                        material.SetColor("_BaseColor", target);
                    if (material.HasProperty("_Color"))
                        material.SetColor("_Color", target);
                    if (material.HasProperty("_BaseColorFactor"))
                        material.SetColor("_BaseColorFactor", target);
                    if (material.HasProperty("_Metallic"))
                        material.SetFloat("_Metallic", target == glass ? 0.24f : 0.04f);
                    if (material.HasProperty("_Glossiness"))
                        material.SetFloat("_Glossiness", target == glass ? 0.86f : 0.30f);
                    if (material.HasProperty("_Smoothness") && target == glass)
                        material.SetFloat("_Smoothness", 0.86f);
                    if (material.HasProperty("_Roughness"))
                        material.SetFloat("_Roughness", target == glass ? 0.18f : 0.72f);
                }
                renderer.materials = materials;
            }

            // The original city landmark GLBs are deliberately simple meshes. Add a
            // small, low-cost architectural detail pass so each house has a readable
            // Persian facade even when its source contains one single cream material.
            if (hasBounds)
                AddImportedPersianFacadeDetails(sceneRoot, bounds, facade, tile, glass, wood, gold, roof);

            StartupCheckpoint.Set("StageOneImportedHousePaletteReady_" + variant);
        }

        private static string GetHouseNodePath(Transform transform, Transform root)
        {
            string path = string.Empty;
            Transform current = transform;
            while (current != null)
            {
                path = current.name.ToLowerInvariant() + "/" + path;
                if (current == root) break;
                current = current.parent;
            }
            return path;
        }

        private static Material HouseDetailMaterial(string name, Color color, float metallic, float smoothness)
        {
            Material material = RuntimeMaterialFactory.Create(name, color);
            if (material == null) return null;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static void AddImportedHouseDetail(GameObject root, string name, Vector3 worldPosition,
            Vector3 localSize, Material material)
        {
            if (root == null || material == null) return;
            GameObject detail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            detail.name = name;
            detail.transform.SetParent(root.transform, true);
            detail.transform.position = worldPosition;
            detail.transform.rotation = root.transform.rotation;
            Vector3 lossy = root.transform.lossyScale;
            detail.transform.localScale = new Vector3(
                localSize.x / Mathf.Max(0.001f, Mathf.Abs(lossy.x)),
                localSize.y / Mathf.Max(0.001f, Mathf.Abs(lossy.y)),
                localSize.z / Mathf.Max(0.001f, Mathf.Abs(lossy.z)));
            Collider collider = detail.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
            Renderer renderer = detail.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
        }

        private static void AddImportedPersianFacadeDetails(GameObject sceneRoot, Bounds bounds,
            Color facade, Color tile, Color glass, Color wood, Color gold, Color roof)
        {
            Vector3 right = sceneRoot.transform.right.normalized;
            Vector3 forward = sceneRoot.transform.forward.normalized;
            Vector3 up = Vector3.up;
            float halfWidth = Mathf.Abs(right.x) * bounds.extents.x + Mathf.Abs(right.z) * bounds.extents.z;
            float halfDepth = Mathf.Abs(forward.x) * bounds.extents.x + Mathf.Abs(forward.z) * bounds.extents.z;
            float height = Mathf.Max(2f, bounds.size.y);
            float width = Mathf.Max(3f, halfWidth * 2f);
            Vector3 front = bounds.center - forward * (halfDepth + 0.035f);
            float sideOffset = halfWidth * 0.42f;
            float windowY = bounds.min.y + height * 0.56f;
            float windowWidth = Mathf.Clamp(width * 0.18f, 0.58f, 1.22f);
            float windowHeight = Mathf.Clamp(height * 0.17f, 0.72f, 1.18f);
            float frameDepth = Mathf.Clamp(height * 0.018f, 0.05f, 0.12f);

            Material tileMat = HouseDetailMaterial("PW_House_TurquoiseTileDetail", tile, 0.16f, 0.48f);
            Material glassMat = HouseDetailMaterial("PW_House_DarkWindowGlass", glass, 0.24f, 0.88f);
            Material woodMat = HouseDetailMaterial("PW_House_DarkWalnutDoor", wood, 0.03f, 0.28f);
            Material goldMat = HouseDetailMaterial("PW_House_BrassTrim", gold, 0.78f, 0.70f);
            Material roofMat = HouseDetailMaterial("PW_House_RoofTrim", roof, 0.02f, 0.32f);

            // Turquoise ceramic friezes and dark plinth break the facade into layers.
            AddImportedHouseDetail(sceneRoot, "PW_House_BaseStoneBand",
                new Vector3(bounds.center.x, bounds.min.y + height * 0.09f, bounds.center.z) - forward * halfDepth,
                new Vector3(width * 0.98f, height * 0.055f, frameDepth * 1.6f), roofMat);
            AddImportedHouseDetail(sceneRoot, "PW_House_TurquoiseFrieze",
                front + up * (height * 0.77f),
                new Vector3(width * 0.97f, Mathf.Clamp(height * 0.045f, 0.16f, 0.30f), frameDepth),
                tileMat);
            AddImportedHouseDetail(sceneRoot, "PW_House_GoldCornice",
                front + up * (height * 0.82f),
                new Vector3(width * 1.02f, Mathf.Clamp(height * 0.025f, 0.08f, 0.16f), frameDepth * 1.4f),
                goldMat);
            AddImportedHouseDetail(sceneRoot, "PW_House_RoofEdge",
                front + up * (height * 0.96f),
                new Vector3(width * 1.02f, Mathf.Clamp(height * 0.045f, 0.16f, 0.28f), frameDepth * 1.4f),
                roofMat);

            // Four deep-set looking windows with teal frames, blue-black glazing,
            // and bronze mullions. Their geometry is visual-only and adds no colliders.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 center = front + right * (sideOffset * side) + up * windowY;
                Vector3 frameSize = new Vector3(windowWidth, windowHeight, frameDepth * 1.5f);
                AddImportedHouseDetail(sceneRoot, "PW_House_WindowFrame_" + side,
                    center, frameSize, tileMat);
                AddImportedHouseDetail(sceneRoot, "PW_House_WindowGlass_" + side,
                    center + forward * (frameDepth * 0.55f),
                    new Vector3(windowWidth * 0.78f, windowHeight * 0.76f, frameDepth * 0.48f),
                    glassMat);
                AddImportedHouseDetail(sceneRoot, "PW_House_WindowMullion_" + side,
                    center + forward * (frameDepth * 0.88f),
                    new Vector3(0.055f, windowHeight * 0.76f, frameDepth * 0.18f),
                    goldMat);
            }

            float doorWidth = Mathf.Clamp(width * 0.17f, 0.72f, 1.32f);
            float doorHeight = Mathf.Clamp(height * 0.40f, 1.65f, 2.85f);
            Vector3 doorCenter = front + up * (bounds.min.y - bounds.center.y + doorHeight * 0.50f);
            AddImportedHouseDetail(sceneRoot, "PW_House_ArchedDoorFrame",
                doorCenter, new Vector3(doorWidth * 1.24f, doorHeight * 1.10f, frameDepth * 1.8f), tileMat);
            AddImportedHouseDetail(sceneRoot, "PW_House_WalnutDoor",
                doorCenter + forward * (frameDepth * 0.62f),
                new Vector3(doorWidth * 0.92f, doorHeight * 0.92f, frameDepth * 0.7f), woodMat);
            AddImportedHouseDetail(sceneRoot, "PW_House_DoorHandle",
                doorCenter + right * (doorWidth * 0.29f) + forward * (frameDepth * 1.20f),
                new Vector3(0.045f, 0.20f, 0.045f), goldMat);

            // The previous pass decorated only the front elevation. Complete the
            // architecture on the rear and both side elevations as well, so the
            // building remains detailed when the player or camera walks around it.
            AddImportedHouseDetail(sceneRoot, "PW_House_Back_TurquoiseBand",
                bounds.center + forward * (halfDepth + frameDepth * 0.45f) + up * (height * 0.77f),
                new Vector3(width * 0.94f, Mathf.Clamp(height * 0.045f, 0.16f, 0.30f), frameDepth),
                tileMat);
            AddImportedHouseDetail(sceneRoot, "PW_House_Back_GoldCornice",
                bounds.center + forward * (halfDepth + frameDepth * 0.55f) + up * (height * 0.82f),
                new Vector3(width * 0.98f, Mathf.Clamp(height * 0.025f, 0.08f, 0.16f), frameDepth),
                goldMat);

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 sideNormal = right * side;
                Vector3 sideCenter = bounds.center + sideNormal * (halfWidth + frameDepth * 0.55f);
                Quaternion sideRotation = Quaternion.LookRotation(sideNormal, up);
                float sideLength = Mathf.Max(2f, halfDepth * 2f);
                AddImportedHouseDetailRotated(sceneRoot, "PW_House_Side_TurquoiseBand_" + side,
                    sideCenter + up * (height * 0.77f),
                    new Vector3(sideLength * 0.94f, Mathf.Clamp(height * 0.045f, 0.16f, 0.30f), frameDepth),
                    tileMat, sideRotation);
                AddImportedHouseDetailRotated(sceneRoot, "PW_House_Side_GoldCornice_" + side,
                    sideCenter + up * (height * 0.82f),
                    new Vector3(sideLength * 0.98f, Mathf.Clamp(height * 0.025f, 0.08f, 0.16f), frameDepth),
                    goldMat, sideRotation);

                for (int window = -1; window <= 1; window += 2)
                {
                    Vector3 windowCenter = sideCenter + forward * (halfDepth * 0.43f * window) +
                        up * (bounds.min.y - bounds.center.y + windowY);
                    AddImportedHouseDetailRotated(sceneRoot, "PW_House_Side_WindowFrame_" + side + "_" + window,
                        windowCenter, new Vector3(windowWidth, windowHeight, frameDepth * 1.5f),
                        tileMat, sideRotation);
                    AddImportedHouseDetailRotated(sceneRoot, "PW_House_Side_WindowGlass_" + side + "_" + window,
                        windowCenter + sideNormal * (frameDepth * 0.55f),
                        new Vector3(windowWidth * 0.78f, windowHeight * 0.76f, frameDepth * 0.48f),
                        glassMat, sideRotation);
                    AddImportedHouseDetailRotated(sceneRoot, "PW_House_Side_WindowMullion_" + side + "_" + window,
                        windowCenter + sideNormal * (frameDepth * 0.88f),
                        new Vector3(0.055f, windowHeight * 0.76f, frameDepth * 0.18f),
                        goldMat, sideRotation);
                }
            }
        }

        private static void AddImportedHouseDetailRotated(GameObject root, string name,
            Vector3 worldPosition, Vector3 localSize, Material material, Quaternion worldRotation)
        {
            if (root == null || material == null) return;
            GameObject detail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            detail.name = name;
            detail.transform.SetParent(root.transform, true);
            detail.transform.position = worldPosition;
            detail.transform.rotation = worldRotation;
            Vector3 lossy = root.transform.lossyScale;
            detail.transform.localScale = new Vector3(
                localSize.x / Mathf.Max(0.001f, Mathf.Abs(lossy.x)),
                localSize.y / Mathf.Max(0.001f, Mathf.Abs(lossy.y)),
                localSize.z / Mathf.Max(0.001f, Mathf.Abs(lossy.z)));
            Collider collider = detail.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
            Renderer renderer = detail.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
        }

        private static void FitSceneToHeight(GameObject sceneRoot, float targetHeight)
        {
            if (sceneRoot == null || sceneRoot.transform.parent == null)
                return;

            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
                return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                if (renderers[i] != null)
                    bounds.Encapsulate(renderers[i].bounds);

            if (bounds.size.y <= 0.001f)
                return;

            Transform parent = sceneRoot.transform.parent;
            Vector3 centerInParent = parent.InverseTransformPoint(bounds.center);
            Vector3 minInParent = parent.InverseTransformPoint(
                new Vector3(bounds.min.x, bounds.min.y, bounds.min.z));
            float scale = targetHeight / bounds.size.y;

            sceneRoot.transform.localScale = Vector3.one * scale;
            sceneRoot.transform.localPosition += new Vector3(
                -centerInParent.x * scale,
                -minInParent.y * scale,
                -centerInParent.z * scale);
        }
    }
}