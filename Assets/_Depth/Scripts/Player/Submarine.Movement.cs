using UnityEngine;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Movement: WASD with a heavy underwater feel (speeds up gradually, drifts after you let go).
    // Horizontal (propeller) and vertical (ballast) are tuned separately, in the Inspector.
    // The keys come from GetSteering() (Submarine.cs): the player's WASD, or the auto steering.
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
        /// The direction the sub is being steered right now, even if something holds the sub back:
        /// the player's WASD, or the auto steering while the player isn't in control.
        /// The claw uses it to tell whether the player is pulling away during extraction.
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

        // Horizontal and vertical are handled separately, each with its own speed and feel.
        private void UpdateMovement()
        {
            Vector2 moveInput = GetSteering();
            Vector2 velocity = body.linearVelocity;

            velocity.x = MoveAxis(velocity.x, moveInput.x,
                horizontalMaxSpeed, horizontalAcceleration, horizontalDeceleration);
            velocity.y = MoveAxis(velocity.y, moveInput.y,
                verticalMaxSpeed, verticalAcceleration, verticalDeceleration);

            body.linearVelocity = velocity;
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
    }
}
