using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// Anything that can be hit: the sub, enemies, and later breakable objects.
    /// Whoever does the hitting (a projectile, an enemy ramming the sub) does not need to know
    /// WHAT it hit, only that it can be hit.
    ///
    /// Example: see Projectile.OnTriggerEnter2D, which finds the IHittable on whatever it touched.
    /// </summary>
    public interface IHittable
    {
        /// <summary>
        /// Apply a hit to this object. Each object decides for itself what the hit does
        /// (an enemy fills its stun meter, the sub loses hull).
        /// </summary>
        void Hit(HitInfo hit);
    }

    /// <summary>
    /// Everything a single hit carries. Fields that don't apply stay 0.
    ///
    /// Example:  new HitInfo { Stun = 25f, Push = direction * 3f }
    /// </summary>
    public struct HitInfo
    {
        /// <summary>Hull damage. Used when enemies hit the sub. Our weapons never deal damage.</summary>
        public float Damage;

        /// <summary>How much this hit fills the target's stun meter. Used by the sub's weapons.</summary>
        public float Stun;

        /// <summary>Knockback: added to the target's velocity, in units per second. (0, 0) = no push.</summary>
        public Vector2 Push;
    }
}
