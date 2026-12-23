using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using GLTFast;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Shared local GLB loader for Stage 1. Models are bundled in StreamingAssets;
    /// the larger landmark building is reconstructed from Resources text chunks.
    /// No model is downloaded from the network while the game is running.
    /// </summary>
    public sealed class StageOneGltfRuntime : MonoBehaviour
    {
        public const string CityBuildingAsset = "CityBuildingSmall";
        private static StageOneGltfRuntime instance;

        private sealed class ModelRequest
        {
            public Transform Parent;
            public Action<GameObject, Animation> Ready;
            public Action<string> Failed;
        }

        private readonly Dictionary<string, GltfImport> imports = new Dictionary<string, GltfImport>();
        private readonly Dictionary<string, List<ModelRequest>> pending = new Dictionary<string, List<ModelRequest>>();
        private readonly HashSet<string> loading = new HashSet<string>();

        public static StageOneGltfRuntime Ensure(Transform parent)
        {
            if (instance != null)
                return instance;

            GameObject host = new GameObject("PW_StageOneGltfRuntime");
            if (parent != null)
                host.transform.SetParent(parent, false);
            instance = host.AddComponent<StageOneGltfRuntime>();
            return instance;
        }

        public void RequestModel(
            string assetKey,
            Transform parent,
            Action<GameObject, Animation> onReady,
            Action<string> onFailed = null)
        {
            if (string.IsNullOrEmpty(assetKey) || parent == null)
            {
                onFailed?.Invoke("Model key or parent transform is missing.");
                return;
            }

            var request = new ModelRequest
            {
                Parent = parent,
                Ready = onReady,
                Failed = onFailed
            };

            if (imports.TryGetValue(assetKey, out GltfImport cached) && cached != null)
            {
                StartCoroutine(InstantiateModel(assetKey, cached, request));
                return;
            }

            if (!pending.TryGetValue(assetKey, out List<ModelRequest> requests))
            {
                requests = new List<ModelRequest>();
                pending.Add(assetKey, requests);
            }
            requests.Add(request);

            if (loading.Add(assetKey))
                StartCoroutine(LoadModel(assetKey));
        }

        private IEnumerator LoadModel(string assetKey)
        {
            byte[] data = null;
            string error = null;

            if (assetKey == CityBuildingAsset)
            {
                try
                {
                    TextAsset[] chunks = Resources.LoadAll<TextAsset>("StageOneAssets/CityBuildingChunks");
                    if (chunks == null || chunks.Length == 0)
                    {
                        error = "Downtown building chunks were not included in Resources.";
                    }
                    else
                    {
                        Array.Sort(chunks, (a, b) => string.CompareOrdinal(a.name, b.name));
                        StringBuilder encoded = new StringBuilder();
                        for (int i = 0; i < chunks.Length; i++)
                        {
                            if (chunks[i] == null || string.IsNullOrEmpty(chunks[i].text))
                            {
                                error = "A Downtown building data chunk is empty.";
                                break;
                            }
                            encoded.Append(chunks[i].text.Trim());
                        }

                        if (string.IsNullOrEmpty(error))
                        {
                            data = Convert.FromBase64String(encoded.ToString());
                            encoded.Clear();
                            for (int i = 0; i < chunks.Length; i++)
                                if (chunks[i] != null)
                                    Resources.UnloadAsset(chunks[i]);
                        }
                    }
                }
                catch (Exception exception)
                {
                    error = "Could not reconstruct Downtown building GLB: " + exception.Message;
                }
            }
            else
            {
                string uri = Application.streamingAssetsPath + "/PersianWarStageOne/" + assetKey + ".glb";
                using (UnityWebRequest request = UnityWebRequest.Get(uri))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                        error = "Could not read " + assetKey + " from StreamingAssets: " + request.error;
                    else
                        data = request.downloadHandler.data;
                }
            }

            if (!string.IsNullOrEmpty(error) || data == null || data.Length < 16)
            {
                CompleteFailure(assetKey, string.IsNullOrEmpty(error) ? "GLB data is empty or invalid." : error);
                yield break;
            }

            GltfImport gltf = new GltfImport();
            var settings = new ImportSettings
            {
                AnimationMethod = AnimationMethod.Legacy,
                GenerateMipMaps = true,
                AnisotropicFilterLevel = 4
            };

            Task<bool> loadTask;
            try
            {
                loadTask = gltf.Load(data, null, settings);
            }
            catch (Exception exception)
            {
                gltf.Dispose();
                CompleteFailure(assetKey, "glTFast threw while loading " + assetKey + ": " + exception.Message);
                yield break;
            }

            while (!loadTask.IsCompleted)
                yield return null;

            if (loadTask.IsFaulted || loadTask.IsCanceled || !loadTask.Result)
            {
                string reason = loadTask.Exception != null
                    ? loadTask.Exception.GetBaseException().Message
                    : "glTFast rejected the bundled GLB.";
                gltf.Dispose();
                CompleteFailure(assetKey, "Could not import " + assetKey + ": " + reason);
                yield break;
            }

            imports[assetKey] = gltf;
            loading.Remove(assetKey);
            if (!pending.TryGetValue(assetKey, out List<ModelRequest> requests))
                yield break;

            pending.Remove(assetKey);
            // Instantiate sequentially from the shared importer so multiple trees or
            // enemies do not compete for mesh/material creation on the same frame.
            for (int i = 0; i < requests.Count; i++)
                yield return StartCoroutine(InstantiateModel(assetKey, gltf, requests[i]));
        }

        private IEnumerator InstantiateModel(string assetKey, GltfImport gltf, ModelRequest request)
        {
            if (request.Parent == null || gltf == null)
            {
                request.Failed?.Invoke("The GLB parent was destroyed before instantiation.");
                yield break;
            }

            GameObject sceneRoot = new GameObject("PW_GLTF_" + assetKey);
            sceneRoot.transform.SetParent(request.Parent, false);
            sceneRoot.transform.localPosition = Vector3.zero;
            sceneRoot.transform.localRotation = Quaternion.identity;
            sceneRoot.transform.localScale = Vector3.one;

            Task<bool> task;
            try
            {
                task = gltf.InstantiateMainSceneAsync(sceneRoot.transform);
            }
            catch (Exception exception)
            {
                Destroy(sceneRoot);
                request.Failed?.Invoke("Could not instantiate " + assetKey + ": " + exception.Message);
                yield break;
            }

            while (!task.IsCompleted)
                yield return null;

            if (task.IsFaulted || task.IsCanceled || !task.Result)
            {
                string reason = task.Exception != null
                    ? task.Exception.GetBaseException().Message
                    : "glTFast could not instantiate the model scene.";
                Destroy(sceneRoot);
                request.Failed?.Invoke("Could not instantiate " + assetKey + ": " + reason);
                yield break;
            }

            ApplyAndroidMaterials(sceneRoot);
            Animation animation = sceneRoot.GetComponentInChildren<Animation>(true);
            request.Ready?.Invoke(sceneRoot, animation);
        }

        private void CompleteFailure(string assetKey, string reason)
        {
            loading.Remove(assetKey);
            if (!pending.TryGetValue(assetKey, out List<ModelRequest> requests))
                return;

            pending.Remove(assetKey);
            Debug.LogWarning("PERSIA_STAGE1_ASSETS: " + reason);
            for (int i = 0; i < requests.Count; i++)
                requests[i].Failed?.Invoke(reason);
        }

        private static void ApplyAndroidMaterials(GameObject modelRoot)
        {
            Shader shader = Shader.Find("PersiaWar/MobileLit");
            if (shader == null || !shader.isSupported)
                shader = Resources.Load<Shader>("PersiaWarAndroidFlat");
            if (shader == null || !shader.isSupported)
                shader = RuntimeMaterialFactory.GetShader();

            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("PERSIA_STAGE1_ASSETS: no supported mobile shader; keeping the imported GLB materials.");
                return;
            }

            Renderer[] renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null)
                    continue;

                Material[] source = renderer.sharedMaterials;
                if (source == null || source.Length == 0)
                    continue;

                Material[] converted = new Material[source.Length];
                for (int m = 0; m < source.Length; m++)
                {
                    Material from = source[m];
                    Material to = new Material(shader)
                    {
                        name = from != null ? from.name + "_PWAndroid" : "PW_AndroidGLTFMaterial",
                        enableInstancing = true
                    };

                    if (from != null)
                    {
                        Texture texture = from.mainTexture;
                        if (texture == null && from.HasProperty("_BaseColorTexture"))
                            texture = from.GetTexture("_BaseColorTexture");
                        if (texture == null && from.HasProperty("_BaseMap"))
                            texture = from.GetTexture("_BaseMap");
                        if (texture == null && from.HasProperty("_MainTex"))
                            texture = from.GetTexture("_MainTex");

                        if (texture != null && to.HasProperty("_MainTex"))
                            to.SetTexture("_MainTex", texture);

                        // glTF PBR stores its authored colour in baseColorFactor.
                        // Some import shaders also expose a default white _Color; reading
                        // that first erased the actual palette and made imported enemies,
                        // trees and buildings appear chalk-white on Android.
                        Color tint = Color.white;
                        if (from.HasProperty("_BaseColorFactor"))
                            tint = from.GetColor("_BaseColorFactor");
                        else if (from.HasProperty("_BaseColor"))
                            tint = from.GetColor("_BaseColor");
                        else if (from.HasProperty("_Color"))
                            tint = from.GetColor("_Color");

                        if (to.HasProperty("_Color"))
                            to.SetColor("_Color", tint);

                        // Preserve the GLB metal/roughness response in the bundled mobile
                        // shader instead of flattening every surface to the same diffuse look.
                        float metallic = from.HasProperty("_Metallic")
                            ? Mathf.Clamp01(from.GetFloat("_Metallic")) : 0f;
                        float smoothness = 0.28f;
                        if (from.HasProperty("_Glossiness"))
                            smoothness = Mathf.Clamp01(from.GetFloat("_Glossiness"));
                        else if (from.HasProperty("_Roughness"))
                            smoothness = 1f - Mathf.Clamp01(from.GetFloat("_Roughness"));
                        if (to.HasProperty("_Metallic"))
                            to.SetFloat("_Metallic", metallic);
                        if (to.HasProperty("_Glossiness"))
                            to.SetFloat("_Glossiness", smoothness);

                        if (to.HasProperty("_EmissionColor") && from.HasProperty("_EmissionColor"))
                            to.SetColor("_EmissionColor", from.GetColor("_EmissionColor"));
                    }

                    converted[m] = to;
                }

                renderer.sharedMaterials = converted;
                renderer.shadowCastingMode = Application.isMobilePlatform
                    ? UnityEngine.Rendering.ShadowCastingMode.Off
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = !Application.isMobilePlatform;
            }
        }

        private void OnDestroy()
        {
            foreach (KeyValuePair<string, GltfImport> item in imports)
                if (item.Value != null)
                    item.Value.Dispose();

            imports.Clear();
            if (instance == this)
                instance = null;
        }
    }
}