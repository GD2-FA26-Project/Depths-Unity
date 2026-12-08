
using System;
using System.Collections.Generic;
using System.Collections;
using Depths.Core;
using Depths.Player;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;


namespace Depths.Enemies
{
    public class BossEnemy : Enemy
    {
        [Header("Laser Attack")]
        [SerializeField] private GameObject warningPrefab;
        [SerializeField] private GameObject beamPrefab;
        [SerializeField] private Transform firePoint;

        [SerializeField] private float warningDuration = 1.5f;
        [SerializeField] private float beamDuration = 0.3f;
        [SerializeField] private float cooldown = 2.5f;

        [Header("Beam Settings")]
        [SerializeField] private float beamLength = 12f;
        [SerializeField] private float beamWidth = 1f;
        [SerializeField] private float beamDamage = 15f;
        [SerializeField] private float beamPushForce = 2f;

        [Header("Shotgun Attack")]
        [SerializeField] private GameObject shotgunWarningPrefab;
        [SerializeField] private GameObject shotgunBulletPrefab;

        [SerializeField] private float shotgunWarningDuration = 1f;
        [SerializeField] private float shotgunCooldown = 2.5f;
        [SerializeField] private float shotgunRange = 8f;
        [SerializeField] private float shotgunConeWidth = 5f;

        [SerializeField] private int shotgunProjectileCount = 7;
        [SerializeField] private float shotgunSpreadAngle = 50f;
        [SerializeField] private float shotgunProjectileDamage = 5f;
        [SerializeField] private float shotgunWarningAngleOffset = 0f;

