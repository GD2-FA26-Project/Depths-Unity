
using Depths.Core;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// A fish that only swims sideways: left and right, never up or down. It never chases the sub.
    ///   - Patrol: it swims one way for Turn Interval seconds, then turns back, again and again.
    ///   - Walls:  if it swims into a wall (Walls layer) before the time is up, it turns back right away,
    ///             and the timer starts again from there.
    ///   - Fleeing (after its core is extracted): swims sideways away from the sub, faster.
    /// It faces the way it swims by mirroring the whole fish, so the art should face RIGHT in the prefab.
    /// </summary>
    public class Fish : Enemy
    {
        [Header("Fish Movement")]
        [SerializeField] private float swimSpeed = 2f;

        [Tooltip("Seconds the fish swims one way before it turns back.")]
        [SerializeField] private float turnInterval = 3f;

        [Tooltip("Ticked = starts swimming right. Unticked = starts swimming left.")]
        [SerializeField] private bool startSwimmingRight = true;

        // How much the fleeing fish is faster than its normal swim.
        private const float FleeSpeedFactor = 1.5f;

        // 1 = swimming right, -1 = swimming left.
        private int swimDirection;
        private float turnTimer;

        private int wallLayer;
        private StunMeterBar stunMeterBar; // kept the right way round when the fish mirrors

        protected override void Awake()
        {
            base.Awake();

            wallLayer = LayerMask.NameToLayer("Walls");
            stunMeterBar = GetComponentInChildren<StunMeterBar>(true);

            swimDirection = startSwimmingRight ? 1 : -1;
            turnTimer = turnInterval;
            FaceSwimDirection();
        }

        // Fish swim back and forth instead of standing still.
        protected override void IdleMovement()
        {
            SwimBackAndForth();
        }

        // Fish never chase the submarine.
        protected override void ChaseMovement(Vector2 toSub)
        {
            SwimBackAndForth();
        }

        // Fish swim sideways away from the sub once their core is extracted.
        protected override void FleeMovement(Vector2 direction)
        {
            if (direction.x != 0f)
            {
                swimDirection = direction.x > 0f ? 1 : -1;
                FaceSwimDirection();
            }

            MoveToward(new Vector2(swimDirection * swimSpeed * FleeSpeedFactor, 0f));
        }

        // After biting the sub the fish bounces back sideways only.
        protected override void RecoilAfterAttack(Vector2 pushDirection)
        {
            float away = pushDirection.x > 0f ? -1f : 1f;
            body.linearVelocity = new Vector2(away * swimSpeed, 0f);
        }

        // Swimming into a wall turns the fish back early.
        private void OnCollisionEnter2D(Collision2D collision)
        {
            TurnIfWallAhead(collision);
        }

        // Also checked while touching, in case it was already against a wall when it turned toward it.
        private void OnCollisionStay2D(Collision2D collision)
        {
            TurnIfWallAhead(collision);
        }

        private void SwimBackAndForth()
        {
            // Don't move until the dive starts.
            if (GameFlow.Current == null ||
                GameFlow.Current.GetPhase() != GamePhase.Diving ||
                GameFlow.Current.IsPaused())
            {
                return;
            }

            turnTimer -= Time.fixedDeltaTime;
            if (turnTimer <= 0f)
            {
                TurnAround();
            }

            // Wanted vertical speed is 0, so any up/down push from a hit eases away.
            MoveToward(new Vector2(swimDirection * swimSpeed, 0f));
        }

        // Turns back only if the wall is in front of the fish (not above, below or behind it).
        private void TurnIfWallAhead(Collision2D collision)
        {
            if (collision.gameObject.layer != wallLayer || IsFleeing())
            {
                return;
            }

            for (int i = 0; i < collision.contactCount; i++)
            {
                // The normal points from the wall toward the fish: against the swim direction = wall ahead.
                float normalX = collision.GetContact(i).normal.x;
                if (normalX * swimDirection < -0.5f)
                {
                    TurnAround();
                    return;
                }
            }
        }

        private void TurnAround()
        {
            swimDirection = -swimDirection;
            turnTimer = turnInterval;
            FaceSwimDirection();
        }

        // Mirrors the whole fish (art, collider and core together) to face the way it swims.
        // The stun bar is mirrored back, so it still fills left to right.
        private void FaceSwimDirection()
        {
            Vector3 scale = transform.localScale;
            scale.x = Mathf.Abs(scale.x) * swimDirection;
            transform.localScale = scale;

            if (stunMeterBar != null)
            {
                Vector3 barScale = stunMeterBar.transform.localScale;
                barScale.x = Mathf.Abs(barScale.x) * swimDirection;
                stunMeterBar.transform.localScale = barScale;
            }
        }
    }
}
