using UnityEngine;

namespace Depths.Enemies
{
    public class Crab : Enemy
    {
        [SerializeField] private LayerMask wallLayer;

        [Tooltip("How far past the collider edge to look for a wall.")]
        [SerializeField] private float distToCheckAhead = 0.5f;

        [Tooltip("Seconds between idle scuttle impulses.")]
        [SerializeField] private float inchInterval = 0.5f;

        [Tooltip("Velocity added on each idle impulse. With mass 1 this is units per second.")]
        [SerializeField] private float inchImpulse = 10f;

        [Tooltip("How quickly idle speed dies off between impulses, in units per second per second.")]
        [SerializeField] private float inchDrag = 10f;

        [Tooltip("If true, idle wall-following keeps the wall on the crab's right; otherwise on its left.")]
        [SerializeField] private bool keepWallOnRight = true;

        [Tooltip("The time between each dash")]
        [SerializeField] private float dashCooldown = 5f;

        [Tooltip("The time between starting the dash and moving")]
        [SerializeField] private float dashWindupTime = 2f;

        [Tooltip("How long the dash itself lasts, in seconds.")]
        [SerializeField] private float dashDuration = 0.35f;

        [Tooltip("Speed during the dash, in units per second.")]
        [SerializeField] private float dashSpeed = 18f;

        private const float FacingDot = 0.35f;
        private const float WrapCooldown = 0.35f;

        private Vector2 currDirection = Vector2.right;
        private Vector2 dashHeading = Vector2.right;
        private float bodyRadius;
        private float inchTimer;
        private float wrapCooldown;
        private bool huggingWall;
        private bool hadSideContact;

        private float currWindupTime;
        private float currDashTime;
        private float currCooldownTime;

        private enum DashState
        {
            windup,
            dash,
            cooldown
        }

        private DashState currState = DashState.windup;


        protected override void Awake()
        {
            base.Awake();

            currWindupTime = dashWindupTime;
            currCooldownTime = dashCooldown;

            CircleCollider2D circle = body.GetComponent<CircleCollider2D>();
            bodyRadius = circle != null ? circle.radius : 0.5f;
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            float step = Time.fixedDeltaTime;
            Vector2 toSubDir = toSub.sqrMagnitude > 0.0001f ? toSub.normalized : currDirection;

            if (currState == DashState.windup)
            {
                // Plant, keep aiming at the sub, then lock that heading for the dash.
                body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, Vector2.zero, inchDrag * step);
                currDirection = toSubDir;

                currWindupTime -= step;
                if (currWindupTime <= 0f)
                {
                    dashHeading = currDirection;
                    currDashTime = dashDuration;
                    currState = DashState.dash;
                }
            }
            else if (currState == DashState.dash)
            {
                body.linearVelocity = dashHeading * dashSpeed;

                currDashTime -= step;
                if (currDashTime <= 0f)
                {
                    currCooldownTime = dashCooldown;
                    currState = DashState.cooldown;
                }
            }
            else
            {
                body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, Vector2.zero, inchDrag * step);

