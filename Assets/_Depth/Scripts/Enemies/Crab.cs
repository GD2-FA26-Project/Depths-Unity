using UnityEngine;

namespace Depths.Enemies
{
    public class Crab : Enemy
    {
        [Header("Wall crawl")]
        [SerializeField] private LayerMask wallLayer;
        [SerializeField] private float crawlSpeed = 3f;
        [SerializeField] private float stickDistance = 0.3f;
        [SerializeField] private float turnSpeed = 12f;
        [SerializeField] private float acquireRange = 3f;
        [SerializeField] private bool keepWallOnRight = true;

        [Header("Dash")]
        [SerializeField] private float dashCooldown = 5f;
        [SerializeField] private float dashWindupTime = 2f;
        [SerializeField] private float dashSpeed = 18f;
        [Tooltip("If no wall is hit in this time, the crab grabs the nearest wall instead.")]
        [SerializeField] private float dashMaxTime = 1.5f;

        private const float Skin = 0.02f;
        private const float CornerStepDegrees = 6f;
        private const int CornerSteps = 30;
        private const float MinLeapDot = 0.3f;   // how far "away from the wall" a leap must point
        private const float LeapReacquireRange = 8f;

        private enum State { Crawling, Windup, Leap }
        private State leapState = State.Crawling;

        private ContactFilter2D wallFilter;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[8];
        private Vector2 surfaceNormal = Vector2.up;
        private Vector2 dashHeading;
        private bool hasSurface;
        private float nextDashTime, windupEnd, leapEnd;

        protected override void Awake()
        {
            base.Awake();

            wallFilter = new ContactFilter2D { useTriggers = false };
            wallFilter.SetLayerMask(wallLayer);

            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.interpolation = RigidbodyInterpolation2D.None;

            nextDashTime = Time.time + dashCooldown;
        }

        protected override void IdleMovement()
        {
            body.linearVelocity = Vector2.zero;

            if (leapState == State.Leap) { Leap(Time.fixedDeltaTime); return; } // finish a leap in progress

            leapState = State.Crawling; // lost the target: abort any windup
            Crawl(Time.fixedDeltaTime);
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            body.linearVelocity = Vector2.zero;
            float dt = Time.fixedDeltaTime;

            switch (leapState)
            {
                // case State.Crawling:
                //     Crawl(dt);
                //     if (hasSurface && Time.time >= nextDashTime)
                //     {
                //         leapState = State.Windup;
                //         windupEnd = Time.time + dashWindupTime;
                //     }
                //     break;
                case State.Crawling:
                    Crawl(dt);
                    if (hasSurface && Time.time >= nextDashTime && HasLineOfSight(toSub))
                    {
                        leapState = State.Windup;
                        windupEnd = Time.time + dashWindupTime;
                    }
                    break;

                case State.Windup:
                    if (!HasLineOfSight(toSub))
                    {
                        leapState = State.Crawling;
                        break;
                    }
                    // Planted: keep aiming at the sub, but never into the wall we're standing on.
                    Vector2 dir = toSub.sqrMagnitude > 0.0001f ? toSub.normalized : surfaceNormal;
                    float away = Vector2.Dot(dir, surfaceNormal);
                    if (away < MinLeapDot)
                    {
                        dir = (dir - surfaceNormal * away + surfaceNormal * MinLeapDot).normalized;
                    }
                    dashHeading = dir;
                    Debug.DrawRay(body.position, dashHeading * 3f, Color.red);

                    if (Time.time >= windupEnd)
                    {
                        leapState = State.Leap;
                        leapEnd = Time.time + dashMaxTime;
                    }
                    break;

                case State.Leap:
                    Leap(dt);
                    break;
            }
        }

