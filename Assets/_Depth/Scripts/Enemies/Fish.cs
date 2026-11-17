
using Depths.Core;
using UnityEngine;

namespace Depths.Enemies
{
    public class Fish : Enemy
    {
        [Header("Fish Movement")]
        [SerializeField] private float swimSpeed = 2f;
        [SerializeField] private float directionChangeInterval = 3f;
        [SerializeField] private float turnSpeed = 3f;

        private Vector2 swimDirection;
        private float directionChangeTimer;

        protected override void Awake()
        {
            base.Awake();

            PickRandomDirection();
        }

        protected override void FixedUpdate()
        {
            // Let the base class handle stun and fleeing.
            base.FixedUpdate();
        }

        // Fish swim around instead of standing still.
        protected override void IdleMovement()
        {
            SwimAround();
        }

        // Fish should never chase the submarine.
        protected override void ChaseMovement(Vector2 toSub)
        {
            SwimAround();
        }

        // Fish swim away if their core is extracted.
        protected override void FleeMovement(Vector2 direction)
        {
            MoveToward(direction * swimSpeed * 1.5f);
        }

        private void SwimAround()
        {
            //Dont move until the game starts
            if (GameFlow.Current == null ||
                 GameFlow.Current.GetPhase() != GamePhase.Diving ||
                  GameFlow.Current.IsPaused())
            {
                return;
            }

            directionChangeTimer -= Time.fixedDeltaTime;

            if (directionChangeTimer <= 0f)
            {
                PickRandomDirection();
            }

            Vector2 wantedVelocity = swimDirection * swimSpeed;

            MoveToward(wantedVelocity);

            // Rotate the fish to face its swimming direction.
            if (swimDirection.sqrMagnitude > 0.01f)
            {
                float targetAngle = Mathf.Atan2(
                    swimDirection.y,
                    swimDirection.x
                ) * Mathf.Rad2Deg;

                Quaternion targetRotation = Quaternion.Euler(0, 0, targetAngle);

                body.rotation = Mathf.LerpAngle(
                    body.rotation,
                    targetAngle,
                    turnSpeed * Time.fixedDeltaTime
                );
            }
        }

        private void PickRandomDirection()
        {
            swimDirection = Random.insideUnitCircle.normalized;

            directionChangeTimer = Random.Range(
                directionChangeInterval * 0.5f,
                directionChangeInterval * 1.5f
            );
        }
    }
}
