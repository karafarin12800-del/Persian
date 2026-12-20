using System.Collections.Generic;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Cached presentation meshes for the six selectable heroes and three alien classes.
    /// Each actor receives one shared detail renderer instead of dozens of tiny objects.
    /// </summary>
    public static class CharacterDetailKit
    {
        private static readonly Dictionary<int, Mesh> MeshCache = new Dictionary<int, Mesh>();

        public static void Apply(Transform modelRoot, bool isPlayer, int classIndex)
        {
            if (modelRoot == null) return;

            int key = isPlayer ? Mathf.Clamp(classIndex, 0, 5) : 100 + Mathf.Clamp(classIndex, 1, 3);
            Mesh mesh = GetMesh(key, isPlayer);
            Transform detail = modelRoot.Find("CharacterDetailMesh");

            if (detail == null)
            {
                GameObject go = new GameObject("CharacterDetailMesh");
                detail = go.transform;
                detail.SetParent(modelRoot, false);
                detail.localPosition = Vector3.zero;
                detail.localRotation = Quaternion.identity;
                detail.localScale = Vector3.one;

                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = ModelLibrary.GetMaterial();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            else
            {
                MeshFilter filter = detail.GetComponent<MeshFilter>();
                if (filter != null) filter.sharedMesh = mesh;
                MeshRenderer renderer = detail.GetComponent<MeshRenderer>();
                if (renderer != null && renderer.sharedMaterial == null)
                    renderer.sharedMaterial = ModelLibrary.GetMaterial();
            }
        }

        private static Mesh GetMesh(int key, bool isPlayer)
        {
            Mesh mesh;
            if (MeshCache.TryGetValue(key, out mesh) && mesh != null) return mesh;

            MeshKit kit = new MeshKit();
            if (isPlayer) BuildHero(kit, key);
            else BuildAlien(kit, key - 100);

            mesh = kit.Build(isPlayer ? "PW_HeroDetails_" + key : "PW_AlienDetails_" + (key - 100));
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            MeshCache[key] = mesh;
            return mesh;
        }

        private static Color32 C(float r, float g, float b, byte surface)
        {
            return MeshKit.C(r, g, b, surface);
        }

        private static void Ellipsoid(MeshKit kit, Vector3 center, Vector3 radii, Color32 color)
        {
            kit.AddEllipsoid(center, radii, 8, 5, color, Quaternion.identity);
        }

        private static void BuildHero(MeshKit kit, int hero)
        {
            Color32 dark = C(0.045f, 0.065f, 0.075f, MeshKit.Plastic);
            Color32 leather = C(0.20f, 0.12f, 0.075f, MeshKit.Matte);
            Color32 gold = C(0.83f, 0.58f, 0.19f, MeshKit.Metal);
            Color32 steel = C(0.48f, 0.58f, 0.64f, MeshKit.Metal);
            Color32 glow = C(0.28f, 0.92f, 0.88f, MeshKit.Glow);

            // Common tactical kit: reinforced shoulders, diagonal harness, belt, pouches and knee plates.
            Ellipsoid(kit, new Vector3(-0.39f, 1.00f, 0.055f), new Vector3(0.19f, 0.14f, 0.18f), steel);
            Ellipsoid(kit, new Vector3(0.39f, 1.00f, 0.055f), new Vector3(0.19f, 0.14f, 0.18f), steel);
            kit.AddBeam(new Vector3(-0.30f, 1.06f, 0.205f), new Vector3(-0.13f, 0.58f, 0.225f), 0.05f, 0.05f, dark);
            kit.AddBeam(new Vector3(0.30f, 1.06f, 0.205f), new Vector3(0.13f, 0.58f, 0.225f), 0.05f, 0.05f, dark);
            kit.AddBox(new Vector3(0f, 0.51f, 0.19f), new Vector3(0.58f, 0.105f, 0.13f), leather);
            kit.AddBox(new Vector3(0f, 0.51f, 0.265f), new Vector3(0.13f, 0.09f, 0.035f), gold);
            kit.AddBox(new Vector3(-0.23f, 0.67f, 0.22f), new Vector3(0.13f, 0.16f, 0.10f), dark);
            kit.AddBox(new Vector3(0.23f, 0.67f, 0.22f), new Vector3(0.13f, 0.16f, 0.10f), dark);
            Ellipsoid(kit, new Vector3(-0.18f, 0.30f, 0.155f), new Vector3(0.13f, 0.105f, 0.075f), steel);
            Ellipsoid(kit, new Vector3(0.18f, 0.30f, 0.155f), new Vector3(0.13f, 0.105f, 0.075f), steel);

            if (hero == 0)
            {
                // Vanguard: blue-and-gold crest with a reinforced chest seal.
                Ellipsoid(kit, new Vector3(0f, 0.94f, 0.285f), new Vector3(0.14f, 0.16f, 0.045f), gold);
                kit.AddTaper(new Vector3(0f, 1.76f, 0.015f), new Vector2(0.22f, 0.12f), new Vector2(0.025f, 0.025f), 0.18f, gold, Quaternion.identity);
                kit.AddBeam(new Vector3(-0.36f, 1.07f, 0.10f), new Vector3(-0.50f, 0.88f, 0.14f), 0.055f, 0.055f, steel);
                kit.AddBeam(new Vector3(0.36f, 1.07f, 0.10f), new Vector3(0.50f, 0.88f, 0.14f), 0.055f, 0.055f, steel);
            }
            else if (hero == 1)
            {
                // Anahita: elegant rose sash, gold collar and luminous chest jewel.
                Color32 rose = C(0.77f, 0.18f, 0.43f, MeshKit.Metal);
                kit.AddBeam(new Vector3(-0.31f, 1.05f, 0.235f), new Vector3(0.24f, 0.58f, 0.235f), 0.075f, 0.045f, rose);
                Ellipsoid(kit, new Vector3(0f, 0.92f, 0.29f), new Vector3(0.10f, 0.13f, 0.045f), glow);
                Ellipsoid(kit, new Vector3(-0.30f, 1.09f, 0.08f), new Vector3(0.16f, 0.08f, 0.16f), gold);
                Ellipsoid(kit, new Vector3(0.30f, 1.09f, 0.08f), new Vector3(0.16f, 0.08f, 0.16f), gold);
            }
            else if (hero == 2)
            {
                // Royal Guard: broad turquoise pauldrons and a gold royal insignia.
                Color32 teal = C(0.10f, 0.48f, 0.53f, MeshKit.Metal);
                Ellipsoid(kit, new Vector3(-0.43f, 1.06f, 0.04f), new Vector3(0.23f, 0.18f, 0.21f), teal);
                Ellipsoid(kit, new Vector3(0.43f, 1.06f, 0.04f), new Vector3(0.23f, 0.18f, 0.21f), teal);
                Ellipsoid(kit, new Vector3(0f, 0.92f, 0.30f), new Vector3(0.16f, 0.16f, 0.045f), gold);
                kit.AddBeam(new Vector3(0f, 1.72f, 0.02f), new Vector3(0f, 1.93f, -0.02f), 0.065f, 0.045f, gold);
                kit.AddBeam(new Vector3(-0.07f, 1.77f, 0.02f), new Vector3(-0.13f, 1.90f, -0.02f), 0.04f, 0.035f, gold);
            }
            else if (hero == 3)
            {
                // Scout: compact olive armour, optics and field utility.
                Color32 olive = C(0.24f, 0.39f, 0.20f, MeshKit.Metal);
                kit.AddBox(new Vector3(0f, 1.44f, 0.275f), new Vector3(0.43f, 0.10f, 0.10f), dark);
                Ellipsoid(kit, new Vector3(-0.12f, 1.43f, 0.33f), new Vector3(0.075f, 0.055f, 0.035f), glow);
                Ellipsoid(kit, new Vector3(0.12f, 1.43f, 0.33f), new Vector3(0.075f, 0.055f, 0.035f), glow);
                kit.AddBox(new Vector3(-0.27f, 0.79f, -0.29f), new Vector3(0.20f, 0.29f, 0.12f), olive);
                kit.AddBox(new Vector3(0.27f, 0.79f, -0.29f), new Vector3(0.20f, 0.29f, 0.12f), olive);
                Ellipsoid(kit, new Vector3(0f, 0.54f, 0.24f), new Vector3(0.10f, 0.075f, 0.035f), gold);
            }
            else if (hero == 4)
            {
                // Silk Warrior: flowing diagonal wrap and violet forearm guards.
                Color32 violet = C(0.38f, 0.14f, 0.48f, MeshKit.Metal);
                kit.AddBeam(new Vector3(-0.34f, 1.12f, 0.21f), new Vector3(0.31f, 0.56f, 0.21f), 0.09f, 0.045f, violet);
                Ellipsoid(kit, new Vector3(-0.47f, 0.62f, 0.12f), new Vector3(0.12f, 0.12f, 0.14f), gold);
                Ellipsoid(kit, new Vector3(0.47f, 0.62f, 0.12f), new Vector3(0.12f, 0.12f, 0.14f), gold);
                kit.AddBeam(new Vector3(0.30f, 1.10f, -0.17f), new Vector3(0.46f, 0.58f, -0.18f), 0.085f, 0.05f, violet);
                Ellipsoid(kit, new Vector3(0f, 0.91f, 0.29f), new Vector3(0.08f, 0.12f, 0.04f), glow);
            }
            else
            {
                // Desert Knight: sand-bronze plates, face guard and heavy shoulder trim.
                Color32 sand = C(0.63f, 0.43f, 0.18f, MeshKit.Metal);
                Ellipsoid(kit, new Vector3(-0.43f, 1.05f, 0.04f), new Vector3(0.22f, 0.18f, 0.20f), sand);
                Ellipsoid(kit, new Vector3(0.43f, 1.05f, 0.04f), new Vector3(0.22f, 0.18f, 0.20f), sand);
                kit.AddBox(new Vector3(0f, 1.30f, 0.29f), new Vector3(0.38f, 0.12f, 0.08f), steel);
                Ellipsoid(kit, new Vector3(0f, 0.90f, 0.29f), new Vector3(0.15f, 0.15f, 0.045f), gold);
                kit.AddBeam(new Vector3(-0.34f, 1.14f, -0.20f), new Vector3(0.34f, 0.88f, -0.24f), 0.12f, 0.065f, sand);
            }
        }

        private static void BuildAlien(MeshKit kit, int archetype)
        {
            Color32 shell = archetype == 1 ? C(0.055f, 0.25f, 0.25f, MeshKit.Metal)
                : archetype == 2 ? C(0.22f, 0.30f, 0.12f, MeshKit.Metal)
                : C(0.22f, 0.07f, 0.36f, MeshKit.Metal);
            Color32 edge = archetype == 1 ? C(0.20f, 0.72f, 0.62f, MeshKit.Metal)
                : archetype == 2 ? C(0.58f, 0.42f, 0.16f, MeshKit.Metal)
                : C(0.56f, 0.19f, 0.75f, MeshKit.Metal);
            Color32 dark = C(0.025f, 0.035f, 0.055f, MeshKit.Plastic);
            Color32 eye = archetype == 1 ? C(0.10f, 1.00f, 0.88f, MeshKit.Glow)
                : archetype == 2 ? C(1.00f, 0.48f, 0.08f, MeshKit.Glow)
                : C(0.92f, 0.18f, 1.00f, MeshKit.Glow);

            // Alien face: recessed brow, luminous eyes, split jaw and cheek mandibles.
            kit.AddBox(new Vector3(0f, 1.51f, 0.25f), new Vector3(0.48f, 0.09f, 0.11f), dark);
            Ellipsoid(kit, new Vector3(-0.15f, 1.40f, 0.285f), new Vector3(0.085f, 0.055f, 0.045f), eye);
            Ellipsoid(kit, new Vector3(0.15f, 1.40f, 0.285f), new Vector3(0.085f, 0.055f, 0.045f), eye);
            Ellipsoid(kit, new Vector3(0f, 1.20f, 0.27f), new Vector3(0.18f, 0.12f, 0.075f), dark);
            kit.AddBeam(new Vector3(-0.22f, 1.24f, 0.25f), new Vector3(-0.09f, 1.12f, 0.34f), 0.045f, 0.045f, edge);
            kit.AddBeam(new Vector3(0.22f, 1.24f, 0.25f), new Vector3(0.09f, 1.12f, 0.34f), 0.045f, 0.045f, edge);

            // Shared exoskeleton ribs, chest energy organ, shoulder shells and dorsal struts.
            Ellipsoid(kit, new Vector3(0f, 0.91f, 0.305f), new Vector3(0.12f, 0.15f, 0.045f), eye);
            Ellipsoid(kit, new Vector3(-0.24f, 0.91f, 0.22f), new Vector3(0.13f, 0.23f, 0.07f), shell);
            Ellipsoid(kit, new Vector3(0.24f, 0.91f, 0.22f), new Vector3(0.13f, 0.23f, 0.07f), shell);
            kit.AddBox(new Vector3(0f, 0.65f, 0.20f), new Vector3(0.50f, 0.08f, 0.14f), dark);
            Ellipsoid(kit, new Vector3(-0.40f, 0.99f, 0.03f), new Vector3(0.20f, 0.15f, 0.19f), edge);
            Ellipsoid(kit, new Vector3(0.40f, 0.99f, 0.03f), new Vector3(0.20f, 0.15f, 0.19f), edge);
            kit.AddBeam(new Vector3(-0.40f, 0.96f, -0.20f), new Vector3(-0.42f, 0.66f, -0.22f), 0.09f, 0.08f, shell);
            kit.AddBeam(new Vector3(0.40f, 0.96f, -0.20f), new Vector3(0.42f, 0.66f, -0.22f), 0.09f, 0.08f, shell);

            if (archetype == 1)
            {
                // Stalker: lean hunter, swept-back antennae and narrow cheek blades.
                kit.AddBeam(new Vector3(-0.20f, 1.58f, -0.02f), new Vector3(-0.34f, 1.83f, -0.12f), 0.055f, 0.055f, edge);
                kit.AddBeam(new Vector3(0.20f, 1.58f, -0.02f), new Vector3(0.34f, 1.83f, -0.12f), 0.055f, 0.055f, edge);
                kit.AddBeam(new Vector3(-0.27f, 1.27f, 0.22f), new Vector3(-0.39f, 1.05f, 0.30f), 0.045f, 0.04f, edge);
                kit.AddBeam(new Vector3(0.27f, 1.27f, 0.22f), new Vector3(0.39f, 1.05f, 0.30f), 0.045f, 0.04f, edge);
                kit.AddBeam(new Vector3(0f, 0.86f, -0.26f), new Vector3(0f, 1.19f, -0.34f), 0.07f, 0.06f, shell);
            }
            else if (archetype == 2)
            {
                // Ravager: heavy brute, thick horn crown, broad shoulders and armoured chest.
                Ellipsoid(kit, new Vector3(-0.48f, 1.10f, 0.04f), new Vector3(0.25f, 0.19f, 0.22f), edge);
                Ellipsoid(kit, new Vector3(0.48f, 1.10f, 0.04f), new Vector3(0.25f, 0.19f, 0.22f), edge);
                kit.AddBeam(new Vector3(-0.18f, 1.56f, 0.02f), new Vector3(-0.29f, 1.84f, 0.08f), 0.10f, 0.09f, shell);
                kit.AddBeam(new Vector3(0.18f, 1.56f, 0.02f), new Vector3(0.29f, 1.84f, 0.08f), 0.10f, 0.09f, shell);
                kit.AddBox(new Vector3(0f, 0.88f, 0.32f), new Vector3(0.30f, 0.34f, 0.08f), shell);
                Ellipsoid(kit, new Vector3(0f, 0.88f, 0.375f), new Vector3(0.08f, 0.12f, 0.025f), eye);
                kit.AddBeam(new Vector3(-0.32f, 0.60f, 0.18f), new Vector3(-0.42f, 0.39f, 0.24f), 0.075f, 0.07f, edge);
                kit.AddBeam(new Vector3(0.32f, 0.60f, 0.18f), new Vector3(0.42f, 0.39f, 0.24f), 0.075f, 0.07f, edge);
            }
            else
            {
                // Overlord: triple-eye mark, tall crown, energy fins and void-purple armour.
                Ellipsoid(kit, new Vector3(0f, 1.41f, 0.31f), new Vector3(0.055f, 0.045f, 0.035f), eye);
                kit.AddBeam(new Vector3(-0.25f, 1.57f, 0.00f), new Vector3(-0.12f, 1.96f, -0.06f), 0.07f, 0.06f, edge);
                kit.AddBeam(new Vector3(0.25f, 1.57f, 0.00f), new Vector3(0.12f, 1.96f, -0.06f), 0.07f, 0.06f, edge);
                kit.AddBeam(new Vector3(0f, 1.60f, -0.02f), new Vector3(0f, 2.04f, -0.12f), 0.065f, 0.065f, shell);
                Ellipsoid(kit, new Vector3(-0.43f, 1.04f, 0.03f), new Vector3(0.23f, 0.17f, 0.23f), edge);
                Ellipsoid(kit, new Vector3(0.43f, 1.04f, 0.03f), new Vector3(0.23f, 0.17f, 0.23f), edge);
                kit.AddBeam(new Vector3(-0.36f, 0.93f, -0.22f), new Vector3(-0.62f, 0.76f, -0.30f), 0.08f, 0.045f, shell);
                kit.AddBeam(new Vector3(0.36f, 0.93f, -0.22f), new Vector3(0.62f, 0.76f, -0.30f), 0.08f, 0.045f, shell);
                Ellipsoid(kit, new Vector3(0f, 0.91f, 0.36f), new Vector3(0.16f, 0.18f, 0.035f), eye);
            }
        }
    }
}