using UnityEngine;

namespace Depths.Enemies
{
    public class Crab : Enemy
    {
        [SerializeField] private LayerMask wallLayer;

        [Tooltip("How far past the collider edge to look for a wall.")]
        [SerializeField] private float distToCheckAhead = 1f;

        private Vector2 currDirection = Vector2.right;
        private float bodyRadius;

        protected override void Awake()
        {
            base.Awake();

            CircleCollider2D circle = body.GetComponent<CircleCollider2D>();
            bodyRadius = circle != null ? circle.radius : 0.5f;
        }

        protected override void IdleMovement()
        {
            if (currDirection.sqrMagnitude < 0.0001f)
            {
                currDirection = Vector2.right;
            }

            // Turn first, then move. A ray from the center starts inside the crab and can miss walls.
            if (WallAhead(currDirection))
            {
                currDirection = -currDirection;
            }

            // Idle should crawl at a steady speed. MoveToward eases in with data.acceleration.
            body.linearVelocity = currDirection * data.moveSpeed;
        }

        private bool WallAhead(Vector2 direction)
        {
            Vector2 origin = body.position + direction * bodyRadius;
            RaycastHit2D hit = Physics2D.Raycast(origin, direction, distToCheckAhead, wallLayer);

            Debug.DrawRay(origin, direction * distToCheckAhead, hit.collider != null ? Color.red : Color.green);

            return hit.collider != null;
        }
    }
}
