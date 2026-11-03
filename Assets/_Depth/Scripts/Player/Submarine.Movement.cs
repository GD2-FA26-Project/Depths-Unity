using UnityEngine;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Movement: WASD with a heavy underwater feel (speeds up gradually, drifts after you let go).
    // Horizontal (propeller) and vertical (ballast) are tuned separately, in the Inspector.
    // The keys come from GetSteering() (Submarine.cs): the player's WASD, or the auto steering.
    // Dodge: Space adds a burst of speed in the held direction, on a cooldown.
    // While a claw shot is committed (aimed, or flying and not latched yet: IsClawShotCommitted in
    // Submarine.Weapons.cs), the sub only reaches aimingSpeedFactor of its top speed, and can't dodge.
    public partial class Submarine
    {
        /// <summary>
        /// How fast and in which direction the sub is moving right now.
        /// Enemies use it to predict where the sub is going (e.g. the worm cutting off its path).
        ///
        /// Example:  Vector2 soon = sub.transform.position + (Vector3)(sub.GetVelocity() * 1f);
        /// </summary>
        /// <returns>Velocity in units per second. (0, 0) when standing still.</returns>
        public Vector2 GetVelocity()
        {
            return body.linearVelocity;
        }

        /// <summary>
        /// Where the sub really is in the physics world. Use this instead of transform.position in FixedUpdate
        /// code that needs precision: the transform can lag behind while the sub is smoothed for drawing.
        ///
        /// Example (in TugDuel):  Vector2 fromCore = sub.GetPhysicsPosition() - corePosition;
        /// </summary>
        /// <returns>World position, in units.</returns>
        public Vector2 GetPhysicsPosition()
        {
            return body.position;
        }

        /// <summary>
        /// The direction the sub is being steered right now, even if something holds the sub back:
        /// the player's WASD, or the auto steering while the player isn't in control.
        /// The tug of war uses it to tell how directly the player is pulling away.
        /// </summary>
        /// <returns>
        /// Each axis -1, 0 or 1 (e.g. (1, 1) = right + up). (0, 0) when no key is held,
        /// or after the sub is destroyed.
        /// </returns>
        public Vector2 GetMoveInput()
        {
            if (isDestroyed)
            {
                return Vector2.zero;
            }
            return GetSteering();
        }

        /// <summary>
        /// Changes the sub's velocity directly, without damage or invulnerability (unlike Hit).
        /// Used for pulls, e.g. a latched creature dragging the sub toward itself.
        /// Call it every physics step for a continuous pull; the sub's own movement fights against it.
        ///
        /// Example:  sub.AddVelocity(towardCreature * pullStrength * Time.fixedDeltaTime);
        /// </summary>
        /// <param name="change">Added to the velocity, in units per second.</param>
        public void AddVelocity(Vector2 change)
        {
            body.linearVelocity += change;
        }

        /// <summary>
        /// Multiplies the sub's acceleration for one physics step only. Coasting to a stop is not affected.
        /// Call it from FixedUpdate, every step for as long as the boost should last. Stopping is automatic.
        ///
        /// Example (in TugDuel):  sub.BoostAccelerationThisStep(weapon.recoveryBoost);
        /// </summary>
        /// <param name="factor">1 = normal, 3 = three times as fast.</param>
        public void BoostAccelerationThisStep(float factor)
        {
            accelerationBoost = factor;
        }

        /// <summary>
        /// How many dodges the sub has made so far. Compare it with an earlier count to notice a new dodge.
        ///
        /// Example (in TugDuel):  bool dodged = sub.GetDodgeCount() != seenDodges;
        /// </summary>
        /// <returns>The number of dodges since the sub was created.</returns>
        public int GetDodgeCount()
        {
            return dodgeCount;
        }

        /// <summary>
        /// How long until the sub can dodge again.
        /// </summary>
        /// <returns>Seconds. 0 when the dodge is ready.</returns>
        public float GetDodgeCooldownLeft()
        {
            return Mathf.Max(nextDodgeTime - Time.time, 0f);
        }

        // Horizontal and vertical are handled separately, each with its own speed and feel.
        private void UpdateMovement()
        {
            Vector2 moveInput = GetSteering();
            Vector2 velocity = body.linearVelocity;

            // Every shot of the claw carries risk: the sub is slow while it is aimed and flying.
            float speedFactor = 1f;
            if (IsClawShotCommitted())
            {
                speedFactor = aimingSpeedFactor;
            }

            velocity.x = MoveAxis(velocity.x, moveInput.x,
                horizontalMaxSpeed * speedFactor, horizontalAcceleration * accelerationBoost, horizontalDeceleration);
            velocity.y = MoveAxis(velocity.y, moveInput.y,
                verticalMaxSpeed * speedFactor, verticalAcceleration * accelerationBoost, verticalDeceleration);

            body.linearVelocity = velocity;
            accelerationBoost = 1f; // Used up: a boost only lasts one physics step.
        }

        // Moves one axis of the velocity a small step toward the speed the player wants.
        // The step size (rate * time) is what creates the gradual, underwater feel.
        private float MoveAxis(float currentSpeed, float axisInput, float maxSpeed, float acceleration, float deceleration)
        {
            float targetSpeed = axisInput * maxSpeed;

            // Key held on this axis: speed up with acceleration. No key: coast to a stop with deceleration.
            float rate;
            if (axisInput == 0f)
            {
                rate = deceleration;
            }
            else
            {
                rate = acceleration;
            }

            return Mathf.MoveTowards(currentSpeed, targetSpeed, rate * Time.fixedDeltaTime);
        }

        // Runs in Update, because a key press can be missed in FixedUpdate. Only while the player
        // controls the sub (see Update in Submarine.cs). UpdateMovement then eases the extra speed away.
        private void UpdateDodge()
        {
            if (!input.DodgePressedThisFrame() || Time.time < nextDodgeTime)
            {
                return;
            }
            if (IsClawShotCommitted())
            {
                return; // No dodging out of a claw shot. (Not while latched: the tug of war needs the dodge.)
            }

            nextDodgeTime = Time.time + dodgeCooldown;
            dodgeCount++;
            body.linearVelocity += GetDodgeDirection() * dodgeSpeed;
        }

        // The direction of the held keys, length 1. No key held: the way the hull is facing.
        private Vector2 GetDodgeDirection()
        {
            Vector2 steering = GetSteering();
            if (steering != Vector2.zero)
            {
                return steering.normalized;
            }

            if (hullRenderer.flipX)
            {
                return Vector2.left;
            }
            return Vector2.right;
        }
    }
}
