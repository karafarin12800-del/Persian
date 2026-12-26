using System.Collections;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    public sealed class GrenadeController : MonoBehaviour
    {
        [SerializeField] private GameObject grenadePrefab;
        [SerializeField] private Transform throwOrigin;
        [SerializeField] private float throwDistance = 6f;
        [SerializeField] private float explosionRadius = 2.8f;
        [SerializeField] private int damage = 60;
        [SerializeField] private int grenades = 3;
        [SerializeField] private float fuse = 0.8f;

        private PlayerInventory inventory;

        public int Grenades => inventory != null ? inventory.Grenades : grenades;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            if (throwOrigin == null)
                throwOrigin = transform;
        }

        public bool Throw(Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.0001f)
                return false;

            if (inventory != null)
            {
                if (!inventory.TryConsumeGrenade())
                    return false;
            }
            else
            {
                if (grenades <= 0)
                    return false;
                grenades--;
            }

            Vector2 normalized = direction.normalized;
            Vector3 origin = throwOrigin != null ? throwOrigin.position + Vector3.up * 0.5f : transform.position + Vector3.up * 0.5f;
            Vector3 target = origin + new Vector3(normalized.x, 0f, normalized.y) * throwDistance;
            target.y = 0.2f;
            StartCoroutine(ResolveThrow(origin, target));
            return true;
        }

        private IEnumerator ResolveThrow(Vector3 origin, Vector3 target)
        {
            GameObject grenade = grenadePrefab != null
                ? Instantiate(grenadePrefab, origin, Quaternion.identity)
                : CreateRuntimeGrenade(origin);

            float elapsed = 0f;
            while (elapsed < fuse)
            {
                elapsed += Time.deltaTime;
                if (grenade != null)
                {
                    float t = Mathf.Clamp01(elapsed / fuse);
                    grenade.transform.position = Vector3.Lerp(origin, target, t);
                    grenade.transform.localScale = Vector3.one * (1.0f + 0.12f * Mathf.Sin(t * Mathf.PI));
                }
                yield return null;
            }

            // Make the detonation readable even when no enemy is inside the blast.
            CreateExplosionFeedback(target);

            Collider[] hits = Physics.OverlapSphere(target, explosionRadius, ~0, QueryTriggerInteraction.Collide);
            foreach (Collider hit in hits)
            {
                TargetHealth health = hit.GetComponentInParent<TargetHealth>();
                EnemyChase enemy = hit.GetComponentInParent<EnemyChase>();
                if (health == null || enemy == null) continue;

                float distance = (health.transform.position - target).magnitude;
                if (distance > explosionRadius) continue;

                int scaledDamage = Mathf.RoundToInt(damage * Mathf.Clamp01(1f - distance / explosionRadius));
                health.ApplyDamage(Mathf.Max(1, scaledDamage), transform, target, "Grenade", true);
            }

            if (grenade != null)
                Destroy(grenade);
        }

        private void CreateExplosionFeedback(Vector3 center)
        {
            GameObject effectRoot = new GameObject("PW_GrenadeExplosion3D");
            effectRoot.transform.position = center;
            GrenadeExplosion3D effect = effectRoot.AddComponent<GrenadeExplosion3D>();
            effect.Play(explosionRadius);
            Destroy(effectRoot, 1.45f);
            RuntimeGameAudio.PlayExplosion(explosionRadius);
        }

        private static GameObject CreateRuntimeGrenade(Vector3 position)
        {
            // Use the detailed 3D fragmentation grenade on every platform.
            // The old Android fallback was a flat SpriteRenderer marker.
            GameObject grenade = ModelLibrary.Spawn(
                ModelKind.Grenade, null, Vector3.zero, Quaternion.identity, 1f);
            if (grenade == null)
            {
                grenade = new GameObject("RuntimeGrenade");
                GameObject fallbackMesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                fallbackMesh.name = "GrenadeBodyFallback";
                fallbackMesh.transform.SetParent(grenade.transform, false);
                fallbackMesh.transform.localScale = Vector3.one * 0.20f;
                Renderer fallbackRenderer = fallbackMesh.GetComponent<Renderer>();
                if (fallbackRenderer != null)
                    fallbackRenderer.sharedMaterial = RuntimeMaterialFactory.Create(
                        "RuntimeGrenadeFallback", new Color(0.32f, 0.42f, 0.18f));
                Collider fallbackCollider = fallbackMesh.GetComponent<Collider>();
                if (fallbackCollider != null) Destroy(fallbackCollider);
            }
            grenade.name = "RuntimeGrenade";
            grenade.transform.position = position;
            grenade.transform.localScale = Vector3.one;
            return grenade;
        }
    }

    /// <summary>
    /// Lightweight procedural 3D grenade detonation for Android: layered fireball,
    /// expanding ground shockwave, embers, rising smoke and a short point-light flash.
    /// </summary>
    public sealed class GrenadeExplosion3D : MonoBehaviour
    {
        private readonly MaterialPropertyBlock propertyBlock = new MaterialPropertyBlock();
        private Transform outerFireball;
        private Transform innerCore;
        private LineRenderer shockwave;
        private LineRenderer innerWave;
        private Light flashLight;
        private float elapsed;
        private float radius;

        public void Play(float blastRadius)
        {
            radius = Mathf.Clamp(blastRadius, 0.6f, 10f);
            Material additive = global::StageFourMothershipExplosionFX.GetSoftAdditiveMaterial();
            if (additive == null)
                additive = RuntimeMaterialFactory.Create("PW_GrenadeExplosionGlow", Color.white);

            outerFireball = CreateFireball("PW_GrenadeFireballOuter", additive,
                new Color(1f, 0.26f, 0.035f, 0.92f));
            innerCore = CreateFireball("PW_GrenadeFireballCore", additive,
                new Color(1f, 0.82f, 0.30f, 1f));
            shockwave = CreateRing("PW_GrenadeShockwaveOuter", additive,
                new Color(1f, 0.60f, 0.16f, 0.95f), 0.095f);
            innerWave = CreateRing("PW_GrenadeShockwaveInner", additive,
                new Color(1f, 0.90f, 0.48f, 0.92f), 0.045f);
            CreateParticleBurst("PW_GrenadeEmbers", additive, false);
            CreateParticleBurst("PW_GrenadeSmoke", additive, true);

            GameObject lightObject = new GameObject("PW_GrenadeFlashLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = Vector3.up * 0.3f;
            flashLight = lightObject.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = new Color(1f, 0.42f, 0.10f, 1f);
            flashLight.range = radius * 2.8f;
            flashLight.intensity = 4.2f;
        }

        private Transform CreateFireball(string objectName, Material material, Color tint)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = objectName;
            sphere.transform.SetParent(transform, false);
            sphere.transform.localPosition = Vector3.up * 0.32f;
            Collider collider = sphere.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            Renderer renderer = sphere.GetComponent<Renderer>();
            if (renderer != null)
            {
                if (material != null) renderer.sharedMaterial = material;
                SetTint(renderer, tint);
            }
            sphere.transform.localScale = Vector3.one * 0.08f;
            return sphere.transform;
        }

        private LineRenderer CreateRing(string objectName, Material material, Color tint, float width)
        {
            GameObject ringObject = new GameObject(objectName);
            ringObject.transform.SetParent(transform, false);
            ringObject.transform.localPosition = Vector3.up * 0.035f;
            LineRenderer line = ringObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 48;
            line.alignment = LineAlignment.TransformZ;
            line.widthMultiplier = width;
            line.startWidth = width;
            line.endWidth = width * 0.18f;
            line.startColor = tint;
            line.endColor = new Color(tint.r, tint.g, tint.b, 0f);
            if (material != null) line.sharedMaterial = material;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2f / line.positionCount;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.5f);
            }
            return line;
        }

        private ParticleSystem CreateParticleBurst(string objectName, Material material, bool makeSmoke)
        {
            GameObject particleObject = new GameObject(objectName);
            particleObject.transform.SetParent(transform, false);
            particleObject.transform.localPosition = Vector3.up * 0.25f;
            ParticleSystem system = particleObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.duration = makeSmoke ? 0.78f : 0.55f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = makeSmoke ? 40 : 64;
            main.startLifetime = makeSmoke
                ? new ParticleSystem.MinMaxCurve(0.65f, 1.25f)
                : new ParticleSystem.MinMaxCurve(0.28f, 0.82f);
            main.startSpeed = makeSmoke
                ? new ParticleSystem.MinMaxCurve(0.55f, 1.65f)
                : new ParticleSystem.MinMaxCurve(3.2f, 8.5f);
            main.startSize = makeSmoke
                ? new ParticleSystem.MinMaxCurve(0.14f, 0.36f)
                : new ParticleSystem.MinMaxCurve(0.045f, 0.12f);
            main.startColor = makeSmoke
                ? new ParticleSystem.MinMaxGradient(new Color(0.16f, 0.17f, 0.19f, 0.72f),
                    new Color(0.38f, 0.30f, 0.23f, 0.55f))
                : new ParticleSystem.MinMaxGradient(new Color(1f, 0.36f, 0.05f, 1f),
                    new Color(1f, 0.90f, 0.42f, 1f));
            main.gravityModifier = makeSmoke ? -0.035f : 1.15f;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0f, (short)(makeSmoke ? 24 : 42))
            });

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = makeSmoke ? 0.28f : 0.18f;
            shape.radiusThickness = 0.8f;

            ParticleSystem.ColorOverLifetimeModule colorFade = system.colorOverLifetime;
            colorFade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(makeSmoke ? new Color(0.22f, 0.20f, 0.18f) : new Color(1f, 0.32f, 0.04f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(makeSmoke ? 0.72f : 1f, 0f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorFade.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer particleRenderer = system.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            if (material != null) particleRenderer.sharedMaterial = material;
            system.Play(true);
            return system;
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float fireProgress = Mathf.Clamp01(elapsed / 0.38f);
            float fade = 1f - Mathf.Clamp01(Mathf.Max(0f, elapsed - 0.18f) / 0.82f);
            float expansion = Mathf.SmoothStep(0f, 1f, fireProgress);

            if (outerFireball != null)
            {
                outerFireball.localScale = Vector3.one * Mathf.Lerp(0.08f, radius * 1.45f, expansion);
                Renderer renderer = outerFireball.GetComponent<Renderer>();
                if (renderer != null) SetTint(renderer, new Color(1f, 0.24f, 0.025f, 0.92f * fade));
            }
            if (innerCore != null)
            {
                innerCore.localScale = Vector3.one * Mathf.Lerp(0.06f, radius * 0.62f, expansion);
                Renderer renderer = innerCore.GetComponent<Renderer>();
                if (renderer != null) SetTint(renderer, new Color(1f, 0.84f, 0.38f, fade));
            }

            float outerRadius = Mathf.Lerp(0.12f, radius * 2.65f, expansion);
            if (shockwave != null)
            {
                shockwave.transform.localScale = new Vector3(outerRadius, 1f, outerRadius);
                shockwave.widthMultiplier = Mathf.Lerp(0.11f, 0.035f, expansion);
                shockwave.startColor = new Color(1f, 0.55f, 0.13f, fade);
                shockwave.endColor = new Color(1f, 0.25f, 0.04f, 0f);
            }
            if (innerWave != null)
            {
                float innerRadius = Mathf.Lerp(0.08f, radius * 1.55f, Mathf.Clamp01(elapsed / 0.28f));
                innerWave.transform.localScale = new Vector3(innerRadius, 1f, innerRadius);
                innerWave.widthMultiplier = Mathf.Lerp(0.06f, 0.018f, expansion);
                innerWave.startColor = new Color(1f, 0.94f, 0.60f, fade * 0.85f);
                innerWave.endColor = new Color(1f, 0.60f, 0.15f, 0f);
            }
            if (flashLight != null)
                flashLight.intensity = 4.2f * fade;

            if (elapsed >= 1.35f)
                Destroy(gameObject);
        }

        private void SetTint(Renderer renderer, Color tint)
        {
            if (renderer == null) return;
            propertyBlock.Clear();
            propertyBlock.SetColor("_TintColor", tint);
            propertyBlock.SetColor("_Color", tint);
            renderer.SetPropertyBlock(propertyBlock);
        }
    }


}
