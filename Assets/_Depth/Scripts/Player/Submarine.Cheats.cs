using UnityEngine;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Cheats: TESTING ONLY. The hooks the DevCheats panel (Core/DevCheats.cs) uses. Game code never calls these.
    // The three switches (no damage, endless air, no cooldowns) are read in one line each, marked "cheat:",
    // in Submarine.Health.cs and Submarine.Weapons.cs.
    public partial class Submarine
    {
        /// <summary>
        /// Switches the testing cheats on or off. The DevCheats panel calls it every frame, so a new sub (after the
        /// scene reloads) gets the same switches.
        ///
        /// Example:  sub.SetCheats(true, false, false);   // no hull damage, air and cooldowns as normal
        /// </summary>
        /// <param name="noDamage">true = hits still push the sub but take no hull.</param>
        /// <param name="infiniteAir">true = the air never drains.</param>
        /// <param name="noCooldowns">true = both slots can fire again right away (still one claw out at a time).</param>
        public void SetCheats(bool noDamage, bool infiniteAir, bool noCooldowns)
        {
            cheatNoDamage = noDamage;
            cheatInfiniteAir = infiniteAir;
            cheatNoCooldowns = noCooldowns;
        }

        /// <summary>
        /// Fills the hull and the air back to this dive's maximum. Does nothing once the sub is destroyed.
        ///
        /// Example:  sub.CheatRefill();
        /// </summary>
        public void CheatRefill()
        {
            if (isDestroyed)
            {
                return;
            }
            run.Hull = run.MaxHull;
            run.Oxygen = run.MaxOxygen;
        }

        /// <summary>
        /// Sets how much air is left, to test running out without waiting. Does nothing once the sub is destroyed.
        ///
        /// Example:  sub.CheatSetOxygen(10f);   // 10 seconds of air left
        /// </summary>
        /// <param name="seconds">Seconds of air. Kept between 0 and this dive's maximum.</param>
        public void CheatSetOxygen(float seconds)
        {
            if (isDestroyed)
            {
                return;
            }
            run.Oxygen = Mathf.Clamp(seconds, 0f, run.MaxOxygen);
        }

        /// <summary>
        /// Moves the sub to a point at once and stops it there. A claw that is out stays where it is and reels back.
        /// The camera follows by itself (the CameraDirector notices the sub is in another room).
        ///
        /// Example:  sub.CheatTeleport(new Vector2(40f, -60f));
        /// </summary>
        /// <param name="point">Where to put the sub, in world units. Pick open water, not rock.</param>
        public void CheatTeleport(Vector2 point)
        {
            if (isDestroyed)
            {
                return;
            }
            body.position = point;
            transform.position = point;   // right away too, so anything reading the transform this frame sees it
            body.linearVelocity = Vector2.zero;
        }

        /// <summary>
        /// Wins the tug of war that is running right now: the core comes out on the next physics step.
        ///
        /// Example:  if (!sub.CheatWinTug()) { /* no claw is latched */ }
        /// </summary>
        /// <returns>true if a duel was running; false if no claw is latched onto a creature.</returns>
        public bool CheatWinTug()
        {
            if (activeClaw == null)
            {
                return false;
            }
            return activeClaw.WinTugNow();
        }
    }
}
