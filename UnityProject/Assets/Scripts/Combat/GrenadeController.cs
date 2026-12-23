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
                health.ApplyDamage(Mathf.Max(1, scaledDamage));
            }

            if (grenade != null)
                Destroy(grenade);
        }

        private void CreateExplosionFeedback(Vector3 center)
        {
#if UNITY_ANDROID
            GameObject flash = AndroidSafeRuntimeFactory.CreateMarker(
                "GrenadeExplosionFlash",
                center,
                new Vector3(explosionRadius * 1.5f, 0.12f, explosionRadius * 1.5f),
                new Color(1f, 0.48f, 0.08f, 0.95f),
                false);
#else
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flash.name = "GrenadeExplosionFlash";
            flash.transform.position = center;
            flash.transform.localScale = new Vector3(explosionRadius * 1.5f, 0.12f, explosionRadius * 1.5f);
            Collider flashCollider = flash.GetComponent<Collider>();
            if (flashCollider != null) Destroy(flashCollider);
            Renderer flashRenderer = flash.GetComponent<Renderer>();
            if (flashRenderer != null)
                flashRenderer.sharedMaterial = RuntimeMaterialFactory.Create(
                    "GrenadeExplosionFlashMaterial", new Color(1f, 0.48f, 0.08f, 0.95f));
#endif
            if (flash != null)
                Destroy(flash, 0.22f);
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
}
