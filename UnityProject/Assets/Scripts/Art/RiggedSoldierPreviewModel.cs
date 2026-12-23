using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using GLTFast;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Loads a bundled, rigged soldier GLB for the operator carousel.
    /// The files live in StreamingAssets so Android reads them from the APK;
    /// no remote download or paid service is required at runtime.
    /// </summary>
    public sealed class RiggedSoldierPreviewModel : MonoBehaviour
    {
        public bool IsReady { get; private set; }
        public bool Failed { get; private set; }

        private const int PreviewLayer = 0;
        private const float PreviewTaskTimeoutSeconds = 30f;
        private GltfImport importer;
        private Animation legacyAnimation;
        private Coroutine loadRoutine;
        private GameObject importedSceneRoot;

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null) return;
            root.layer = layer;
            for (int i = 0; i < root.transform.childCount; i++)
                SetLayerRecursive(root.transform.GetChild(i).gameObject, layer);
        }

        private static void NormalizeModelHeight(GameObject root, float targetHeight)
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

        public void BeginLoad(Transform parent, string fileName)
        {
            if (loadRoutine != null || IsReady || Failed || parent == null ||
                string.IsNullOrEmpty(fileName))
                return;
            loadRoutine = StartCoroutine(LoadModel(parent, fileName));
        }

        private IEnumerator LoadModel(Transform parent, string fileName)
        {
            string url = Path.Combine(Application.streamingAssetsPath, "PersianCharacters/" + fileName);
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = 45;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success ||
                    request.downloadHandler == null || request.downloadHandler.data == null ||
                    request.downloadHandler.data.Length < 20)
                {
                    Fail("Could not read bundled soldier model " + fileName + ": " + request.error);
                    yield break;
                }

                importer = new GltfImport();
                var settings = new ImportSettings
                {
                    AnimationMethod = AnimationMethod.Legacy,
                    GenerateMipMaps = true,
                    AnisotropicFilterLevel = 4
                };
                Task<bool> loadTask = importer.Load(request.downloadHandler.data, null, settings);
                float loadStartedAt = Time.realtimeSinceStartup;
                while (!loadTask.IsCompleted && Time.realtimeSinceStartup - loadStartedAt < PreviewTaskTimeoutSeconds) yield return null;
                if (!loadTask.IsCompleted)
                {
                    Fail("GLB import timed out after " + PreviewTaskTimeoutSeconds + " seconds.");
                    yield break;
                }
                if (loadTask.IsFaulted || loadTask.IsCanceled || !loadTask.Result)
                {
                    string reason = loadTask.Exception != null
                        ? loadTask.Exception.GetBaseException().Message : "GLB import failed.";
                    Fail(fileName + ": " + reason);
                    yield break;
                }

                GameObject sceneRoot = new GameObject("PW_Operator_" + Path.GetFileNameWithoutExtension(fileName));
                importedSceneRoot = sceneRoot;
                sceneRoot.transform.SetParent(parent, false);
                sceneRoot.transform.localPosition = Vector3.zero;
                sceneRoot.transform.localRotation = Quaternion.identity;
                sceneRoot.transform.localScale = Vector3.one;

                Task<bool> instantiateTask = importer.InstantiateMainSceneAsync(sceneRoot.transform);
                float instantiateStartedAt = Time.realtimeSinceStartup;
                while (!instantiateTask.IsCompleted && Time.realtimeSinceStartup - instantiateStartedAt < PreviewTaskTimeoutSeconds) yield return null;
                if (!instantiateTask.IsCompleted)
                {
                    Fail("GLB scene instantiation timed out after " + PreviewTaskTimeoutSeconds + " seconds.");
                    yield break;
                }
                if (instantiateTask.IsFaulted || instantiateTask.IsCanceled || !instantiateTask.Result)
                {
                    string reason = instantiateTask.Exception != null
                        ? instantiateTask.Exception.GetBaseException().Message : "GLB scene instantiation failed.";
                    Fail(fileName + ": " + reason);
                    yield break;
                }

                // The free models use different authoring units. Normalize every
                // operator to a consistent ~1.72m height before the carousel frames it.
                NormalizeModelHeight(sceneRoot, 1.72f);
                SetLayerRecursive(sceneRoot, PreviewLayer);
            }

            legacyAnimation = GetComponentInChildren<Animation>(true);
            if (legacyAnimation != null)
            {
                legacyAnimation.playAutomatically = false;
                legacyAnimation.cullingType = AnimationCullingType.AlwaysAnimate;
                AnimationClip idle = FindClip("idle");
                if (idle == null) idle = FindClip("stand");
                if (idle != null)
                {
                    legacyAnimation.wrapMode = WrapMode.Loop;
                    legacyAnimation.Play(idle.name);
                }
            }

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            bool hasVisibleMesh = false;
            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    if (renderer == null) continue;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                    if (renderer.enabled && renderer.gameObject.activeInHierarchy &&
                        renderer.bounds.size.sqrMagnitude > 0.0001f)
                        hasVisibleMesh = true;
                }
            }
            if (!hasVisibleMesh)
            {
                Fail(fileName + ": imported scene contains no active visible mesh bounds; keep the 3D fallback active.");
                yield break;
            }

            IsReady = true;
            StartupCheckpoint.Set("MenuHero3DPreviewReady_" + fileName);
            loadRoutine = null;
        }

        private AnimationClip FindClip(string token)
        {
            if (legacyAnimation == null) return null;
            foreach (AnimationState state in legacyAnimation)
            {
                if (state != null && state.clip != null &&
                    state.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    state.wrapMode = WrapMode.Loop;
                    return state.clip;
                }
            }
            return null;
        }

        private void Fail(string reason)
        {
            Failed = true;
            loadRoutine = null;
            if (importedSceneRoot != null)
            {
                Destroy(importedSceneRoot);
                importedSceneRoot = null;
            }
            Debug.LogWarning("PersianWar operator preview: " + reason);
        }

        private void OnDestroy()
        {
            if (importer != null)
            {
                importer.Dispose();
                importer = null;
            }
        }
    }
}