                currCooldownTime -= step;
                if (currCooldownTime <= 0f)
                {
                    currWindupTime = dashWindupTime;
                    currState = DashState.windup;
                }
            }
        }

        protected override void IdleMovement()
        {
            // sets default direction
            if (currDirection.sqrMagnitude < 0.0001f)
            {
                currDirection = Vector2.right;
            }

            FollowWalls();

            float step = Time.fixedDeltaTime;
            wrapCooldown = Mathf.Max(0f, wrapCooldown - step);
            body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, Vector2.zero, inchDrag * step);

            inchTimer -= step;
            if (inchTimer <= 0f)
            {
                if (!DirectionIsOpen(currDirection))
                {
                    currDirection = EscapeDirection(currDirection);
                }

                inchTimer = inchInterval;
                body.AddForce(currDirection * inchImpulse, ForceMode2D.Impulse);
            }
        }

        // Stay on a wall and wrap around its corners instead of reversing at the end of a long face.
        private void FollowWalls()
        {
            Vector2 forward = currDirection;
            Vector2 side = keepWallOnRight
                ? new Vector2(forward.y, -forward.x)
                : new Vector2(-forward.y, forward.x);

            bool wallAhead = TryProbe(forward, out RaycastHit2D aheadHit);
            bool wallBeside = TryProbe(side, out _);

            if (wallBeside)
            {
                hadSideContact = true;
            }

            if (wallAhead)
            {
                huggingWall = true;
                currDirection = DirectionOutOfCorner(forward, TangentAlongWall(aheadHit.normal, forward));
                SlideOffWall(aheadHit.normal);
            }
            else if (huggingWall && hadSideContact && !wallBeside && wrapCooldown <= 0f)
            {
                // Outer corner: only wrap after we were actually beside a wall. Hitting the
                // floor on a diagonal is "ahead", not a corner, and must not turn us into it.
                currDirection = side;
                hadSideContact = false;
            }
            else
            {
                huggingWall = wallBeside;
                if (!wallBeside)
                {
                    hadSideContact = false;
                }
            }

            if (currDirection.sqrMagnitude > 0.0001f)
            {
                currDirection.Normalize();
            }
        }

        // If the cubby is about as wide as the crab, along-wall is blocked too: back out
        // instead of turning into the other face.
        private Vector2 DirectionOutOfCorner(Vector2 heading, Vector2 alongWall)
        {
            if (DirectionIsOpen(alongWall))
            {
                return alongWall;
            }

            Vector2 otherWay = -alongWall;
            if (DirectionIsOpen(otherWay))
            {
                return otherWay;
            }

            Vector2 backOut = EscapeDirection(heading);
            huggingWall = false;
            hadSideContact = false;
            wrapCooldown = WrapCooldown;
            return backOut;
        }

        private Vector2 EscapeDirection(Vector2 heading)
        {
            Vector2 left = new Vector2(-heading.y, heading.x);
            Vector2 right = -left;
            Vector2[] options = { heading, left, right, -heading };

            Vector2 best = -heading;
            float bestClearance = -1f;
            for (int i = 0; i < options.Length; i++)
            {
                float clearance = LookDistance(options[i]);
                if (i == 3)
                {
                    clearance -= 0.1f;
                }

                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    best = options[i];
                }
            }

            return best;
        }

        private bool DirectionIsOpen(Vector2 direction)
        {
            return LookDistance(direction) > bodyRadius + 0.15f;
        }

        private float LookDistance(Vector2 direction)
        {
            RaycastHit2D hit = Physics2D.Raycast(
                body.position, direction, bodyRadius + distToCheckAhead + 1f, wallLayer);
            if (hit.collider == null)
            {
                return bodyRadius + distToCheckAhead + 1f;
            }

            return hit.distance;
        }

        // Slide along the wall in the direction closest to how we are already moving, so an
        // inverted floor normal cannot send us back the way we came.
        private Vector2 TangentAlongWall(Vector2 normal, Vector2 heading)
        {
            Vector2 preferred = keepWallOnRight
                ? new Vector2(normal.y, -normal.x)
                : new Vector2(-normal.y, normal.x);

            if (Vector2.Dot(preferred, heading) < 0f)
            {
                preferred = -preferred;
            }

            return preferred;
        }

        private void SlideOffWall(Vector2 normal)
        {
            float intoWall = Vector2.Dot(body.linearVelocity, -normal);
            if (intoWall > 0f)
            {
                body.linearVelocity += normal * intoWall;
            }
        }

        // CircleCast from the center so the probe cannot start inside the floor. Ignore grazes
        // and back-faces; only a wall we are actually facing counts.
        private bool TryProbe(Vector2 direction, out RaycastHit2D hit)
        {
            float radius = bodyRadius * 0.9f;
            hit = Physics2D.CircleCast(body.position, radius, direction, distToCheckAhead, wallLayer);

            bool facingWall = hit.collider != null && Vector2.Dot(hit.normal, -direction) >= FacingDot;
            Debug.DrawRay(body.position, direction * (radius + distToCheckAhead),
                facingWall ? Color.red : Color.green);

            if (!facingWall)
            {
                hit = default;
                return false;
            }

            return true;
        }
    }
}
