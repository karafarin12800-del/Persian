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

                GameObject house = new GameObject("PW_KenneyResidentialHouse_" + (i + 1));
                house.transform.SetParent(worldRoot, false);
                house.transform.position = Vector3.zero;

                int index = i;
                runtime.RequestModel(assets[i], house.transform,
                    (sceneRoot, animation) =>
                    {
                        FitSceneToHeight(sceneRoot, heights[index]);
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