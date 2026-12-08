using Depths.Core;
using Depths.Player;
using Depths.World;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// A coral turret, stuck to the rock. Shoots at the sub during a dive.
    ///   - Stuck:      its position is always frozen, even while stunned. Hits stun it but never move it.
    ///   - Shooting:   fires a bullet at the sub every Fire Rate seconds, with some random aim error, but only
    ///                 while it has noticed the sub: from Detection Range (or being shot) until the sub is past
    ///                 Lose Interest Range (both in its EnemyData). So corals in other rooms stay quiet.
    ///                 Never while stunned, on the rope, or after its core was extracted.
    ///   - Extraction: when the claw latches on, the coral holds still until the player has dragged for
    ///                 Hold Time seconds. Then it comes loose and follows the rope with no pull of its own
    ///                 (its CoralTug profile has no Steady Offset and no phases), so it is an easy extraction.
    ///                 If it breaks free, it is stuck again where it ended up. Once extracted it sinks like any enemy.
    ///   - Spores:     faint glowing specks drift up off it while it is on screen (Spores Per Second), until its
    ///                 core is extracted. Just for looks (Effects.Spores).
    ///
    /// Prefab setup: Rigidbody2D with all constraints frozen (this script manages them from then on).
    /// </summary>
    public class Coral : Enemy
    {
        [Header("Shooting Settings")]
        [SerializeField] private GameObject bulletPrefab;

        private float FireRate => data.coralFireRate;
        private float AimErrorDegrees => data.coralAimErrorDegrees;

        [Header("Extraction")]
        [Tooltip("Seconds the player must drag on the rope before the coral comes loose. Placeholder: tune it.")]
        [SerializeField] private float holdTime = 1f;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;

        [SerializeField] private AudioClip shootSound;

        [SerializeField] private float shootVolume = 0.4f;

        [Header("Spores (looks only)")]
        [Tooltip("How many glowing spores drift up off the coral each second while it is on screen. 0 = none.")]
        [SerializeField] private float sporesPerSecond = 1.5f;

        [Tooltip("The spores' color; alpha = how visible.")]
        [SerializeField] private Color sporeColor = new Color(1f, 0.6f, 0.75f, 0.6f);

        private SpriteRenderer coralRenderer;   // its picture: where the spores come from, and whether it's on screen
        private float sporesOwed;               // the part of a spore left over between frames


        // Below this speed toward the sub, the rope isn't really dragging the coral.
        private const float DragSpeedMin = 0.01f;

        private float nextShotTime;
        private float dragTimeLeft;   // seconds of dragging left before the coral comes loose
        private bool loose;           // came loose during this extraction: the rope moves it

        protected override void Awake()
        {
            base.Awake();
            Stick();
            coralRenderer = GetComponentInChildren<SpriteRenderer>();
        }

        protected override void FixedUpdate()
        {
            // It broke free: stuck again where it ended up, ready for the next extraction.
            if (!IsTugged() && !IsSinking() && (loose || dragTimeLeft < holdTime))
            {
                Stick();
            }

            base.FixedUpdate();
        }

        protected override void Update()
        {
            base.Update();

            if (coralRenderer != null && coralRenderer.isVisible && !IsSinking())
            {
                Effects.Spores(coralRenderer.bounds, sporesPerSecond, sporeColor, ref sporesOwed);
            }

            // Only shoots once it has noticed the sub (within Detection Range, or after being shot), and stops when
            // the sub is past Lose Interest Range. Never while stunned, on the rope or extracted.
            if (!HasNoticedSub())
            {
                return;
            }

            Shoot();
        }

        /// <summary>
        /// Still stuck to the rock (not loose yet): the duel must not count the pull as if a wall held it.
        /// </summary>
        /// <returns>True until it comes loose in this extraction.</returns>
        public override bool IsHoldingOn()
        {
            return !loose;
        }

        /// <summary>
        /// How the coral moves on the rope. Holds still until the player has dragged for Hold Time,
        /// then takes exactly the velocity the duel wants (the normal rope movement).
        /// </summary>
        protected override void TugMovement(Vector2 velocity, bool aiming, Vector2 aimPoint)
        {
            if (!loose)
            {
                if (IsBeingDragged(velocity))
                {
                    dragTimeLeft -= Time.fixedDeltaTime;
                }

                if (dragTimeLeft > 0f)
                {
                    return; // Still stuck: frozen in place, the rope can't move it yet.
                }

                loose = true;
                body.constraints = RigidbodyConstraints2D.FreezeRotation;
            }

            base.TugMovement(velocity, aiming, aimPoint);
        }

        /// <summary>
        /// Extracted: comes off the rock for good and sinks (Enemy). Only its rotation stays frozen.
        /// </summary>
        protected override void SinkMovement()
        {
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            base.SinkMovement();
        }

        // ---------------------------------------------------------------- Stuck to the rock

        // Freezes the coral in place and resets the hold for the next extraction.
        private void Stick()
        {
            body.constraints = RigidbodyConstraints2D.FreezeAll;
            body.linearVelocity = Vector2.zero;
            loose = false;
            dragTimeLeft = holdTime;
        }

        // Is the rope pulling the coral toward the sub? The duel only asks for that while the player
        // pulls on a tight rope, so this counts as the player dragging.
        private bool IsBeingDragged(Vector2 velocity)
        {
            if (Submarine.Current == null)
            {
                return false;
            }

            Vector2 toSub = ((Vector2)Submarine.Current.transform.position - body.position).normalized;
            return Vector2.Dot(velocity, toSub) > DragSpeedMin;
        }

        // ---------------------------------------------------------------- Shooting

        private void Shoot()
        {
            // Only shoot during an active dive
            if (GameFlow.Current == null ||
                GameFlow.Current.GetPhase() != GamePhase.Diving ||
                GameFlow.Current.IsPaused())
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

            PlaySound(shootSound, shootVolume); //Plays the coral shooting sound
            PlayAttackAnimation();              // Enemy: the art parts' Attack Frames, once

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

        private void PlaySound(AudioClip clip, float volume = 1f)
        {
            if (audioSource != null && clip != null)
            {
                audioSource.PlayOneShot(clip, volume);
            }
        }

    }
}
