using Depths.Combat;
using Depths.Enemies;
using UnityEngine;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Health: everything that can destroy the sub, and the one rule for when it is destroyed.
    //   - Hull:   takes damage from hits, is briefly invulnerable afterwards, and is destroyed at 0.
    //   - Oxygen: drains every second while the player has control; at 0 the sub is destroyed.
    // GameFlow notices through IsDestroyed() / RanOutOfOxygen() and ends the dive; the sub never tells it.
    public partial class Submarine
    {
        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Whether the sub has been destroyed (hull or air ran out). GameFlow checks it every frame
        /// to notice that the dive is over. The rule for WHEN the sub is destroyed lives only in this class.
        ///
        /// Example:  if (sub.IsDestroyed()) { /* end the dive */ }
        /// </summary>
        /// <returns>true once the sub is destroyed; it stays destroyed until the scene reloads.</returns>
        public bool IsDestroyed()
        {
            return isDestroyed;
        }

        /// <summary>
        /// Whether the sub was destroyed because its air ran out (rather than its hull breaking).
        /// GameFlow asks it after IsDestroyed(), so the results screen can say why the dive ended.
        ///
        /// Example:  if (sub.IsDestroyed() &amp;&amp; sub.RanOutOfOxygen()) { /* "OUT OF OXYGEN" */ }
        /// </summary>
        /// <returns>true once the air has run out (the sub is then destroyed); false otherwise.</returns>
        public bool RanOutOfOxygen()
        {
            return ranOutOfOxygen;
        }

        /// <summary>
        /// Fills the hull and the air back to this dive's maximum. Does nothing once the sub is destroyed.
        /// GameFlow calls it when the tutorial is beaten, so Zone 1 starts with full hull and air.
        ///
        /// Example:  sub.RefillHullAndAir();
        /// </summary>
        public void RefillHullAndAir()
        {
            if (isDestroyed)
            {
                return;
            }
            run.Hull = run.MaxHull;
            run.Oxygen = run.MaxOxygen;
        }

        /// <summary>
        /// Called when something hits the sub (e.g. an enemy ramming it).
        /// Applies the damage to the hull and the push to the velocity, then makes the sub
        /// invulnerable for a moment. Ignored while invulnerable or after the sub is destroyed.
        /// (This is the IHittable method; Submarine.cs says the class is an IHittable.)
        /// </summary>
        public void Hit(HitInfo hit)
        {
            if (isDestroyed || Time.time < invulnerableUntil)
            {
                return;
            }

            body.linearVelocity += hit.Push;
            if (!cheatNoDamage)                          // cheat: Submarine.Cheats.cs
            {
                run.Hull = Mathf.Max(run.Hull - hit.Damage, 0f);
            }
            invulnerableUntil = Time.time + invulnerableTime;
            PlayHitBurst(hit.Push, 1f);        // Submarine.Visuals.cs
            
            PlaySound(hitSound, 0.08f); //Plays sound effect when hit

            if (run.Hull <= 0f)
            {
                DestroySub();
            }
        }

        // ---------------------------------------------------------------- Hull

        // The sub is the one that notices touching an enemy (it receives every contact, whatever
        // part of the enemy it touched). The enemy then decides whether that hurts.
        // collision.collider is the OTHER collider (the enemy's part).
        private void TouchEnemy(Collision2D collision)
        {
            if (isDestroyed)
            {
                return;
            }

            Enemy enemy = collision.collider.GetComponentInParent<Enemy>();
            if (enemy == null)
            {
                return; // Touched a wall or something else harmless.
            }

            // Where they touch. (A collision can rarely report no contact points; use the part's center then.)
            Vector2 contactPoint = collision.collider.bounds.center;
            if (collision.contactCount > 0)
            {
                contactPoint = collision.GetContact(0).point;
            }

            enemy.TryAttack(this, contactPoint);
        }

        // The sub stops working and disappears. (GameFlow notices through IsDestroyed() and ends the dive.)
        private void DestroySub()
        {
            isDestroyed = true;
            StopAiming();                      // Submarine.Weapons.cs
            input.DisableGameplayInput();

            PlaySound(deathsound, 1.5f); //Plays sound effect when dies

            body.simulated = false;          // No more collisions or movement.
            PlayHitBurst(Vector2.zero, 3f);    // Submarine.Visuals.cs: bursts apart (before the hull is hidden: it uses its size)
            hullRenderer.enabled = false;
            weaponRenderer.enabled = false;
        }

        // ---------------------------------------------------------------- Oxygen

        // Air runs out over time. At 0 the sub is destroyed.
        private void UpdateOxygen()
        {
            if (!playerControl)
            {
                return;  // Not under player control (at the base, during the launch): no air is used.
            }
            if (cheatInfiniteAir)                        // cheat: Submarine.Cheats.cs
            {
                return;
            }

            run.Oxygen = Mathf.Max(run.Oxygen - Time.deltaTime, 0f);
            if (run.Oxygen <= 0f)
            {
                ranOutOfOxygen = true;
                DestroySub();
            }
        }
    }
}
