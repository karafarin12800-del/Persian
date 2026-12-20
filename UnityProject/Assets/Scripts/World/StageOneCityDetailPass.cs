using System.Collections;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Stage-one architectural polish for the existing procedural city.
    /// Adds baked, collider-free facade trims to the existing buildings without
    /// changing their dimensions, collision, street layout, camera or gameplay.
    /// One combined vertex-coloured mesh per building keeps draw calls bounded.
    /// </summary>
    public sealed class StageOneCityDetailPass : MonoBehaviour
    {
        private static readonly Color32 Ivory = MeshKit.C(0.91f, 0.83f, 0.68f, MeshKit.Plastic);
        private static readonly Color32 Sandstone = MeshKit.C(0.62f, 0.49f, 0.35f, MeshKit.Matte);
        private static readonly Color32 DeepTeal = MeshKit.C(0.07f, 0.25f, 0.29f, MeshKit.Metal);
        private static readonly Color32 Turquoise = MeshKit.C(0.12f, 0.55f, 0.52f, MeshKit.Plastic);
        private static readonly Color32 Brass = MeshKit.C(0.72f, 0.49f, 0.19f, MeshKit.Metal);
        private static readonly Color32 DarkTrim = MeshKit.C(0.12f, 0.16f, 0.18f, MeshKit.Matte);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (GameObject.Find("StageOneCityDetailPass") != null) return;
            GameObject host = new GameObject("StageOneCityDetailPass");
            host.AddComponent<StageOneCityDetailPass>();
        }

        private IEnumerator Start()
        {
            // EnvironmentSpawner creates the base buildings in Start. Retry briefly
            // rather than depending on unspecified Start ordering between components.
            for (int attempt = 0; attempt < 8; attempt++)
            {
                yield return new WaitForSeconds(0.35f);
                int count = BuildAllBuildings();
                if (count > 0) yield break;
            }
        }

        private int BuildAllBuildings()
        {
            Transform[] all = FindObjectsByType<Transform>(FindObjectsSortMode.None);
            int built = 0;
            for (int i = 0; i < all.Length; i++)
            {
                Transform building = all[i];
                if (building == null || !building.name.StartsWith("Building_")) continue;
                if (building.Find("PW_ArchitecturalDetailMesh") != null) continue;
                Transform facade = building.Find("Facade");
                if (facade == null) continue;

                Vector3 size = facade.localScale;
                if (size.x < 5f || size.z < 5f || size.y < 5f) continue;
                BuildFacade(building, size.x, size.y, size.z, i);
                built++;
            }
            if (built > 0)
                Debug.Log("PERSIA_CITY_DETAIL: added baked facade trims, window surrounds, cornices and roofline accents to " + built + " existing buildings.");
            return built;
        }

        private static void BuildFacade(Transform building, float width, float height, float depth, int variation)
        {
            MeshKit mesh = new MeshKit();
            float front = -depth * 0.515f;
            float side = width * 0.515f;

            // Ground plinth and upper cornice create a deliberate architectural base.
            mesh.AddBox(new Vector3(0f, 0.72f, front), new Vector3(width * 0.94f, 0.28f, 0.16f), Sandstone);
            mesh.AddBox(new Vector3(0f, height - 0.58f, front), new Vector3(width * 1.015f, 0.30f, 0.18f), Ivory);
            mesh.AddBox(new Vector3(side, 0.72f, 0f), new Vector3(0.16f, 0.28f, depth * 0.94f), Sandstone);
            mesh.AddBox(new Vector3(side, height - 0.58f, 0f), new Vector3(0.18f, 0.30f, depth * 1.015f), Ivory);

            // Corner pilasters break the plain rectangular mass and frame each elevation.
            float pillarWidth = Mathf.Clamp(width * 0.035f, 0.32f, 0.62f);
            float pillarDepth = Mathf.Clamp(depth * 0.035f, 0.32f, 0.62f);
            float pillarHeight = Mathf.Max(2f, height - 1.25f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                mesh.AddBox(new Vector3(sign * width * 0.465f, height * 0.5f, front),
                    new Vector3(pillarWidth, pillarHeight, 0.20f), variation % 2 == 0 ? Ivory : Turquoise);
                mesh.AddBox(new Vector3(side, height * 0.5f, sign * depth * 0.465f),
                    new Vector3(0.20f, pillarHeight, pillarDepth), variation % 2 == 0 ? Ivory : Turquoise);
            }

            // Match the existing procedural window grid and add restrained stone surrounds.
            int rows = Mathf.Clamp(Mathf.RoundToInt(height / 3.2f), 3, 7);
            int columns = Mathf.Clamp(Mathf.RoundToInt(width / 3.2f), 3, 6);
            float windowW = Mathf.Min(1.25f, (width * 0.72f) / columns);
            float windowH = 1.15f;
            for (int row = 0; row < rows; row++)
            {
                float y = 1.6f + row * ((height - 3.0f) / Mathf.Max(1, rows - 1));
                for (int col = 0; col < columns; col++)
                {
                    float x = Mathf.Lerp(-width * 0.36f, width * 0.36f, columns == 1 ? 0.5f : col / (float)(columns - 1));
                    AddFrontWindowTrim(mesh, x, y, windowW, windowH, front - 0.055f, variation, row, col);
                }
            }

            int sideColumns = Mathf.Clamp(Mathf.RoundToInt(depth / 3.4f), 3, 5);
            for (int row = 0; row < rows; row++)
            {
                float y = 1.6f + row * ((height - 3.0f) / Mathf.Max(1, rows - 1));
                for (int col = 0; col < sideColumns; col++)
                {
                    float z = Mathf.Lerp(-depth * 0.32f, depth * 0.32f, sideColumns == 1 ? 0.5f : col / (float)(sideColumns - 1));
                    AddSideWindowTrim(mesh, z, y, Mathf.Min(1.15f, (depth * 0.62f) / sideColumns), windowH, side + 0.055f);
                }
            }

            // Roofline parapet, corner caps and a small service-screen detail.
            float parapetY = height + 0.78f;
            mesh.AddBox(new Vector3(0f, parapetY, -depth * 0.43f), new Vector3(width * 0.82f, 0.42f, 0.24f), DarkTrim);
            mesh.AddBox(new Vector3(width * 0.43f, parapetY, 0f), new Vector3(0.24f, 0.42f, depth * 0.82f), DarkTrim);
            mesh.AddBox(new Vector3(0f, height + 1.02f, -depth * 0.43f), new Vector3(width * 0.82f, 0.10f, 0.28f), Brass);
            mesh.AddBox(new Vector3(width * 0.43f, height + 1.02f, 0f), new Vector3(0.28f, 0.10f, depth * 0.82f), Brass);
            mesh.AddBox(new Vector3(width * 0.20f, height + 1.05f, depth * 0.12f),
                new Vector3(Mathf.Min(2.4f, width * 0.18f), 0.20f, Mathf.Min(1.6f, depth * 0.15f)), Turquoise);

            GameObject detail = new GameObject("PW_ArchitecturalDetailMesh");
            detail.transform.SetParent(building, false);
            MeshFilter filter = detail.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh.Build("PW_BakedFacadeDetail_" + building.name);
            MeshRenderer renderer = detail.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ModelLibrary.GetMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void AddFrontWindowTrim(MeshKit mesh, float x, float y, float w, float h,
            float z, int variation, int row, int column)
        {
            float frame = 0.105f;
            Color32 trim = (variation + row + column) % 4 == 0 ? Turquoise : Ivory;
            mesh.AddBox(new Vector3(x - w * 0.5f - frame * 0.5f, y, z), new Vector3(frame, h + 0.22f, 0.13f), trim);
            mesh.AddBox(new Vector3(x + w * 0.5f + frame * 0.5f, y, z), new Vector3(frame, h + 0.22f, 0.13f), trim);
            mesh.AddBox(new Vector3(x, y - h * 0.5f - frame * 0.5f, z), new Vector3(w + 0.22f, frame, 0.13f), trim);
            mesh.AddBox(new Vector3(x, y + h * 0.5f + frame * 0.5f, z), new Vector3(w + 0.22f, frame, 0.13f), trim);
            mesh.AddBox(new Vector3(x, y - h * 0.5f - 0.17f, z - 0.035f), new Vector3(w + 0.48f, 0.16f, 0.22f), Brass);
        }

        private static void AddSideWindowTrim(MeshKit mesh, float z, float y, float w, float h, float x)
        {
            const float frame = 0.09f;
            mesh.AddBox(new Vector3(x, y, z - w * 0.5f - frame * 0.5f), new Vector3(0.13f, h + 0.18f, frame), Ivory);
            mesh.AddBox(new Vector3(x, y, z + w * 0.5f + frame * 0.5f), new Vector3(0.13f, h + 0.18f, frame), Ivory);
            mesh.AddBox(new Vector3(x, y - h * 0.5f - frame * 0.5f, z), new Vector3(0.13f, frame, w + 0.18f), Ivory);
            mesh.AddBox(new Vector3(x, y + h * 0.5f + frame * 0.5f, z), new Vector3(0.13f, frame, w + 0.18f), Ivory);
            mesh.AddBox(new Vector3(x + 0.035f, y - h * 0.5f - 0.15f, z), new Vector3(0.22f, 0.14f, w + 0.42f), Brass);
        }
    }
}
