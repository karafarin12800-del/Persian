using System;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Visual-only adapter for Stage 1 alien models. EnemyChase and TargetHealth
    /// remain authoritative for movement, damage, scoring, projectiles and death flow.
    /// </summary>
    public sealed class StageOneEnemyModelVisual : MonoBehaviour
    {
        public event Action ModelReady;
        public event Action<string> ModelFailed;

        public bool IsReady { get; private set; }
        public string AssetKey { get; private set; }
        public Transform WeaponMount { get; private set; }
        public Transform Muzzle { get; private set; }
        public Vector3 ProjectileOrigin => Muzzle != null
            ? Muzzle.position
            : transform.position + Vector3.up * (AssetKey == "EnemyEyeDrone" ? 1.05f : 0.95f);

        private Transform visualPivot;
        private Animation legacyAnimation;
        private string currentClip;
        private bool moving;
        private bool aiming;
        private float moveSpeed01 = 1f;
        private float actionUntil;
        private bool configured;
        private bool failed;
        private bool dead;

        public void Configure(int archetype)
        {
            if (configured)
                return;

            configured = true;
            int type = Mathf.Clamp(archetype, 1, 3);

            if (type == 1)
                AssetKey = (Mathf.Abs(GetInstanceID()) % 4 == 0) ? "EnemyEyeDrone" : "AlienHumanoid";
            else if (type == 2)
                AssetKey = "EnemyQuadShell";
            else
                AssetKey = "BossTrilobite";

            visualPivot = new GameObject("PW_ImportedEnemyVisualPivot").transform;
            visualPivot.SetParent(transform, false);
            visualPivot.localPosition = AssetKey == "EnemyEyeDrone" ? Vector3.up * 0.8f : Vector3.zero;
            visualPivot.localRotation = Quaternion.identity;
            visualPivot.localScale = Vector3.one;

            StageOneGltfRuntime runtime = StageOneGltfRuntime.Ensure(transform.root);
            runtime.RequestModel(AssetKey, visualPivot,
                OnModelReady,
                reason =>
                {
                    failed = true;
                    Debug.LogWarning("PERSIA_STAGE1_ENEMY: " + AssetKey + " load failed; keeping existing enemy model. " + reason);
                    ModelFailed?.Invoke(reason);
                });
        }

        private void OnModelReady(GameObject sceneRoot, Animation animation)
        {
            if (sceneRoot == null)
                return;

            Renderer[] visibleRenderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            bool hasVisibleRenderer = false;
            if (visibleRenderers != null)
            {
                for (int i = 0; i < visibleRenderers.Length; i++)
                {
                    Renderer renderer = visibleRenderers[i];
                    if (renderer != null && renderer.enabled &&
                        renderer.gameObject.activeInHierarchy &&
                        renderer.bounds.size.sqrMagnitude > 0.0001f)
                    {
                        hasVisibleRenderer = true;
                        break;
                    }
                }
            }

            if (!hasVisibleRenderer)
            {
                const string reason = "imported enemy GLB has no active visible renderers; retaining the procedural 3D fallback.";
                failed = true;
                Destroy(sceneRoot);
                Debug.LogWarning("PERSIA_STAGE1_ENEMY: " + AssetKey + " " + reason);
                ModelFailed?.Invoke(reason);
                return;
            }

            legacyAnimation = animation;
            FitToHeight(sceneRoot, GetTargetHeight(AssetKey));
            ApplyAlienFactionPalette(sceneRoot);
            sceneRoot.name = "PW_Imported_" + AssetKey;

            WeaponMount = FindSocket(sceneRoot.transform, "WeaponSocket", "RightHand", "mixamorig:RightHand");
            Muzzle = FindSocket(sceneRoot.transform, "Muzzle", "MuzzleFlash");

            if (legacyAnimation != null)
            {
                legacyAnimation.playAutomatically = false;
                legacyAnimation.cullingType = AnimationCullingType.AlwaysAnimate;
                ConfigureClip("Idle", WrapMode.Loop);
                ConfigureClip("Run", WrapMode.Loop);
                ConfigureClip("Walk", WrapMode.Loop);
                ConfigureClip("Charging", WrapMode.Loop);
                ConfigureClip("Weapon", WrapMode.Loop);
                ConfigureClip("Attack", WrapMode.Once);
                ConfigureClip("AttackAuto", WrapMode.Once);
                ConfigureClip("Charge", WrapMode.Once);
                ConfigureClip("Hit", WrapMode.Once);
                ConfigureClip("HitReact", WrapMode.Once);
                ConfigureClip("Punch", WrapMode.Once);
                ConfigureClip("Death", WrapMode.Once);
                ConfigureClip("TurnOff", WrapMode.Once);
                ConfigureClip("BackFlip", WrapMode.Once);
                PlayLoop(FindFirstClip("Idle", "Look"));
            }

            IsReady = true;
            failed = false;
            StartupCheckpoint.Set("StageOneImportedEnemy_" + AssetKey + "_Ready");
            SetLocomotion(false, false, 1f);
            ModelReady?.Invoke();
        }

        private void ApplyAlienFactionPalette(GameObject sceneRoot)
        {
            if (sceneRoot == null)
                return;

            // Tint multiplies the imported albedo instead of replacing it. This keeps
            // the atlas/paint wear visible. Mechanical archetypes receive a true metal
            // response (high metallic + smoothness); the organic humanoid stays matte.
            Color tint;
            Color emission;
            float metallic;
            float smoothness;
            switch (AssetKey)
            {
                case "EnemyEyeDrone":
                    tint = new Color(0.66f, 0.78f, 0.88f);   // brushed blue-steel
                    emission = new Color(0.08f, 0.62f, 0.88f);
                    metallic = 0.96f;
                    smoothness = 0.78f;
                    break;
                case "EnemyQuadShell":
                    tint = new Color(0.58f, 0.68f, 0.72f);   // graphite / titanium
                    emission = new Color(0.08f, 0.42f, 0.50f);
                    metallic = 0.98f;
                    smoothness = 0.72f;
                    break;
                case "BossTrilobite":
                    tint = new Color(0.70f, 0.58f, 0.78f);   // dark violet bio-metal
                    emission = new Color(0.34f, 0.12f, 0.62f);
                    metallic = 0.82f;
                    smoothness = 0.64f;
                    break;
                default:
                    tint = new Color(0.82f, 0.94f, 0.72f);   // muted living-armor green
                    emission = new Color(0.10f, 0.22f, 0.08f);
                    metallic = 0.12f;
                    smoothness = 0.30f;
                    break;
            }

            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null)
                    continue;

                Material[] materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null || !material.HasProperty("_Color"))
                        continue;

                    block.Clear();
                    renderer.GetPropertyBlock(block, m);
                    Color baseColor = material.GetColor("_Color");
                    block.SetColor("_Color", new Color(
                        baseColor.r * tint.r,
                        baseColor.g * tint.g,
                        baseColor.b * tint.b,
                        baseColor.a));
                    if (material.HasProperty("_Metallic"))
                        block.SetFloat("_Metallic", metallic);
                    if (material.HasProperty("_Glossiness"))
                        block.SetFloat("_Glossiness", smoothness);
                    if (material.HasProperty("_EmissionColor"))
                        block.SetColor("_EmissionColor", emission * 0.08f);
                    renderer.SetPropertyBlock(block, m);
                }
            }
        }

        private static float GetTargetHeight(string assetKey)
        {
            switch (assetKey)
            {
                case "EnemyEyeDrone": return 1.15f;
                case "EnemyQuadShell": return 2.05f;
                case "BossTrilobite": return 2.60f;
                default: return 2.10f;
            }
        }

        private static Transform FindSocket(Transform root, params string[] exactNames)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                for (int n = 0; n < exactNames.Length; n++)
                    if (string.Equals(all[i].name, exactNames[n], StringComparison.OrdinalIgnoreCase))
                        return all[i];
            }

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name.IndexOf("Muzzle", StringComparison.OrdinalIgnoreCase) >= 0)
                    return all[i];
            }

            return null;
        }

        private static void FitToHeight(GameObject sceneRoot, float targetHeight)
        {
            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
                return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                if (renderers[i] != null)
                    bounds.Encapsulate(renderers[i].bounds);

            if (bounds.size.y <= 0.001f || sceneRoot.transform.parent == null)
                return;

            Transform parent = sceneRoot.transform.parent;
            Vector3 center = parent.InverseTransformPoint(bounds.center);
            Vector3 min = parent.InverseTransformPoint(
                new Vector3(bounds.min.x, bounds.min.y, bounds.min.z));
            float scale = targetHeight / bounds.size.y;

            sceneRoot.transform.localScale = Vector3.one * scale;
            sceneRoot.transform.localPosition = new Vector3(
                -center.x * scale,
                -min.y * scale,
                -center.z * scale);
        }

        public void SetFacing(Vector3 worldDirection)
        {
            if (visualPivot == null || worldDirection.sqrMagnitude < 0.001f)
                return;

            Vector3 localDirection = transform.InverseTransformDirection(worldDirection.normalized);
            if (localDirection.sqrMagnitude < 0.001f)
                return;

            Quaternion desired = Quaternion.LookRotation(localDirection, Vector3.up);
            visualPivot.localRotation = Quaternion.Slerp(
                visualPivot.localRotation,
                desired,
                1f - Mathf.Exp(-15f * Time.deltaTime));
        }

        public void SetLocomotion(bool isMoving, bool isAiming, float speed01)
        {
            if (dead)
                return;
            moving = isMoving;
            aiming = isAiming;
            moveSpeed01 = Mathf.Clamp01(speed01);
            if (!IsReady || legacyAnimation == null || Time.time < actionUntil)
                return;

            string desired;
            if (AssetKey == "EnemyEyeDrone")
                desired = moving ? "Charging" : FindFirstClip("Idle", "Look");
            else if (AssetKey == "AlienHumanoid")
                desired = moving ? "Run" : (aiming ? FindFirstClip("Weapon", "Idle") : "Idle");
            else
                desired = moving
                    ? FindFirstClip("Run", "Walk", "Charging")
                    : FindFirstClip("Idle", "Look");

            if (string.IsNullOrEmpty(desired))
                return;
            PlayLoop(desired);
            AnimationState state = legacyAnimation[desired];
            if (state != null && (desired == "Run" || desired == "Walk" || desired == "Charging"))
                state.speed = Mathf.Lerp(0.85f, 1.3f, moveSpeed01);
        }

        public void PlayAttack()
        {
            if (dead || !IsReady || legacyAnimation == null)
                return;

            if (AssetKey == "AlienHumanoid")
            {
                string weaponPose = FindFirstClip("Weapon", "Punch");
                if (weaponPose == "Weapon")
                {
                    PlayLoop(weaponPose);
                    actionUntil = Time.time + 0.45f;
                }
                else
                    PlayOneShot(weaponPose, 0.35f);
                return;
            }

            string clip = AssetKey == "BossTrilobite"
                ? FindFirstClip("AttackAuto", "Attack")
                : FindFirstClip("Attack", "Charge", "Charging");
            PlayOneShot(clip, 0.25f);
        }

        public void PlayHit()
        {
            if (dead || !IsReady || legacyAnimation == null)
                return;
            PlayOneShot(FindFirstClip("HitReact", "Hit"), 0.18f);
        }

        public void PlayDeath()
        {
            if (!IsReady || legacyAnimation == null || dead)
                return;
            dead = true;
            string clip = FindFirstClip("Death", "TurnOff");
            PlayOneShot(clip, 0.12f);
            AnimationState state = legacyAnimation[clip];
            if (state != null)
                actionUntil = Time.time + Mathf.Max(0.5f, state.length);
        }

        private void Update()
        {
            if (dead || !IsReady || legacyAnimation == null || Time.time < actionUntil)
                return;

            string desired;
            if (AssetKey == "EnemyEyeDrone")
                desired = moving ? "Charging" : FindFirstClip("Idle", "Look");
            else if (AssetKey == "AlienHumanoid")
                desired = moving ? "Run" : (aiming ? FindFirstClip("Weapon", "Idle") : "Idle");
            else
                desired = moving ? FindFirstClip("Run", "Walk") : FindFirstClip("Idle", "Look");

            PlayLoop(desired);
        }

        private string FindFirstClip(params string[] names)
        {
            if (legacyAnimation == null)
                return string.Empty;

            for (int i = 0; i < names.Length; i++)
                if (legacyAnimation.GetClip(names[i]) != null)
                    return names[i];

            return string.Empty;
        }

        private void ConfigureClip(string clipName, WrapMode wrapMode)
        {
            if (legacyAnimation == null || legacyAnimation[clipName] == null)
                return;
            legacyAnimation[clipName].wrapMode = wrapMode;
        }

        private void PlayLoop(string clipName)
        {
            if (legacyAnimation == null || string.IsNullOrEmpty(clipName) ||
                legacyAnimation[clipName] == null || currentClip == clipName)
                return;

            legacyAnimation[clipName].wrapMode = WrapMode.Loop;
            legacyAnimation.CrossFade(clipName, 0.12f, PlayMode.StopSameLayer);
            currentClip = clipName;
        }

        private void PlayOneShot(string clipName, float blend)
        {
            if (legacyAnimation == null || string.IsNullOrEmpty(clipName) ||
                legacyAnimation[clipName] == null)
                return;

            AnimationState state = legacyAnimation[clipName];
            state.wrapMode = WrapMode.Once;
            actionUntil = Time.time + Mathf.Max(0.18f, state.length);
            legacyAnimation.CrossFade(clipName, blend, PlayMode.StopSameLayer);
            currentClip = clipName;
        }

        public bool LoadFailed => failed;
    }
}