        [Header("Audio Non-Constant")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip LaserSound;
        [Tooltip("Sound when Boss shoots laser.")]
        [SerializeField] private AudioClip ShotGunSound;
        [Tooltip("Sound when Boss shoots shotgun.")]

        [Header("Animation")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite[] animationSprites;
        [SerializeField] private float spriteSwapInterval = 0.2f;
        [SerializeField] private Sprite sprite1;
        [SerializeField] private Sprite sprite2;
        [SerializeField] private Sprite sprite3;
        [SerializeField] private Sprite stunnedSprite;

        private int currentSpriteIndex;
        private float nextSpriteSwapTime;

        private float nextBossAttackTime;
        private bool useShotgunNext = false; // default is false during phase 1

        private float nextLaserAttackTime;

        private Coroutine attackCoroutine;

        [Header("Daggers/Spikes")]
        [SerializeField] private int numDaggers = 4;
        [SerializeField] private BossDagger daggerPrefab;
        [SerializeField] private BossSpike spikePrefab;
        [SerializeField] private Transform daggerPivot;
        [SerializeField] private float daggerLength = 10f;
        [SerializeField] private float spikeDistance = 10f;

        private List<BossDagger> activeDaggers = new List<BossDagger>();
        private List<BossSpike> spikes = new List<BossSpike>();
 
        [SerializeField] private float daggerRotationSpeed = 20f;

        protected override void Awake()
        {
            base.Awake();
            spawnDaggers();
        }
        

        // The boss remains stationary.
        protected override void IdleMovement()
        {
            MoveToward(Vector2.zero);
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            spinDaggers();
            MoveToward(Vector2.zero);
        }

        protected override void Update()
        {
            base.Update();


            UpdateSpriteAnimation();

            if (!HasNoticedSub() || IsStunned() || IsTugged() || IsSinking())
            {
                CancelAttack();
                return;
            }

            Debug.Log(
    $"Boss State Check: Noticed={HasNoticedSub()}, " +
    $"Sub Exists={Submarine.Current != null}, " +
    $"Phase={GameFlow.Current?.GetPhase()}"
);

            if (GameFlow.Current == null ||
                GameFlow.Current.GetPhase() != GamePhase.Diving ||
                GameFlow.Current.IsPaused())
            {
                return;
            }

            increaseDifficulty();

            if (attackCoroutine == null && Time.time >= nextBossAttackTime)
            {
                if (useShotgunNext)
                {
                    attackCoroutine = StartCoroutine(FireShotgun());
                }
                else
                {
                    attackCoroutine = StartCoroutine(FireLaser());
                }

                if (activeDaggers.Count == 0) useShotgunNext = !useShotgunNext; 
            }
        }

        private IEnumerator FireLaser()
        {
            Debug.Log("FireLaser coroutine started!");

            Debug.Log(
    $"Warning assigned: {warningPrefab != null}, " +
    $"Beam assigned: {beamPrefab != null}, " +
    $"FirePoint assigned: {firePoint != null}"
);

            if (Submarine.Current == null ||
                warningPrefab == null ||
                beamPrefab == null)
            {
                attackCoroutine = null;
                yield break;
            }

            // Lock the direction when the warning starts.
            Vector2 origin = firePoint != null
                ? (Vector2)firePoint.position
                : body.position;

            Vector2 direction =
                ((Vector2)Submarine.Current.transform.position - origin).normalized;

            if (direction == Vector2.zero)
            {
                attackCoroutine = null;
                yield break;
            }

            Quaternion rotation = Quaternion.FromToRotation(
                Vector3.right,
                direction
            );

            Vector3 center = origin + direction * (beamLength / 2f);

            // Show the warning rectangle.
            GameObject warning = Instantiate(
                warningPrefab,
                center,
                rotation
            );

            warning.transform.localScale = new Vector3(
                beamLength,
                beamWidth,
                1f
            );

            LaserWarning warningScript = warning.GetComponent<LaserWarning>();

            if (warningScript != null)
            {
                warningScript.Initialize(warningDuration);
            }

            // Wait for the warning to finish.
            yield return new WaitForSeconds(warningDuration);

            if (!CanAttack())
            {
                if (warning != null)
                    Destroy(warning);

                attackCoroutine = null;
                yield break;
            }

            if (warning != null)
                Destroy(warning);

            // Fire the actual laser in the same direction.
            GameObject beam = Instantiate(
                beamPrefab,
                center,
                rotation
            );

            beam.transform.localScale = new Vector3(
                beamLength,
                beamWidth,
                1f
            );

            LaserBeam beamScript = beam.GetComponent<LaserBeam>();

            if (beamScript != null)
            {
                PlaySound(LaserSound, 0.1f); //Laser sound effect
                beamScript.Initialize(
                    beamDamage,
                    beamPushForce,
                    direction,
                    beamDuration
                );
            }

            yield return new WaitForSeconds(beamDuration);

            if (beam != null)
                Destroy(beam);

            nextBossAttackTime = Time.time + cooldown;
            attackCoroutine = null;
        }

        private bool CanAttack()
        {
            return HasNoticedSub() &&
                   !IsStunned() &&
                   !IsTugged() &&
                   !IsSinking() &&
                   GameFlow.Current != null &&
                   GameFlow.Current.GetPhase() == GamePhase.Diving &&
                   !GameFlow.Current.IsPaused();
        }

        private void CancelAttack()
        {
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
        }

        protected override void OnDisable()
        {
            CancelAttack();
            base.OnDisable();
        }


        private IEnumerator FireShotgun()
        {
            if (Submarine.Current == null ||
                shotgunWarningPrefab == null ||
                shotgunBulletPrefab == null)
            {
                attackCoroutine = null;
                yield break;
            }

            Vector2 origin = firePoint != null
                ? (Vector2)firePoint.position
                : body.position;

            Vector2 direction =
                ((Vector2)Submarine.Current.transform.position - origin).normalized;

            if (direction == Vector2.zero)
            {
                attackCoroutine = null;
                yield break;
            }

            // Calculate the angle toward the submarine.
            float directionAngle = Mathf.Atan2(
                direction.y,
                direction.x
            ) * Mathf.Rad2Deg;

            Quaternion rotation = Quaternion.Euler(
                0f,
                0f,
                directionAngle + 90f + shotgunWarningAngleOffset
            );

            // Spawn the warning at the boss.
            GameObject warning = Instantiate(
                shotgunWarningPrefab,
                origin,
                rotation
            );

            // Set the warning dimensions.
            warning.transform.localScale = new Vector3(
                shotgunConeWidth,
                shotgunRange,
                1f
            );


            ShotgunWarning warningScript =
                warning.GetComponent<ShotgunWarning>();

            if (warningScript != null)
            {
                warningScript.Initialize(shotgunWarningDuration);
            }

            // Wait before firing.
            yield return new WaitForSeconds(shotgunWarningDuration);

            if (!CanAttack())
            {
                if (warning != null)
                    Destroy(warning);

                attackCoroutine = null;
                yield break;
            }

            if (warning != null)
                Destroy(warning);

            // Calculate the angle between each projectile.
            float angleStep = shotgunSpreadAngle /
                Mathf.Max(1, shotgunProjectileCount - 1);

            float startAngle = -shotgunSpreadAngle / 2f;

            PlaySound(ShotGunSound, 0.08f); //ShotGun sound effect
            for (int i = 0; i < shotgunProjectileCount; i++)
            {
                float angle = startAngle + angleStep * i;

                Vector2 projectileDirection =
                    Quaternion.Euler(0f, 0f, angle) * direction;

                GameObject projectile = Instantiate(
                    shotgunBulletPrefab,
                    origin,
                    Quaternion.FromToRotation(
                        Vector3.right,
                        projectileDirection
                    )
                );

                EnemyBullet bullet =
                    projectile.GetComponent<EnemyBullet>();

                if (bullet != null)
                {
                    bullet.Initialize(
                        projectileDirection,
                        shotgunProjectileDamage
                    );
                }
            }

            nextBossAttackTime = Time.time + cooldown;
            attackCoroutine = null;
        }

        private void spawnDaggers()
        {
            if (daggerPivot == null)
            {
                Debug.LogError($"[{gameObject.name}] daggerPivot is not assigned!", this);
            }

            float degreePerDagger = 360/numDaggers;

            for (int i = 0; i < numDaggers; i++)
            {

                BossDagger instance = Instantiate(
                    daggerPrefab, 
                    daggerPivot.position, 
                    daggerPivot.rotation, 
                    daggerPivot
                );

                BoxCollider2D boxCollider2D = instance.GetComponent<BoxCollider2D>();

                boxCollider2D.offset = new Vector2(0f, daggerLength / 2);
                boxCollider2D.size = new Vector2(1f, daggerLength);

                LineRenderer lr = instance.GetComponentInChildren<LineRenderer>();

                lr.useWorldSpace = false;

                lr.positionCount = 2;
                lr.SetPosition(0, Vector3.zero);
                lr.SetPosition(1, new Vector3(0f, daggerLength, 0f));

                spawnSpike(degreePerDagger * i + 45, instance);

                instance.transform.localRotation = Quaternion.Euler(0f, 0f, degreePerDagger * i + 45);

                activeDaggers.Add(instance);
            }
        }

        private void spawnSpike(float angle, BossDagger dagger) 
        {

            Quaternion rot = Quaternion.Euler(0f, 0f, angle);

            BossSpike instance = Instantiate(
                spikePrefab,
                daggerPivot.position,
                daggerPivot.rotation,
                daggerPivot
            );

            instance.initialize(dagger);
            instance.OnDestroyed += handleSpikeDestuction;

            instance.transform.localPosition = rot * new Vector3(0f, spikeDistance, 0f);
            instance.transform.localRotation = rot;
        }

        private void spinDaggers()
        {
            if (daggerPivot == null)
            {
                return;
            }

            float speedMultiplier = activeDaggers.Count switch
            {
                3 => 1.25f,
                2 => 1.35f, // 1.25^2 if stepping up per lost dagger, or set any fixed multiplier you want
                1 => 1.45f, // 1.25^3, or e.g. 1.75f
                _ => 1f
            };

            float currentSpeed = daggerRotationSpeed * speedMultiplier;
            daggerPivot.Rotate(Vector3.forward * currentSpeed * Time.deltaTime);
        }

        private void increaseDifficulty()
        {
            float cooldownMultuplier = activeDaggers.Count switch
            {
                3 => 0.9f,
                2 => 0.85f, // 1.25^2 if stepping up per lost dagger, or set any fixed multiplier you want
                1 => 0.8f, // 1.25^3, or e.g. 1.75f
                _ => 0.8f
            };

            float currCooldown = cooldown * cooldownMultuplier;
            cooldown = currCooldown;
        }

        private void handleSpikeDestuction(BossSpike spike, BossDagger dagger)
        {
            if (spike != null)
            {
                spike.OnDestroyed -= handleSpikeDestuction;
                spikes.Remove(spike);
                Destroy(spike.gameObject);
            }

            if (dagger != null)
            {
                activeDaggers.Remove(dagger);
                Destroy(dagger.gameObject);
            }
        }
        //Method to play the given sound effects
        private void PlaySound(AudioClip clip, float volume)
        {
            if (sfxSource != null && clip != null)
            {
                sfxSource.PlayOneShot(clip, volume);
            }
        }

        private void UpdateSpriteAnimation()
        {
            // Freeze on stunned sprite while stunned
            if (IsStunned())
            {
                spriteRenderer.sprite = stunnedSprite;
                return;
            }

            if (Time.time < nextSpriteSwapTime)
                return;

            currentSpriteIndex++;

            switch (currentSpriteIndex % 3)
            {
                case 0:
                    spriteRenderer.sprite = sprite1;
                    break;
                case 1:
                    spriteRenderer.sprite = sprite2;
                    break;
                case 2:
                    spriteRenderer.sprite = sprite3;
                    break;
            }

            nextSpriteSwapTime = Time.time + spriteSwapInterval;
        }
    }
}
    
