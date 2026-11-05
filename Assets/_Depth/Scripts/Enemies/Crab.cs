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

        private Vector2 currDirection = Vector2.right;
        private float bodyRadius;
        private float inchTimer;
        private bool huggingWall;

        protected override void Awake()
        {
            base.Awake();

            CircleCollider2D circle = body.GetComponent<CircleCollider2D>();
            bodyRadius = circle != null ? circle.radius : 0.5f;
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            base.ChaseMovement(toSub);
        }

        protected override void IdleMovement()
        {
            if (currDirection.sqrMagnitude < 0.0001f)
            {
                currDirection = Vector2.right;
            }

            FollowWalls();

            float step = Time.fixedDeltaTime;
            body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, Vector2.zero, inchDrag * step);

            inchTimer -= step;
            if (inchTimer <= 0f)
            {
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

            if (wallAhead)
            {
                Vector2 n = aheadHit.normal;
                currDirection = keepWallOnRight
                    ? new Vector2(n.y, -n.x)
                    : new Vector2(-n.y, n.x);
                huggingWall = true;

                // Kill the leftover speed into the wall so the next impulse slides along it.
                float intoWall = Vector2.Dot(body.linearVelocity, -n);
                if (intoWall > 0f)
                {
                    body.linearVelocity += n * intoWall;
                }
            }
            else if (huggingWall && !wallBeside)
            {
                currDirection = side;
            }
            else
            {
                huggingWall = wallBeside;
            }

            if (currDirection.sqrMagnitude > 0.0001f)
            {
                currDirection.Normalize();
            }
        }

        private bool TryProbe(Vector2 direction, out RaycastHit2D hit)
        {
            Vector2 origin = body.position + direction * bodyRadius;
            hit = Physics2D.Raycast(origin, direction, distToCheckAhead, wallLayer);

            Debug.DrawRay(origin, direction * distToCheckAhead, hit.collider != null ? Color.red : Color.green);

            return hit.collider != null;
        }
    }
}
