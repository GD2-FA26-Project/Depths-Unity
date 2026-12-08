
using System;
using System.Collections.Generic;
using System.Collections;
using Depths.Combat;
using Depths.Core;
using Depths.Player;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;


namespace Depths.Enemies
{
    /// <summary>
    /// The Zone 1 boss: a stationary creature with spinning lightning daggers, each ending in a breakable spike.
    /// It fires a laser (and, once every spike is broken, a laser and a shotgun in turn).
    ///
    /// The encounter has stages (only BossEnemy changes them):
    ///   - Waiting:  before the sub enters the boss room. The spikes sit against the boss's body (part of it), the
    ///               lightning is hidden. The boss does nothing: no attacks, no spinning, hits are ignored, and the
    ///               spikes can't be hit, even if the sub is close by in the next room.
    ///   - Intro:    after StartEncounter() (PlayIntro): a short pause, the spikes launch out to their places, then
    ///               the lightning grows from the boss to each spike. Still no attacks, no spinning.
    ///   - Fighting: the daggers spin, the spikes can be hit, and the boss attacks.
    /// The boss room's trigger (BossCamera) calls StartEncounter() once the camera shows the room and the sub is
    /// held, and gives the sub back when IsFighting() turns true. In a test scene without a boss room, tick
    /// Fight At Once instead (the intro still plays).
    /// The intro's timings: the "Intro" header in the Inspector.
    /// </summary>
    public class BossEnemy : Enemy
    {
        // Where the boss is in its encounter. See the class comment.
        private enum Stage { Waiting, Intro, Fighting }

        [Header("Encounter")]
        [Tooltip("Start the encounter (intro, then the fight) as soon as the scene starts, without waiting for the " +
                 "sub to enter the boss room. For test scenes where the boss is placed by hand, with no boss room trigger.")]
        [SerializeField] private bool fightAtOnce = false;

        [Header("Intro")]
        [Tooltip("How far from the boss's center the spikes sit before the fight, so they look like part of its body. " +
                 "Same units as Spike Distance.")]
        [SerializeField] private float spikeRestDistance = 2f;
        [Tooltip("Seconds between the camera settling and the spikes launching.")]
        [SerializeField] private float launchDelay = 0.5f;
        [Tooltip("Seconds the spikes take to fly out to Spike Distance (fast at first, slowing as they arrive).")]
        [SerializeField] private float launchSeconds = 0.6f;
        [Tooltip("Seconds the lightning takes to grow from the boss out to each spike. The fight begins when it's done.")]
        [SerializeField] private float lightningSeconds = 0.5f;

        private Stage stage = Stage.Waiting;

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

            if (fightAtOnce)
            {
                StartEncounter();
            }
        }

        /// <summary>
        /// Starts the encounter: the boss plays its intro (spikes launch, lightning grows), then the fight begins.
        /// Called once by the boss room's trigger (BossCamera) once the camera shows the room and the sub is held.
        /// Calling it again does nothing. Watch IsFighting() to know when the intro is over.
        ///
        /// Example:  room.GetComponentInChildren&lt;BossEnemy&gt;().StartEncounter();
        /// </summary>
        public void StartEncounter()
        {
            if (stage != Stage.Waiting)
            {
                return;
            }

            stage = Stage.Intro;
            StartCoroutine(PlayIntro());
        }

        // Every boss in the scene, so GameFlow can ask whether one was beaten (AnyCoreExtracted).
        private static readonly List<BossEnemy> allBosses = new List<BossEnemy>();

        /// <summary>
        /// Has any boss in the scene had its core extracted (it is sinking)? GameFlow asks every frame of the dive:
        /// the moment it is true, the dive ends and the story's ending follows.
        ///
        /// Example:  if (BossEnemy.AnyCoreExtracted()) { /* the game is beaten */ }
        /// </summary>
        /// <returns>True from the extraction until the boss is gone (GameFlow has acted on it by then).</returns>
        public static bool AnyCoreExtracted()
        {
            foreach (BossEnemy boss in allBosses)
            {
                if (boss.IsSinking())
                {
                    return true;
                }
            }
            return false;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            allBosses.Add(this);
        }

        /// <summary>
        /// Has the fight started? False while the boss waits for the sub, and during its intro.
        ///
        /// Example:  while (!boss.IsFighting()) { yield return null; }
        /// </summary>
        /// <returns>True once the intro is over.</returns>
        public bool IsFighting()
        {
            return stage == Stage.Fighting;
        }

