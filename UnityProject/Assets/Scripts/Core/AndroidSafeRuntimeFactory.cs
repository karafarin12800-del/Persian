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

            // Use a dedicated 3D tracer on Android. The old ModelLibrary bullet
            // was too thin at the gameplay camera distance and could read as a flat
            // speck; this capsule has a clear forward axis and a bright shared material.
            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            mesh.name = "Visible3DProjectileTracer";
            mesh.transform.SetParent(obj.transform, false);
            mesh.transform.localPosition = Vector3.zero;
            mesh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            mesh.transform.localScale = new Vector3(0.42f, 1.55f, 0.42f);
            Renderer projectileRenderer = mesh.GetComponent<Renderer>();
            if (projectileRenderer != null)
            {
                Material projectileMaterial = RuntimeMaterialFactory.Create(objectName + "TracerMaterial", tint);
                projectileRenderer.sharedMaterial = projectileMaterial;
                projectileRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                projectileRenderer.receiveShadows = false;
            }
            Collider meshCollider = mesh.GetComponent<Collider>();
            if (meshCollider != null) Object.Destroy(meshCollider);

            SphereCollider projectileCollider = obj.AddComponent<SphereCollider>();
            projectileCollider.isTrigger = true;
            projectileCollider.radius = 0.12f;
            Rigidbody body = obj.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            TrailRenderer trail = obj.AddComponent<TrailRenderer>();
            trail.time = 0.14f;
            trail.minVertexDistance = 0.03f;
            trail.startWidth = Mathf.Max(0.065f, scale.x * 0.72f);
            trail.endWidth = Mathf.Max(0.008f, scale.x * 0.08f);
            trail.material = RuntimeMaterialFactory.Create(objectName + "TrailMaterial", tint);
            trail.startColor = tint;
            trail.endColor = new Color(tint.r, tint.g, tint.b, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            return obj;
        }
    }
}
