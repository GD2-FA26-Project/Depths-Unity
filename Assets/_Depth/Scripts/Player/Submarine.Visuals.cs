using UnityEngine;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Visuals: what the player sees of the sub, and nothing that changes how it plays.
    //   - The hull art faces the direction the sub is actually moving, and blinks after a hit.
    //   - The hull can flash a color for a moment, when something big hits the sub.
    //   - Values that only exist for the HUD and the results screen (depth, deepest depth, extraction bar,
    //     dodge bar).
    public partial class Submarine
    {
        // How quickly a hull flash fades, per second. 3 = in a third of a second.
        private const float HullFlashFadeSpeed = 3f;

        /// <summary>
        /// Tints the hull for a moment. Only looks: it does not hurt the sub or make it invulnerable.
        /// Sprites can only be tinted, so use a strong color, not white.
        ///
        /// Example (in Claw):  sub.FlashHull(SurgeColor);
        /// </summary>
        /// <param name="color">The color the hull flashes.</param>
        public void FlashHull(Color color)
        {
            hullFlashColor = color;
            hullFlashAmount = 1f;
        }

        // Values that only exist for showing on the HUD and the results screen.
        private void UpdateRunDisplayValues()
        {
            run.Depth = Mathf.Max(0f, -transform.position.y);  // The surface is at y = 0; 1 unit = 1 meter.
            run.DeepestDepth = Mathf.Max(run.DeepestDepth, run.Depth);

            run.ExtractProgress = -1f;
            if (activeClaw != null)
            {
                run.ExtractProgress = activeClaw.GetExtractProgress();
            }

            run.DodgeCharge = 1f - Mathf.Clamp01((nextDodgeTime - Time.time) / dodgeCooldown);
        }

        // Face the direction the sub is actually moving left or right.
        // When reversing, the hull turns once the sub has slowed down and starts moving the other way.
        // Only the hull art flips; the collider and the turret are not affected.
        private void UpdateFacing()
        {
            float sidewaysSpeed = body.linearVelocity.x;

            if (sidewaysSpeed < -facingSpeedThreshold)
            {
                hullRenderer.flipX = true;   // Moving left: face left.
            }
            else if (sidewaysSpeed > facingSpeedThreshold)
            {
                hullRenderer.flipX = false;  // Moving right: face right.
            }
            // Nearly still sideways (idle, or only moving up/down): keep facing the same way.
        }

        // Fades a flash out. Only touches the hull's color, the blink below owns its alpha.
        private void UpdateHullFlash()
        {
            hullFlashAmount = Mathf.MoveTowards(hullFlashAmount, 0f, HullFlashFadeSpeed * Time.deltaTime);

            Color color = Color.Lerp(normalHullColor, hullFlashColor, hullFlashAmount);
            color.a = hullRenderer.color.a;
            hullRenderer.color = color;
        }

        // While invulnerable after a hit, the hull blinks so the player knows they can't be hit.
        private void UpdateDamageBlink()
        {
            Color color = hullRenderer.color;

            if (Time.time < invulnerableUntil)
            {
                bool dimmed = Mathf.FloorToInt(Time.time * 12f) % 2 == 0;  // switches 12 times per second
                if (dimmed)
                {
                    color.a = 0.35f;
                }
                else
                {
                    color.a = 1f;
                }
            }
            else
            {
                color.a = 1f;
            }

            hullRenderer.color = color;
        }
    }
}