        private void Leap(float dt)
        {
            float dist = dashSpeed * dt;

            // Only walls facing against our travel count, which skips the wall we launched from.
            if (CastNearest(dashHeading, dist + Skin, out RaycastHit2D hit, opposingOnly: true))
            {
                body.position += dashHeading * Mathf.Max(0f, hit.distance - Skin);
                surfaceNormal = hit.normal;
                hasSurface = true;
                EndLeap();
                return;
            }

            body.position += dashHeading * dist;

            if (Time.time >= leapEnd)
            {
                AcquireSurface(LeapReacquireRange);
                EndLeap();
            }
        }

        // Back to crawling. Crawl's rotation step turns the crab upright on the new wall.
        private void EndLeap()
        {
            leapState = State.Crawling;
            nextDashTime = Time.time + dashCooldown;
        }

        private void Crawl(float dt)
        {
            if (!hasSurface && !AcquireSurface(acquireRange)) return;

            Vector2 heading = keepWallOnRight
                ? new Vector2(surfaceNormal.y, -surfaceNormal.x)
                : new Vector2(-surfaceNormal.y, surfaceNormal.x);
            float dist = crawlSpeed * dt;

            if (CastNearest(heading, dist + Skin, out RaycastHit2D ahead))
            {
                // Inner corner: move up to it and adopt the new wall.
                body.position += heading * Mathf.Max(0f, ahead.distance - Skin);
                surfaceNormal = ahead.normal;
            }
            else
            {
                body.position += heading * dist;

                if (CastNearest(-surfaceNormal, stickDistance, out RaycastHit2D stick))
                {
                    SnapTo(stick); // stay glued to curves and slopes
                }
                else
                {
                    // Outer corner: sweep the probe around until the wall is found again.
                    float sign = keepWallOnRight ? -1f : 1f;
                    Vector2 probe = -surfaceNormal;
                    bool wrapped = false;

                    for (int i = 0; i < CornerSteps && !wrapped; i++)
                    {
                        probe = Quaternion.Euler(0f, 0f, sign * CornerStepDegrees) * probe;
                        if (CastNearest(probe, stickDistance, out RaycastHit2D wrap))
                        {
                            SnapTo(wrap);
                            wrapped = true;
                        }
                    }

                    if (!wrapped) hasSurface = false; // lost the wall; reacquire next frame
                }
            }

            // Feet toward the wall.
            float target = Mathf.Atan2(surfaceNormal.y, surfaceNormal.x) * Mathf.Rad2Deg - 90f;
            body.MoveRotation(Mathf.LerpAngle(body.rotation, target, turnSpeed * dt));
        }

        private void SnapTo(RaycastHit2D hit)
        {
            body.position += -hit.normal * Mathf.Max(0f, hit.distance - Skin);
            surfaceNormal = hit.normal;
        }

        private bool CastNearest(Vector2 dir, float distance, out RaycastHit2D best, bool opposingOnly = false)
        {
            int n = body.Cast(dir, wallFilter, hits, distance);
            best = default;
            float min = float.MaxValue;
            bool found = false;

            for (int i = 0; i < n; i++)
            {
                if (opposingOnly && Vector2.Dot(hits[i].normal, dir) > -0.1f) continue;
                if (hits[i].distance < min)
                {
                    min = hits[i].distance;
                    best = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private bool AcquireSurface(float range)
        {
            Vector2[] dirs = { Vector2.down, Vector2.up, Vector2.left, Vector2.right };
            float min = float.MaxValue;
            hasSurface = false;

            foreach (Vector2 d in dirs)
            {
                if (CastNearest(d, range, out RaycastHit2D h) && h.distance < min)
                {
                    min = h.distance;
                    surfaceNormal = h.normal;
                    hasSurface = true;
                }
            }

            if (hasSurface) body.position += -surfaceNormal * Mathf.Max(0f, min - Skin);
            return hasSurface;
        }

        // True when no wall is between the crab and the sub.
        private bool HasLineOfSight(Vector2 toSub)
        {
            Vector2 from = body.position;
            return !Physics2D.Linecast(from, from + toSub, wallLayer);
        }
    }
}

