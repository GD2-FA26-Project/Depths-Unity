using Depths.World;
using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// Anything the sub fires that flies in a straight line: torpedoes, gun shots.
    /// It flies until it touches something, applies its hit if that thing can be hit,
    /// and disappears. All its numbers come from the WeaponData that fired it.
    /// Looks (Effects): it leaves the weapon's Trail Bubbles behind as it flies, and where it hits it plays a
    /// puff the size of the weapon's Impact Size: sparks on a creature, rock dust and chips on anything else.
    ///
    /// Prefab setup: SpriteRenderer (art pointing RIGHT), Rigidbody2D (Gravity Scale 0,
    /// Collision Detection Continuous), a collider with Is Trigger on, Layer = PlayerProjectile.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Projectile : MonoBehaviour
    {
        private HitInfo hitInfo;
        private bool hasHit;
        private Vector2 flyDirection;
        private float trailBubbles;
        private float impactSize = 1f;
        private Vector2 lastPosition;       // where it was last frame, for the trail
        private float trailOwed;            // the part of a trail bubble left over from last frame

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
            flyDirection = direction;
            trailBubbles = weapon.trailBubbles;
            impactSize = weapon.impactSize;
            lastPosition = transform.position;

            Destroy(gameObject, weapon.projectileLifetime);
        }

        // The wake: bubbles along the way it flew since last frame.
        private void Update()
        {
            Vector2 position = transform.position;
            Effects.Trail(lastPosition, position, trailBubbles, ref trailOwed);
            lastPosition = position;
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
                Effects.Play(EffectType.EnemyHit, transform.position, flyDirection, impactSize);
            }
            else
            {
                Effects.Play(EffectType.WallHit, transform.position, flyDirection, impactSize);
            }

            Destroy(gameObject);
        }
    }
}
