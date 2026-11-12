
using Depths.Player;
using UnityEngine;
using Depths.Core;


namespace Depths.Enemies
{
    public class Coral : Enemy
    {
        [Header("Shooting Settings")]
        [SerializeField] private GameObject bulletPrefab;

        private float FireRate => data.coralFireRate;
        private float AimErrorDegrees => data.coralAimErrorDegrees;

        private RigidbodyConstraints2D originalConstraints;
        private bool wasStunned;
        private float nextShotTime;

        protected override void Awake()
        {
            base.Awake();
            originalConstraints = body.constraints;
        }

        protected override void Update()
        {
            base.Update();

            bool stunned = IsStunned();

            if (stunned != wasStunned)
            {
                if (stunned)
                {
                    body.constraints = RigidbodyConstraints2D.FreezeRotation;
                }
                else
                {
                    body.constraints = originalConstraints;
                }

                wasStunned = stunned;
            }

            if (stunned)
                return;

            Shoot();
        }

        private void Shoot()
        {

            // Only shoot during an active dive
            if (GameFlow.Current == null ||
                GameFlow.Current.GetPhase() != GamePhase.Diving ||
                GameFlow.Current.IsPaused())
            {
                return;
            }

            // Don't shoot while stunned
            if (IsStunned())
            {
                return;
            }

            // Check if the turret is ready to shoot.
            if (Time.time < nextShotTime)
                return;

            // Check if the submarine exists.
            if (Submarine.Current == null)
                return;

            if (bulletPrefab == null)
                return;

            nextShotTime = Time.time + FireRate;

            // Find direction toward the submarine.
            Vector2 directionToSub =
                ((Vector2)Submarine.Current.transform.position -
                (Vector2)transform.position).normalized;

            // Calculate angle toward the submarine.
            float aimAngle = Mathf.Atan2(
                directionToSub.y,
                directionToSub.x
            ) * Mathf.Rad2Deg;

            // Add random aiming error.
            aimAngle += Random.Range(
                -AimErrorDegrees,
                AimErrorDegrees
            );

            // Convert angle into a shooting direction.
            Vector2 shootDirection = new Vector2(
                Mathf.Cos(aimAngle * Mathf.Deg2Rad),
                Mathf.Sin(aimAngle * Mathf.Deg2Rad)
            );

            // Spawn the bullet.
            GameObject bullet = Instantiate(
                bulletPrefab,
                transform.position,
                Quaternion.Euler(0f, 0f, aimAngle)
            );

            // Give the bullet its shooting direction.
            // Check which type of bullet was spawned.
            HomingEnemyBullet homingProjectile =
                bullet.GetComponent<HomingEnemyBullet>();

            if (homingProjectile != null)
            {
                homingProjectile.Initialize(
                    shootDirection,
                    data.coralProjectileDamage
                );
            }
            else
            {
                EnemyBullet projectile = bullet.GetComponent<EnemyBullet>();

                if (projectile != null)
                {
                    projectile.Initialize(
                        shootDirection,
                        data.coralProjectileDamage
                    );
                }
            }
        }
    }
}
