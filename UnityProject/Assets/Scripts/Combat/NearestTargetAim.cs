using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    public sealed class NearestTargetAim : MonoBehaviour
    {
        [SerializeField] private float range = 70f;
        [SerializeField] private LayerMask targetMask = ~0;
        [SerializeField] private WeaponController weapon;
        [SerializeField] private float autoFireInterval = 0.20f;
        [SerializeField] private bool autoFire;
        [SerializeField] private float targetRefreshInterval = 0.16f;

        public enum AimHeightMode { Low = 0, Body = 1, High = 2 }
        public AimHeightMode CurrentAimHeightMode { get; private set; } = AimHeightMode.Body;
        public string AimHeightLabel => CurrentAimHeightMode == AimHeightMode.Low ? "LOW"
            : CurrentAimHeightMode == AimHeightMode.High ? "HIGH" : "BODY";

        private float nextFire;
        private float nextTargetRefresh;
        private static readonly Collider[] OverlapBuffer = new Collider[256];
        private static readonly TargetHealth[] CandidateBuffer = new TargetHealth[128];
        private static readonly float[] CandidateDistanceBuffer = new float[128];

        public TargetHealth CurrentTarget { get; private set; }
        public TargetHealth NearestNearbyTarget { get; private set; }

        private void Awake()
        {
            if (weapon == null)
                weapon = GetComponent<WeaponController>();
        }

        private void Update()
        {
            // Target discovery is intentionally throttled and uses reusable buffers.
            // The old per-frame OverlapSphere allocated arrays and raycast every
            // candidate; with 80+ Stage 3 hostiles this could stall mobile devices.
            if (Time.time >= nextTargetRefresh)
            {
                nextTargetRefresh = Time.time + Mathf.Clamp(targetRefreshInterval, 0.08f, 0.5f);
                CurrentTarget = FindNearestTarget();
            }

            if (!autoFire || Time.time < nextFire || CurrentTarget == null)
                return;

            if (FireAt(GetAimPoint(CurrentTarget)))
                nextFire = Time.time + autoFireInterval;
        }

        public bool FireAt(Vector3 targetPosition)
        {
            if (weapon == null || Time.time < nextFire)
                return false;

            Vector3 origin = weapon.Muzzle.position;
            Vector3 direction = targetPosition - origin;

            if (direction.sqrMagnitude < 0.001f || !IsPathClear(origin, targetPosition))
                return false;

            if (!weapon.TryFireDirection(direction.normalized))
                return false;

            nextFire = Time.time + autoFireInterval;
            return true;
        }

        public bool FireForward(Vector3 forward)
        {
            if (weapon == null || Time.time < nextFire)
                return false;

            if (forward.sqrMagnitude < 0.001f || !weapon.TryFireDirection(forward.normalized))
                return false;

            nextFire = Time.time + autoFireInterval;
            return true;
        }


        public void CycleAimHeightMode()
        {
            CurrentAimHeightMode = (AimHeightMode)(((int)CurrentAimHeightMode + 1) % 3);
            StartupCheckpoint.Set("AimHeightMode_" + AimHeightLabel);
        }

        public Vector3 GetAimPoint(TargetHealth target)
        {
            if (target == null)
                return transform.position + Vector3.up * 0.75f;

            Bounds bounds = new Bounds(target.transform.position + Vector3.up * 0.75f,
                new Vector3(0.35f, 1.5f, 0.35f));
            Collider bodyCollider = target.GetComponent<Collider>();
            if (bodyCollider == null || bodyCollider.isTrigger || !bodyCollider.enabled)
                bodyCollider = target.GetComponentInChildren<Collider>();
            if (bodyCollider != null && bodyCollider.enabled && !bodyCollider.isTrigger)
                bounds = bodyCollider.bounds;
            else
            {
                Renderer bodyRenderer = target.GetComponentInChildren<Renderer>();
                if (bodyRenderer != null && bodyRenderer.enabled)
                    bounds = bodyRenderer.bounds;
            }

            float verticalOffset = CurrentAimHeightMode == AimHeightMode.Low
                ? -bounds.extents.y * 0.34f
                : (CurrentAimHeightMode == AimHeightMode.High ? bounds.extents.y * 0.34f : 0f);
            float minY = bounds.min.y + Mathf.Min(0.06f, bounds.extents.y * 0.12f);
            float maxY = bounds.max.y - Mathf.Min(0.06f, bounds.extents.y * 0.12f);
            float y = Mathf.Clamp(bounds.center.y + verticalOffset, minY, maxY);
            return new Vector3(bounds.center.x, y, bounds.center.z);
        }

        private TargetHealth FindNearestTarget()
        {
            float activeRange = weapon != null ? Mathf.Min(range, weapon.EffectiveRange) : range;
            int overlapCount = Physics.OverlapSphereNonAlloc(
                transform.position, activeRange, OverlapBuffer, targetMask, QueryTriggerInteraction.Ignore);

            int candidateCount = 0;
            Vector3 selfPosition = transform.position;

            // Build a unique, distance-ordered list without allocating a List or LINQ iterator.
            for (int i = 0; i < overlapCount; i++)
            {
                Collider hit = OverlapBuffer[i];
                if (hit == null)
                    continue;

                TargetHealth candidate = hit.GetComponentInParent<TargetHealth>();
                if (candidate == null || !candidate.isActiveAndEnabled ||
                    candidate.CurrentHealth <= 0 ||
                    candidate.GetComponentInParent<EnemyChase>() == null)
                    continue;

                bool duplicate = false;
                for (int j = 0; j < candidateCount; j++)
                {
                    if (CandidateBuffer[j] == candidate)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate || candidateCount >= CandidateBuffer.Length)
                    continue;

                float sqrDistance = (candidate.transform.position - selfPosition).sqrMagnitude;
                int insertAt = candidateCount;
                while (insertAt > 0 && CandidateDistanceBuffer[insertAt - 1] > sqrDistance)
                {
                    CandidateBuffer[insertAt] = CandidateBuffer[insertAt - 1];
                    CandidateDistanceBuffer[insertAt] = CandidateDistanceBuffer[insertAt - 1];
                    insertAt--;
                }
                CandidateBuffer[insertAt] = candidate;
                CandidateDistanceBuffer[insertAt] = sqrDistance;
                candidateCount++;
            }

            // Keep the nearest living enemy separately from the unobstructed firing
            // target. Player facing can track the closest nearby opponent around cover,
            // while the existing fire path still requires a clear line of sight.
            NearestNearbyTarget = candidateCount > 0 ? CandidateBuffer[0] : null;

            Vector3 origin = weapon != null ? weapon.Muzzle.position : selfPosition + Vector3.up;
            for (int i = 0; i < candidateCount; i++)
            {
                TargetHealth candidate = CandidateBuffer[i];
                if (candidate != null && candidate.CurrentHealth > 0 &&
                    IsPathClear(origin, GetAimPoint(candidate), candidate))
                {
                    ClearCandidateBuffer(candidateCount);
                    return candidate;
                }
            }

            ClearCandidateBuffer(candidateCount);
            return null;
        }

        private static void ClearCandidateBuffer(int count)
        {
            for (int i = 0; i < count; i++)
            {
                CandidateBuffer[i] = null;
                CandidateDistanceBuffer[i] = 0f;
            }
        }

        private static bool IsPathClear(
            Vector3 origin,
            Vector3 targetPoint,
            TargetHealth expectedTarget = null)
        {
            Vector3 direction = targetPoint - origin;
            float distance = direction.magnitude;

            if (distance <= 0.01f)
                return false;

            // Require a solid hit before the endpoint. If the ray hits a wall,
            // tree collider, parked vehicle or any other object first, the target
            // is hidden. "No hit" is not treated as visibility.
            if (!Physics.Raycast(origin, direction / distance, out RaycastHit hit, distance,
                ~0, QueryTriggerInteraction.Ignore))
                return false;

            TargetHealth hitTarget = hit.collider.GetComponentInParent<TargetHealth>();
            if (hitTarget == null || hitTarget.CurrentHealth <= 0 ||
                hitTarget.GetComponentInParent<EnemyChase>() == null)
                return false;

            return expectedTarget == null || hitTarget == expectedTarget;
        }
    }
}
