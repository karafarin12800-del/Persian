using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>Armed offline competitor AI used to populate Stage 2 while online matchmaking is unavailable.</summary>
    public sealed class StageTwoBotCompetitor : MonoBehaviour
    {
        private StageTwoArenaManager arena;
        private float nextThinkTime;
        private float nextAttackTime;
        private Vector3 roamDirection;
        private EnemyChase currentTarget;
        private int number;
        private Transform weaponRoot;
        private Transform muzzle;
        private Material weaponMaterial;
        private Material metalMaterial;
        private Projectile projectileTemplate;
        private StylizedCharacterVisual characterVisual;
        private float movementSpeed = 11.5f;

        private const float PreferredRange = 12f;
        private const float MaximumRange = 25f;
        private static readonly RaycastHit[] SightHitBuffer = new RaycastHit[24];

        public string CompetitorId => "AI-" + number.ToString("00");

        public void Configure(StageTwoArenaManager manager, int competitorNumber)
        {
            arena = manager;
            number = competitorNumber;
            characterVisual = GetComponentInChildren<StylizedCharacterVisual>(true);
            PlayerController localPlayer = FindFirstObjectByType<PlayerController>();
            movementSpeed = localPlayer != null ? localPlayer.EffectiveMoveSpeed : 11.5f;
            roamDirection = Random.insideUnitSphere;
            roamDirection.y = 0f;
            if (roamDirection.sqrMagnitude < 0.01f) roamDirection = Vector3.forward;
            roamDirection.Normalize();
            BuildVisibleRifle();
        }

        private void Update()
        {
            if (GameSession.Instance != null && GameSession.Instance.IsFinished)
            {
                characterVisual?.SetMoving(false);
                SetWeaponPresentation(false);
                return;
            }

            if (Time.time >= nextThinkTime)
            {
                nextThinkTime = Time.time + Random.Range(0.22f, 0.38f);
                FindTarget();
            }

            if (currentTarget == null)
            {
                Roam();
                return;
            }

            Vector3 delta = currentTarget.transform.position - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.01f)
            {
                characterVisual?.SetMoving(false);
                SetWeaponPresentation(true);
                return;
            }

            Vector3 previousPosition = transform.position;

            Vector3 direction = delta / distance;
            if (distance > PreferredRange || !HasLineOfSight(currentTarget, distance))
            {
                Vector3 moveDirection = direction;
                if (!HasLineOfSight(currentTarget, distance))
                {
                    Vector3 side = Vector3.Cross(Vector3.up, direction) * (number % 2 == 0 ? 1f : -1f);
                    moveDirection = (side + direction * 0.3f).normalized;
                }

                if (Physics.SphereCast(transform.position + Vector3.up * 0.75f, 0.28f,
                    moveDirection, out RaycastHit obstacle, 1.0f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (obstacle.collider != null &&
                        !obstacle.collider.transform.IsChildOf(transform) &&
                        !obstacle.collider.transform.IsChildOf(currentTarget.transform))
                    {
                        Vector3 side = Vector3.Cross(Vector3.up, moveDirection) *
                            (number % 2 == 0 ? 1f : -1f);
                        moveDirection = (side + direction * 0.15f).normalized;
                    }
                }

                transform.position += moveDirection * (movementSpeed * Time.deltaTime);
            }

            characterVisual?.SetMoving(
                (transform.position - previousPosition).sqrMagnitude > 0.000001f);
            SetWeaponPresentation(true);

            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(direction, Vector3.up),
                1f - Mathf.Exp(-18f * Time.deltaTime));

            // Competitors visibly aim and fire their own projectiles instead of
            // silently subtracting enemy health at point-blank range.
            if (distance <= MaximumRange && HasLineOfSight(currentTarget, distance) &&
                Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + Random.Range(0.48f, 0.72f);
                FireAt(currentTarget);
            }
        }

        private void FindTarget()
        {
            // All nine competitors share one short-lived enemy snapshot. The previous
            // per-bot FindObjectsByType scan ran dozens of hierarchy searches every
            // second on Android and caused the village fight to stall under load.
            currentTarget = arena != null
                ? arena.FindNearestEnemy(transform.position, MaximumRange)
                : FindNearestEnemyFallback();
        }

        private EnemyChase FindNearestEnemyFallback()
        {
            EnemyChase[] enemies = FindObjectsByType<EnemyChase>(FindObjectsSortMode.None);
            float nearestDistance = MaximumRange * MaximumRange;
            EnemyChase nearest = null;
            for (int i = 0; i < enemies.Length; i++)
            {
                EnemyChase candidate = enemies[i];
                if (candidate == null || !candidate.isActiveAndEnabled)
                    continue;
                float distance = (candidate.transform.position - transform.position).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = candidate;
                }
            }
            return nearest;
        }

        private bool HasLineOfSight(EnemyChase target, float distance)
        {
            if (target == null) return false;
            Vector3 origin = transform.position + Vector3.up * 1.0f;
            Vector3 destination = target.transform.position + Vector3.up * 0.85f;
            Vector3 delta = destination - origin;
            float length = delta.magnitude;
            if (length <= 0.01f) return true;

            int hitCount = Physics.RaycastNonAlloc(origin, delta / length,
                SightHitBuffer, length, ~0, QueryTriggerInteraction.Ignore);
            float closestDistance = float.MaxValue;
            Collider closestCollider = null;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = SightHitBuffer[i];
                Collider collider = hit.collider;
                if (collider == null || collider.transform == transform ||
                    collider.transform.IsChildOf(transform))
                    continue;
                if (hit.distance >= closestDistance)
                    continue;

                closestDistance = hit.distance;
                closestCollider = collider;
            }

            // The first external solid hit must belong to the intended alien. The
            // reusable NonAlloc buffer avoids per-bot RaycastAll arrays and sorting.
            return closestCollider != null &&
                closestCollider.GetComponentInParent<EnemyChase>() == target;
        }

        private void FireAt(EnemyChase target)
        {
            if (target == null) return;
            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up;
            Vector3 aimPoint = target.transform.position + Vector3.up * 0.82f;
            Vector3 direction = aimPoint - origin;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f) return;

            if (weaponRoot != null)
                weaponRoot.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-1.5f, 1.5f));

            if (projectileTemplate == null)
                CreateProjectileTemplate();
            if (projectileTemplate == null) return;

            Projectile shot = Instantiate(projectileTemplate, origin, Quaternion.LookRotation(direction.normalized));
            shot.SetDefaults(38f, MaximumRange / 38f, 18);
            shot.SetOwner(transform);
            shot.gameObject.SetActive(true);
            shot.Launch(direction.normalized);
        }

        private void BuildVisibleRifle()
        {
            if (weaponRoot != null) return;
            weaponRoot = new GameObject("Competitor_Rifle").transform;
            weaponRoot.SetParent(transform, false);
            weaponRoot.localPosition = new Vector3(0.30f, 1.00f, 0.42f);
            weaponRoot.localRotation = Quaternion.identity;

            weaponMaterial = RuntimeMaterialFactory.Create("CompetitorRifle_" + number,
                number % 3 == 0 ? new Color(0.12f, 0.28f, 0.34f) : new Color(0.10f, 0.12f, 0.15f));
            metalMaterial = RuntimeMaterialFactory.Create("CompetitorRifleMetal_" + number,
                new Color(0.45f, 0.49f, 0.52f));

            CreateWeaponPart("RifleReceiver", new Vector3(0f, 0f, 0.02f),
                new Vector3(0.16f, 0.14f, 0.42f), weaponMaterial);
            CreateWeaponPart("RifleStock", new Vector3(0f, 0f, -0.28f),
                new Vector3(0.12f, 0.11f, 0.22f), weaponMaterial);
            CreateWeaponPart("RifleBarrel", new Vector3(0f, 0.01f, 0.34f),
                new Vector3(0.055f, 0.055f, 0.34f), metalMaterial);
            CreateWeaponPart("RifleMagazine", new Vector3(0f, -0.12f, 0.04f),
                new Vector3(0.085f, 0.18f, 0.10f), metalMaterial);

            GameObject muzzleObject = new GameObject("CompetitorMuzzle");
            muzzle = muzzleObject.transform;
            muzzle.SetParent(weaponRoot, false);
            muzzle.localPosition = new Vector3(0f, 0.01f, 0.53f);
        }

        private void CreateWeaponPart(string partName, Vector3 localPosition, Vector3 localScale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = partName;
            part.transform.SetParent(weaponRoot, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void CreateProjectileTemplate()
        {
            GameObject template = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            template.name = "CompetitorProjectileTemplate";
            template.transform.localScale = Vector3.one * 0.13f;
            Collider collider = template.GetComponent<Collider>();
            if (collider != null) collider.enabled = false;
            Renderer renderer = template.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = RuntimeMaterialFactory.Create(
                    "CompetitorProjectileMaterial", new Color(1f, 0.72f, 0.18f));
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            template.SetActive(false);
            projectileTemplate = template.AddComponent<Projectile>();
        }

        private void Roam()
        {
            Vector3 previousPosition = transform.position;
            roamDirection = Quaternion.Euler(0f, Random.Range(-32f, 32f) * Time.deltaTime, 0f) * roamDirection;
            Vector3 step = roamDirection * (movementSpeed * Time.deltaTime);
            if (!Physics.SphereCast(transform.position + Vector3.up * 0.7f, 0.28f,
                roamDirection, out RaycastHit hit, 0.8f, ~0, QueryTriggerInteraction.Ignore))
            {
                transform.position += step;
            }
            else
            {
                roamDirection = Vector3.Cross(Vector3.up, roamDirection).normalized *
                    (number % 2 == 0 ? 1f : -1f);
            }

            characterVisual?.SetMoving(
                (transform.position - previousPosition).sqrMagnitude > 0.000001f);
            SetWeaponPresentation(false);

            if (roamDirection.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation,
                    Quaternion.LookRotation(roamDirection, Vector3.up),
                    1f - Mathf.Exp(-18f * Time.deltaTime));
        }

        private void SetWeaponPresentation(bool hasNearbyEnemy)
        {
            if (characterVisual != null)
                characterVisual.SetAiming(hasNearbyEnemy);

            if (weaponRoot != null)
            {
                Quaternion target = hasNearbyEnemy
                    ? Quaternion.identity
                    : Quaternion.Euler(19f, 0f, 0f);
                weaponRoot.localRotation = Quaternion.Slerp(
                    weaponRoot.localRotation,
                    target,
                    1f - Mathf.Exp(-12f * Time.deltaTime));
            }
        }

        private void OnDestroy()
        {
            if (projectileTemplate != null)
                Destroy(projectileTemplate.gameObject);
        }
    }
}