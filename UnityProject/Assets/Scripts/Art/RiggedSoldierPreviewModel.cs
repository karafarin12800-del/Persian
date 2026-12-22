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

        private GltfImport importer;
        private Animation legacyAnimation;
        private Coroutine loadRoutine;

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
                while (!loadTask.IsCompleted) yield return null;
                if (loadTask.IsFaulted || loadTask.IsCanceled || !loadTask.Result)
                {
                    string reason = loadTask.Exception != null
                        ? loadTask.Exception.GetBaseException().Message : "GLB import failed.";
                    Fail(fileName + ": " + reason);
                    yield break;
                }

                GameObject sceneRoot = new GameObject("PW_Operator_" + Path.GetFileNameWithoutExtension(fileName));
                sceneRoot.transform.SetParent(parent, false);
                sceneRoot.transform.localPosition = Vector3.zero;
                sceneRoot.transform.localRotation = Quaternion.identity;
                sceneRoot.transform.localScale = Vector3.one;

                Task<bool> instantiateTask = importer.InstantiateMainSceneAsync(sceneRoot.transform);
                while (!instantiateTask.IsCompleted) yield return null;
                if (instantiateTask.IsFaulted || instantiateTask.IsCanceled || !instantiateTask.Result)
                {
                    string reason = instantiateTask.Exception != null
                        ? instantiateTask.Exception.GetBaseException().Message : "GLB scene instantiation failed.";
                    Fail(fileName + ": " + reason);
                    yield break;
                }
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
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderers[i].receiveShadows = true;
            }

            IsReady = true;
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
