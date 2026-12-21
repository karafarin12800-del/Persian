using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Small-object factory for the Android combat path. It reuses an imported Sprite
    /// and explicitly creates only the components required by the gameplay scripts.
    /// </summary>
    internal static class AndroidSafeRuntimeFactory
    {
        private static Sprite markerSprite;

        private static Sprite MarkerSprite
        {
            get
            {
                if (markerSprite == null)
                    markerSprite = Resources.Load<Sprite>("PersianCharacters/Enemy_03");
                if (markerSprite == null)
                    markerSprite = Resources.Load<Sprite>("PersianCharacters/Hero");
                return markerSprite;
            }
        }

        public static GameObject CreateMarker(
            string objectName,
            Vector3 position,
            Vector3 scale,
            Color tint,
            bool triggerCollider)
        {
            GameObject obj = new GameObject(objectName);
            obj.transform.position = position;
            obj.transform.localScale = scale;

            SpriteRenderer renderer = obj.AddComponent<SpriteRenderer>();
            renderer.sprite = MarkerSprite;
            renderer.color = tint;
            renderer.sortingOrder = 15;

            if (triggerCollider)
            {
                SphereCollider collider = obj.AddComponent<SphereCollider>();
                collider.isTrigger = true;
                collider.radius = 0.7f;

                Rigidbody body = obj.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
            }

            return obj;
        }

        public static GameObject CreateProjectile(
            string objectName,
            Vector3 position,
            Quaternion rotation,
            Vector3 scale,
            Color tint)
        {
            // The previous Android path reused a 2D SpriteRenderer marker here.
            // That made every fired round look like a flat paper/leaf sprite.
            // Spawn the same authored 3D projectile mesh used by the desktop path.
            GameObject obj = new GameObject(objectName);
            obj.transform.position = position;
            obj.transform.rotation = rotation;
            obj.transform.localScale = scale;

            GameObject mesh = ModelLibrary.Spawn(
                ModelKind.Bullet, obj.transform, Vector3.zero, Quaternion.identity, 1f);
            if (mesh == null)
            {
                GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                fallback.name = "ProjectileMeshFallback";
                fallback.transform.SetParent(obj.transform, false);
                fallback.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                fallback.transform.localScale = new Vector3(0.045f, 0.18f, 0.045f);
                Renderer fallbackRenderer = fallback.GetComponent<Renderer>();
                if (fallbackRenderer != null)
                    fallbackRenderer.sharedMaterial = RuntimeMaterialFactory.Create(objectName + "Material", tint);
                Collider fallbackCollider = fallback.GetComponent<Collider>();
                if (fallbackCollider != null) Object.Destroy(fallbackCollider);
            }

            SphereCollider projectileCollider = obj.AddComponent<SphereCollider>();
            projectileCollider.isTrigger = true;
            projectileCollider.radius = 0.12f;
            Rigidbody body = obj.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            TrailRenderer trail = obj.AddComponent<TrailRenderer>();
            trail.time = 0.08f;
            trail.minVertexDistance = 0.03f;
            trail.startWidth = Mathf.Max(0.035f, scale.x * 0.55f);
            trail.endWidth = 0f;
            trail.material = RuntimeMaterialFactory.Create(objectName + "TrailMaterial", tint);
            trail.startColor = tint;
            trail.endColor = new Color(tint.r, tint.g, tint.b, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            return obj;
        }
    }
}
