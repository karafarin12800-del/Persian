using UnityEngine;
using UnityEngine.Rendering;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Applies a low-cost lighting profile to the existing battlefield.
    /// It deliberately adds no renderers, materials, or per-frame work.
    /// </summary>
    public static class EnvironmentLightingProfile
    {
        private const string SunObjectName = "PersiaWarEnvironmentSun";
        private const string FillObjectName = "PersiaWarEnvironmentFill";
        private const string RimObjectName = "PersiaWarEnvironmentRim";

        public static void Apply(Transform owner, bool warmVillage)
        {
            if (owner == null)
                return;

            Transform sunTransform = owner.Find(SunObjectName);
            if (sunTransform == null)
            {
                GameObject sunObject = new GameObject(SunObjectName);
                sunTransform = sunObject.transform;
                sunTransform.SetParent(owner, false);
            }

            Light sun = sunTransform.GetComponent<Light>();
            if (sun == null)
                sun = sunTransform.gameObject.AddComponent<Light>();

            sun.type = LightType.Directional;
            sunTransform.rotation = Quaternion.Euler(48f, -32f, 0f);
            sun.color = warmVillage
                ? new Color(1f, 0.84f, 0.68f)
                : new Color(1f, 0.88f, 0.72f);
            // Stage 1 uses a slightly warmer, lower-exposure key light so pale
            // facades and character armor retain their authored colour contrast.
            sun.intensity = warmVillage ? 1.28f : 1.18f;
            sun.shadows = QualitySettings.shadows == ShadowQuality.All
                ? LightShadows.Soft
                : (QualitySettings.shadows == ShadowQuality.HardOnly ? LightShadows.Hard : LightShadows.None);
            sun.shadowStrength = QualitySettings.shadows == ShadowQuality.All ? 0.86f : 0.72f;
            sun.renderMode = LightRenderMode.ForcePixel;

            // Keep one shadow-casting key light; the two additional lights are
            // shadowless fill/rim sources and are restored immediately below.
            Light[] sceneLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < sceneLights.Length; i++)
            {
                Light other = sceneLights[i];
                if (other != null && other != sun && other.type == LightType.Directional)
                    other.enabled = false;
            }
            RenderSettings.sun = sun;
            AddFillLights(owner, warmVillage);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = warmVillage
                ? new Color(0.60f, 0.67f, 0.78f)
                : new Color(0.53f, 0.63f, 0.78f);
            RenderSettings.ambientEquatorColor = warmVillage
                ? new Color(0.57f, 0.49f, 0.40f)
                : new Color(0.48f, 0.51f, 0.47f);
            RenderSettings.ambientGroundColor = warmVillage
                ? new Color(0.30f, 0.26f, 0.22f)
                : new Color(0.21f, 0.23f, 0.19f);
            RenderSettings.ambientIntensity = warmVillage ? 1.22f : 0.98f;
            RenderSettings.reflectionIntensity = warmVillage ? 0.72f : 0.64f;
        }
        public static void AddFillLights(Transform owner, bool warmVillage)
        {
            Light fill = EnsureDirectional(owner, FillObjectName);
            fill.transform.rotation = Quaternion.Euler(22f, 138f, 0f);
            fill.color = warmVillage ? new Color(0.55f, 0.72f, 1f) : new Color(0.44f, 0.62f, 0.88f);
            fill.intensity = warmVillage ? 0.68f : 0.36f;
            fill.shadows = LightShadows.None;
            fill.renderMode = LightRenderMode.ForcePixel;
            fill.enabled = true;

            Light rim = EnsureDirectional(owner, RimObjectName);
            rim.transform.rotation = Quaternion.Euler(16f, 32f, 0f);
            rim.color = warmVillage ? new Color(1f, 0.72f, 0.48f) : new Color(1f, 0.64f, 0.42f);
            rim.intensity = warmVillage ? 0.42f : 0.25f;
            rim.shadows = LightShadows.None;
            rim.renderMode = LightRenderMode.ForcePixel;
            rim.enabled = true;
        }

        private static Light EnsureDirectional(Transform owner, string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null)
            {
                go = new GameObject(objectName);
                if (owner != null)
                    go.transform.SetParent(owner, false);
            }

            Light light = go.GetComponent<Light>();
            if (light == null)
                light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = ~0;
            return light;
        }
    }
}
