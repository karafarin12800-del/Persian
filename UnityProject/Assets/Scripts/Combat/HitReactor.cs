using System.Collections;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Natural hit reaction without physics bodies: a short stagger + knockback when an
    /// enemy is shot, and a controlled, grounded fall onto its back when it dies.
    /// Movement is simulated kinematically with ray checks, so it never pushes bodies through walls and costs
    /// almost nothing on mobile. Attach with HitReactor.Ensure(gameObject).
    /// EnemyChase may check IsStaggered to pause its own movement for a moment.
    /// </summary>
    public sealed class HitReactor : MonoBehaviour
    {
        public const float SettleSeconds = 1.25f;

        private static readonly RaycastHit[] hitBuffer = new RaycastHit[10];

        private Vector3 knockVelocity;
        private float staggerUntil;
        private bool dying;
        private float deathGroundY;
        private Renderer[] deathRenderers;
        private Vector3 deathPivot;
        private const float DeathBodyGroundClearance = 0.018f;

        private void KeepDeathBodyAboveGround()
        {
            if (!dying || deathRenderers == null || deathRenderers.Length == 0)
                return;

            float lowestVisiblePoint = float.PositiveInfinity;
            Bounds combinedBounds = new Bounds();
            bool hasBounds = false;
            for (int i = 0; i < deathRenderers.Length; i++)
            {
                Renderer renderer = deathRenderers[i];
                if (renderer == null || !renderer.enabled ||
                    !renderer.gameObject.activeInHierarchy)
                    continue;

                Bounds bounds = renderer.bounds;
                if (bounds.size.sqrMagnitude <= 0.0001f)
                    continue;
                if (!hasBounds) { combinedBounds = bounds; hasBounds = true; }
                else combinedBounds.Encapsulate(bounds);
                lowestVisiblePoint = Mathf.Min(lowestVisiblePoint, bounds.min.y);
            }

            if (!hasBounds || float.IsInfinity(lowestVisiblePoint))
                return;

            // Re-sample the support surface under the lying body. The correction
            // is signed: the old positive-only lift made a horizontal corpse hover.
            Vector3 rayOrigin = combinedBounds.center + Vector3.up * 3f;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit groundHit,
                    18f, ~0, QueryTriggerInteraction.Ignore))
                deathGroundY = groundHit.point.y;

            float correction = deathGroundY + DeathBodyGroundClearance - lowestVisiblePoint;
            if (Mathf.Abs(correction) > 0.001f)
                transform.position += Vector3.up * correction;
        }

        public bool IsStaggered
        {
            get { return Time.time < staggerUntil; }
        }

        public bool IsDying
        {
            get { return dying; }
        }

        public static HitReactor Ensure(GameObject target)
        {
            if (target == null) return null;
            HitReactor reactor = target.GetComponent<HitReactor>();
            if (reactor == null) reactor = target.AddComponent<HitReactor>();
            return reactor;
        }

        // ------------------------------------------------------------------ one-call facade

        /// <summary>
        /// Call from TargetHealth.ApplyDamage for every non-lethal hit.
        /// attackerPosition may be Vector3.zero when unknown (a random direction is used).
        /// weaponName is optional (WeaponKind.ToString()); heavier weapons push harder.
        /// </summary>
        public static void NotifyDamaged(GameObject target, Vector3 attackerPosition, float damage, string weaponName)
        {
            if (target == null) return;
            Vector3 center = CenterOf(target);
            Vector3 direction = DirectionFrom(attackerPosition, target.transform.position);
            BloodStyle style = BloodFX.StyleFor(target.name);
            if (BloodFX.Level > 0) BloodFX.Hit(center, direction, damage, style);
            if (target.GetComponent<PlayerController>() != null) return;   // never shove the player
            if (style == BloodStyle.Scorch) return;                         // hovercraft are not pushed
            float force = ForceForWeapon(weaponName) * Mathf.Clamp(0.7f + damage * 0.01f, 0.7f, 1.8f);
            Ensure(target).Stagger(direction, force);
        }

        /// <summary>
        /// Call when the target dies. Returns how many seconds the body needs to settle;
        /// destroy the object after at least that long (plus whatever fade you already use).
        /// </summary>
        public static float NotifyKilled(GameObject target, Vector3 attackerPosition, float damage,
            string weaponName, bool explosive)
        {
            if (target == null) return 0f;
            Vector3 center = CenterOf(target);
            Vector3 direction = DirectionFrom(attackerPosition, target.transform.position);
            float force = ForceForWeapon(weaponName) * Mathf.Clamp(0.8f + damage * 0.012f, 0.8f, 2.0f);
            if (explosive) force = Mathf.Max(force, 6.5f);
            BloodStyle style = BloodFX.StyleFor(target.name);
            if (BloodFX.Level > 0) BloodFX.Death(center, direction, force, style);
            if (target.GetComponent<PlayerController>() != null) return 0f;
            if (style == BloodStyle.Scorch) return 0f;                      // hovercraft keep their own wreck logic
            return Ensure(target).PlayDeath(direction, force);
        }

        public static float ForceForWeapon(string weaponName)
        {
            switch (ModelLibrary.KindFromName(weaponName))
            {
                case ModelKind.Pistol: return 1.4f;
                case ModelKind.AssaultRifle: return 2.0f;
                case ModelKind.HeavyMachineGun: return 2.8f;
                case ModelKind.Axe: return 3.4f;
                case ModelKind.VoidRifle: return 2.6f;
                case ModelKind.AlienSword: return 3.8f;
                default: return 1.8f;
            }
        }

        private static Vector3 CenterOf(GameObject target)
        {
            Collider collider = target.GetComponent<Collider>();
            if (collider != null) return collider.bounds.center;
            return target.transform.position + Vector3.up * 0.9f;
        }

        private static Vector3 DirectionFrom(Vector3 attackerPosition, Vector3 targetPosition)
        {
            Vector3 direction = targetPosition - attackerPosition;
            direction.y = 0f;
            if (attackerPosition == Vector3.zero || direction.sqrMagnitude < 0.0001f)
            {
                float a = Random.Range(0f, 6.2831853f);
                return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }
            return direction.normalized;
        }

        // ------------------------------------------------------------------ stagger

        public void Stagger(Vector3 direction, float force)
        {
            if (dying) return;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            knockVelocity += direction.normalized * force;
            if (knockVelocity.magnitude > 5f) knockVelocity = knockVelocity.normalized * 5f;
            staggerUntil = Mathf.Max(staggerUntil, Time.time + Mathf.Clamp(force * 0.045f, 0.06f, 0.18f));
        }

        private void LateUpdate()
        {
            // Apply stagger movement first, then clamp the visible death-body bounds
            // so the final transform for this frame cannot leave the body below terrain.
            if (!dying)
            {
                if (knockVelocity.sqrMagnitude < 0.0009f)
                {
                    knockVelocity = Vector3.zero;
                }
                else
                {
                    float dt = Time.deltaTime;
                    if (dt > 0f)
                    {
                        Vector3 allowed;
                        if (TryStep(knockVelocity * dt, out allowed))
                            transform.position += allowed;
                        else
                            knockVelocity = Vector3.zero;
                        knockVelocity *= Mathf.Exp(-9f * dt);
                    }
                }
            }

            KeepDeathBodyAboveGround();
        }

        // ------------------------------------------------------------------ death launch

        /// <summary>Starts the launched fall. Returns the settle time in seconds.</summary>
        public float PlayDeath(Vector3 direction, float force)
        {
            if (dying) return SettleSeconds;
            dying = true;
            deathRenderers = GetComponentsInChildren<Renderer>(true);

            Bounds bodyBounds = new Bounds();
            bool hasBounds = false;
            for (int i = 0; i < deathRenderers.Length; i++)
            {
                Renderer renderer = deathRenderers[i];
                if (renderer == null || !renderer.enabled ||
                    !renderer.gameObject.activeInHierarchy ||
                    renderer.bounds.size.sqrMagnitude <= 0.0001f)
                    continue;
                if (!hasBounds) { bodyBounds = renderer.bounds; hasBounds = true; }
                else bodyBounds.Encapsulate(renderer.bounds);
            }

            deathPivot = hasBounds
                ? bodyBounds.center
                : transform.position + Vector3.up * 0.9f;
            deathGroundY = transform.position.y;
            if (Physics.Raycast(deathPivot + Vector3.up * 3f, Vector3.down,
                    out RaycastHit groundHit, 18f, ~0, QueryTriggerInteraction.Ignore))
                deathGroundY = groundHit.point.y;

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
            {
                float a = Random.Range(0f, 6.2831853f);
                direction = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }

            StartCoroutine(DeathRoutine(direction.normalized, Mathf.Clamp(force, 1.5f, 9f)));
            return SettleSeconds;
        }

        private IEnumerator DeathRoutine(Vector3 dir, float force)
        {
            Transform body = transform;
            Quaternion startRotation = body.rotation;
            Vector3 pivotOffset = Quaternion.Inverse(startRotation) * (deathPivot - body.position);

            // Point the character's forward axis upward so it lands face-up, with
            // its back on the terrain. There is deliberately no ballistic launch,
            // vertical velocity or bounce.
            Vector3 facing = startRotation * Vector3.forward;
            if (facing.sqrMagnitude < 0.0001f)
                facing = Vector3.forward;
            Quaternion faceUpDelta = Quaternion.FromToRotation(facing.normalized, Vector3.up);
            Quaternion targetRotation = faceUpDelta * startRotation;

            float slideDistance = Mathf.Clamp(force * 0.012f, 0.035f, 0.16f);
            const float fallDuration = 0.62f;
            float elapsed = 0f;

            while (elapsed < fallDuration && body != null)
            {
                float dt = Time.deltaTime;
                if (dt <= 0f)
                {
                    yield return null;
                    continue;
                }

                elapsed += dt;
                float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / fallDuration));
                body.rotation = Quaternion.Slerp(startRotation, targetRotation, progress);
                Vector3 rotatedPivotOffset = body.rotation * pivotOffset;
                body.position = deathPivot - rotatedPivotOffset + dir * (slideDistance * progress);

                // Re-align after animation/rotation using the renderer bounds, allowing
                // the root to move downward as well as upward until the body rests flat.
                KeepDeathBodyAboveGround();
                yield return null;
            }

            if (body == null)
                yield break;

            body.rotation = targetRotation;
            body.position = deathPivot - (targetRotation * pivotOffset) + dir * slideDistance;
            KeepDeathBodyAboveGround();

            // Leave the supine body visible briefly so the impact reads clearly.
            yield return new WaitForSeconds(0.55f);
        }

        // ------------------------------------------------------------------ collision check

        private bool TryStep(Vector3 step, out Vector3 allowed)
        {
            allowed = step;
            float distance = step.magnitude;
            if (distance < 0.0001f) return true;

            Vector3 origin = transform.position + Vector3.up * 0.5f;
            int count = Physics.RaycastNonAlloc(origin, step / distance, hitBuffer, distance + 0.35f,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = hitBuffer[i].collider;
                if (collider == null) continue;
                if (collider.transform.IsChildOf(transform)) continue;
                if (hitBuffer[i].normal.y > 0.6f) continue;
                if (collider.GetComponentInParent<TargetHealth>() != null) continue;
                if (collider.GetComponentInParent<PlayerController>() != null) continue;
                allowed = Vector3.zero;
                return false;
            }
            return true;
        }
    }
}
