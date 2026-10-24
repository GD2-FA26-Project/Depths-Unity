using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// Anything the sub fires that flies in a straight line: torpedoes, gun shots.
    /// It flies until it touches something, applies its hit if that thing can be hit,
    /// and disappears. All its numbers come from the WeaponData that fired it.
    ///
    /// Prefab setup: SpriteRenderer (art pointing RIGHT), Rigidbody2D (Gravity Scale 0,
    /// Collision Detection Continuous), a collider with Is Trigger on, Layer = PlayerProjectile.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Projectile : MonoBehaviour
    {
        private HitInfo hitInfo;
        private bool hasHit;

        /// <summary>
        /// Starts the projectile flying. Called once, right after it is spawned.
        ///
        /// Example:  Instantiate(weapon.projectilePrefab, position, rotation).Launch(aimDirection, weapon);
        /// </summary>
        /// <param name="direction">Direction to fly in, length 1.</param>
        /// <param name="weapon">The weapon that fired it: speed, lifetime and hit effect come from here.</param>
        public void Launch(Vector2 direction, WeaponData weapon)
        {
            GetComponent<Rigidbody2D>().linearVelocity = direction * weapon.projectileSpeed;

            hitInfo = new HitInfo
            {
                Stun = weapon.stun,
                Push = direction * weapon.push,
            };

            Destroy(gameObject, weapon.projectileLifetime);
        }

        // Called by Unity when the projectile's trigger touches another collider.
        // Which layers it can touch is set in the Physics 2D collision matrix
        // (PlayerProjectile ignores Player, so the sub never hits itself).
        private void OnTriggerEnter2D(Collider2D other)
        {
            // Touching two colliders in the same frame would otherwise hit twice.
            if (hasHit)
            {
                return;
            }
            hasHit = true;

            // GetComponentInParent: the collider may be on a child (e.g. an enemy's weak point).
            IHittable target = other.GetComponentInParent<IHittable>();
            if (target != null)
            {
                target.Hit(hitInfo);
            }

            Destroy(gameObject);
        }
    }
}
