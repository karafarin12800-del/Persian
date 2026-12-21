using System.Collections;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Stage 1 visual-only environment asset pass. It preserves the authored house
    /// footprints/doors and all tree collision/occlusion colliders while upgrading
    /// only the visible tree meshes and filling two unused city blocks with landmark
    /// buildings.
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

                runtime.RequestModel("OakTree", anchor.transform,
                    (sceneRoot, animation) =>
                    {
                        FitSceneToHeight(sceneRoot, 5.65f);
                        sceneRoot.name = "PW_Kenney_OakTree_Mesh";
                        anchor.transform.position = ground;
                        anchor.transform.rotation = Quaternion.Euler(0f, (index * 47f) % 360f, 0f);
                        StartupCheckpoint.Set("StageOneOakTree_" + (index + 1) + "_Ready");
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

            Debug.Log("PERSIA_STAGE1_ASSETS: requested " + treeCount + " low-poly oak tree models.");
        }

        private void SpawnLandmarkBuildings()
        {
            // These are intentionally empty block centers in the original 30-house
            // layout. Existing houses, doors, rescue room, loot positions and their
            // collision footprints are not moved or replaced.
            Vector3[] landmarks =
            {
                new Vector3(-31f, 0f, -79f),
                new Vector3(-7f, 0f, -55f)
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