        // The intro (see the class comment). Uses game time, so pausing freezes it.
        private IEnumerator PlayIntro()
        {
            yield return new WaitForSeconds(launchDelay);

            // The spikes fly out: fast at first, slowing as they arrive (ease-out).
            for (float t = 0f; t < launchSeconds; t += Time.deltaTime)
            {
                float eased = 1f - Mathf.Pow(1f - t / launchSeconds, 3f);
                SetSpikeDistances(Mathf.Lerp(spikeRestDistance, spikeDistance, eased));
                yield return null;
            }
            SetSpikeDistances(spikeDistance);

            // The lightning grows from the boss out to each spike.
            for (float t = 0f; t < lightningSeconds; t += Time.deltaTime)
            {
                SetDaggerLengths(daggerLength * (t / lightningSeconds));
                yield return null;
            }
            SetDaggerLengths(daggerLength);

            // The fight begins.
            foreach (BossSpike spike in spikes)
            {
                spike.SetHittable(true);
            }
            stage = Stage.Fighting;
            nextBossAttackTime = Time.time + GetCurrentCooldown(); // a moment before the first attack
        }

        // Moves every spike to this distance from the boss's center, along its dagger.
        // Each spike is turned to point at the boss (spawnSpike), so "outwards" is its local -Y.
        private void SetSpikeDistances(float distance)
        {
            foreach (BossSpike spike in spikes)
            {
                spike.transform.localPosition = spike.transform.localRotation * Vector3.down * distance;
            }
        }

        // Sets every dagger's lightning to this length (0 = hidden and harmless).
        private void SetDaggerLengths(float length)
        {
            foreach (BossDagger dagger in activeDaggers)
            {
                dagger.SetLength(length);
            }
        }

        /// <summary>
        /// Called when a torpedo hits the boss's body. Ignored before the fight. While any dagger/spike is
        /// still up the boss is shielded and the hit does nothing (no stun, no push, no hurt tint).
        /// Once every spike is destroyed, hits work like on any other enemy (Enemy.Hit).
        /// </summary>
        public override void Hit(HitInfo hit)
        {
            if (stage != Stage.Fighting || activeDaggers.Count > 0)
            {
                return;
            }

            base.Hit(hit);
        }

        // The boss remains stationary.
        protected override void IdleMovement()
        {
            MoveToward(Vector2.zero);
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            if (stage == Stage.Fighting)
            {
                spinDaggers();
            }
            MoveToward(Vector2.zero);
        }

        protected override void Update()
        {
            base.Update();


            UpdateSpriteAnimation();

            // Before the fight, or while helpless: no attacks.
            if (stage != Stage.Fighting || !HasNoticedSub() || IsStunned() || IsTugged() || IsSinking())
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

            nextBossAttackTime = Time.time + GetCurrentCooldown();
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
            allBosses.Remove(this);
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

            nextBossAttackTime = Time.time + GetCurrentCooldown();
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

                // No lightning yet: it grows out during the intro (PlayIntro).
                instance.SetLength(0f);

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
            spikes.Add(instance);

            // Turned 180 degrees so the spike art (drawn tip-up) points back at the boss, and placed
            // against the boss's body. The intro launches it out to spikeDistance (PlayIntro).
            instance.transform.localRotation = rot * Quaternion.Euler(0f, 0f, 180f);
            instance.transform.localPosition = rot * new Vector3(0f, spikeRestDistance, 0f);

            // Part of the boss's body until the fight: torpedoes pass by, no stun meter.
            instance.SetHittable(false);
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

        /// <summary>
        /// Returns the wait between attacks for the current number of daggers left.
        /// Each destroyed spike/dagger makes the boss fire faster. The base value is
        /// the Inspector "cooldown" field, which is never changed at runtime.
        /// Called when an attack finishes to schedule the next one.
        /// </summary>
        private float GetCurrentCooldown()
        {
            float cooldownMultiplier = activeDaggers.Count switch
            {
                4 => 1f,
                3 => 0.9f,
                2 => 0.85f,
                1 => 0.8f,
                0 => 0.75f,
                _ => 1f
            };

            return cooldown * cooldownMultiplier;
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
    
