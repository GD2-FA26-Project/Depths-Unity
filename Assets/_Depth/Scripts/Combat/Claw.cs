using Depths.Enemies;
using Depths.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// The extraction claw. Launched by the sub on a line. It owns the claw's journey:
    ///   - Flying:  flies straight out. Passes THROUGH enemy bodies and only reacts to their core
    ///              (weak point). Core of a STUNNED enemy = latch. Core of an awake enemy, a wall,
    ///              or reaching clawRange = miss, reel back empty.
    ///   - Latched: tug of war. The rules live in TugDuel; the claw starts it, runs it every physics
    ///              step and ends it: won = the core comes out, lost = the creature breaks free.
    ///   - Reeling: flies back to the sub. If extraction succeeded it carries the salvage, which is
    ///              added to the sub on arrival, and the creature flees.
    /// Its numbers come from the WeaponData that launched it, the creature's from its TugProfile.
    /// How the rope looks is in Claw.Rope.cs, the kicks at the big moments of a duel in Claw.Effects.cs.
    ///
    /// Prefab setup: Layer = PlayerProjectile. Rigidbody2D (Gravity Scale 0, Collision Detection
    /// Continuous), a small collider with Is Trigger on, a LineRenderer (world space, its width
    /// is the width of a slack rope), Core Layers = Core, and the art on a child named Visuals (pointing RIGHT).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(LineRenderer))]
    public partial class Claw : MonoBehaviour
    {
        private enum State
        {
            Flying,
            Latched,
            Reeling,
        }

        [Tooltip("The layer(s) of enemy weak points. Set to Core.")]
        [SerializeField] private LayerMask coreLayers;

        [Header("Rope looks")]
        [Tooltip("How fast a slack rope sinks. 0 = it floats.")]
        [SerializeField] private float ropeSink = 0.6f;

        [Tooltip("How strongly water stops the rope moving sideways. Higher = it lags behind more.")]
        [SerializeField] private float ropeSideDrag = 6f;

        [Tooltip("How strongly water stops the rope sliding along itself. Keep it far below Side Drag.")]
        [SerializeField] private float ropeAlongDrag = 0.9f;

        [Tooltip("How strong the slow water current is, in units per second.")]
        [SerializeField] private float ropeCurrent = 0.4f;

        [Tooltip("How much of the sub's speed its wake passes on to the rope near it. 0 = no wake.")]
        [SerializeField] private float ropeWake = 0.6f;

        [Tooltip("The rope's width under full load, as a share of its LineRenderer width.")]
        [SerializeField] private float ropeThinnestWidth = 0.4f;

        [Tooltip("How far the rope shakes under full load, in units.")]
        [SerializeField] private float ropeHum = 0.04f;

        [Header("Kicks (1 = the biggest kick)")]
        [Tooltip("How strongly a kick moves the screen. Scales all the screen shake at once. " +
                 "A kick of 1 moves it about 1.4 times this far, in units. 0 = none.")]
        [SerializeField] private float screenShake = 0.35f;

        [Tooltip("The kick when the claw latches on.")]
        [SerializeField] private float latchKick = 0.2f;

        [Tooltip("The kick of a correct answer: a dodged surge, or a charge that misses.")]
        [SerializeField] private float dodgeKick = 0.5f;

        [Tooltip("The kick of a failed answer: a surge or a charge that hits. Keep it stronger than a correct answer: " +
                 "the player should feel a miss.")]
        [SerializeField] private float surgeKick = 0.8f;

        [Tooltip("The kick when the core comes out.")]
        [SerializeField] private float coreOutKick = 1f;

        [Tooltip("The kick when the creature breaks free.")]
        [SerializeField] private float breakFreeKick = 0.5f;

        [Header("Sparks")]
        [Tooltip("How many sparks a kick of 1 throws. Smaller kicks throw fewer.")]
        [SerializeField] private int maxSparks = 30;

        [Tooltip("How fast the fastest sparks fly out, in units per second.")]
        [SerializeField] private float sparkSpeed = 6f;

        [Tooltip("How big the biggest sparks are, in units.")]
        [SerializeField] private float sparkSize = 0.12f;

        // How close the reeling claw must get to the sub to count as "back".
        private const float ArriveDistance = 0.5f;

        private Submarine sub;
        private WeaponData weapon;
        private Rigidbody2D body;
        private LineRenderer line;

        private State state = State.Flying;
        private Vector2 launchPosition;
        private Enemy latchedEnemy;
        private TugDuel duel;            // the tug of war while latched, otherwise null
        private bool hasLatched;         // true from the moment it latched, also while it reels back afterwards
        private int carriedSalvage;

        private Vector2[] ropePoints;    // Rope: where each point of the rope is, from the sub to the claw
        private Vector2[] ropeOldPoints; // Rope: where each point was, which gives its speed
        private Vector2[] ropeDrawnFrom; // Rope: where each point was one physics step ago, for smooth drawing
        private CinemachineImpulseDefinition screenKick; // Effects: the shape of the screen shake

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Starts the claw flying. Called once by the sub, right after it is spawned.
        ///
        /// Example:  Instantiate(weapon.clawPrefab, position, rotation).Launch(this, aimDirection, weapon);
        /// </summary>
        /// <param name="owner">The sub that launched it: the line is attached to it and the salvage goes to it.</param>
        /// <param name="direction">Direction to fly in, length 1.</param>
        /// <param name="weaponData">The claw weapon: speed, range and extraction numbers come from here.</param>
        public void Launch(Submarine owner, Vector2 direction, WeaponData weaponData)
        {
            sub = owner;
            weapon = weaponData;
            body = GetComponent<Rigidbody2D>();
            line = GetComponent<LineRenderer>();

            launchPosition = body.position;
            body.linearVelocity = direction * weapon.projectileSpeed;

            CreateRope();                      // Claw.Rope.cs
            CreateEffects();                   // Claw.Effects.cs
        }

        /// <summary>
        /// How far the current extraction is, for showing it on screen.
        /// </summary>
        /// <returns>
        /// 0 to 1 while latched: starts at 0.5, 1 = core torn out, 0 = the creature breaks free. -1 when not latched.
        /// </returns>
        public float GetExtractProgress()
        {
            if (duel == null)
            {
                return -1f;
            }
            return duel.GetProgress();
        }

        /// <summary>
        /// How long the player has left in the current extraction, for showing it on screen.
        /// </summary>
        /// <returns>Seconds while latched. -1 when not latched, or when the creature has no Time Limit.</returns>
        public float GetExtractTimeLeft()
        {
            if (duel == null)
            {
                return -1f;
            }
            return duel.GetTimeLeft();
        }

        /// <summary>
        /// Is a tug of war going on right now? The sub uses it for its looks on the rope (facing, straining).
        /// </summary>
        /// <returns>True while latched and the duel runs. False while flying, and while reeling back.</returns>
        public bool IsTugging()
        {
            return duel != null;
        }

        /// <summary>How hard the rope pulls the sub right now, for showing the strain.</summary>
        /// <returns>0 when the rope isn't stretched or there is no duel, 1 at full load.</returns>
        public float GetRopeLoad()
        {
            if (duel == null)
            {
                return 0f;
            }
            return duel.GetRopeLoad();
        }

        /// <summary>
        /// Has this claw latched onto a core? It stays true after the duel, while the claw reels back.
        /// The sub uses it to know when a shot stops holding it back: until the claw latches, or comes back
        /// empty, the sub is slowed (see Submarine.IsClawShotCommitted).
        ///
        /// Example:  bool free = claw.HasLatched();
        /// </summary>
        /// <returns>True once it has latched. False while it flies out, and on the way back after a miss.</returns>
        public bool HasLatched()
        {
            return hasLatched;
        }

        // ---------------------------------------------------------------- Unity events

        private void FixedUpdate()
        {
            if (state == State.Flying)
            {
                UpdateFlying();
            }
            else if (state == State.Latched)
            {
                UpdateLatched();
            }
            else if (state == State.Reeling)
            {
                UpdateReeling();
            }

            StepRope();                        // Claw.Rope.cs
        }

        // After everything has moved this frame: keep the claw hooked on the core, and draw the rope.
        // The creature says where: a species whose art swings takes the rope's end along. Only looks: the duel
        // uses the real core.
        private void LateUpdate()
        {
            if (state == State.Latched && latchedEnemy != null)
            {
                transform.position = latchedEnemy.GetHookPosition();
            }

            DrawRope();                        // Claw.Rope.cs
        }

        // Called by Unity when the flying claw's trigger touches another collider.
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (state != State.Flying)
            {
                return;
            }

            Enemy enemy = other.GetComponentInParent<Enemy>();
            bool isCore = (coreLayers.value & (1 << other.gameObject.layer)) != 0;

            if (enemy != null && isCore)
            {
                if (enemy.IsStunned())
                {
                    Latch(enemy, other.transform);
                }
                else
                {
                    StartReeling(); // Awake enemy: the claw bounces off its core.
                }
            }
            else if (enemy == null)
            {
                StartReeling(); // Hit a wall or something else solid.
            }
            // An enemy's body (not its core): fly on through.
        }

        // ---------------------------------------------------------------- Flying

        private void UpdateFlying()
        {
            if (Vector2.Distance(launchPosition, body.position) >= weapon.clawRange)
            {
                StartReeling(); // Flew its full range without latching: miss.
            }
        }

        private void Latch(Enemy enemy, Transform core)
        {
            if (enemy.GetTugProfile() == null)
            {
                Debug.LogError("Claw: " + enemy.name + " has no Tug Profile in its EnemyData.");
                StartReeling();
                return;
            }

            state = State.Latched;
            hasLatched = true;
            latchedEnemy = enemy;
            duel = new TugDuel(sub, enemy, core, weapon);

            enemy.BeginTug(core);
            PlayMoment(TugMoment.Latched);     // Claw.Effects.cs

            body.simulated = false; // From now on the claw is moved by this script, not by physics.
        }

        // ---------------------------------------------------------------- Tug of war

        // The rules are in TugDuel. Here: run them, and end the duel.
        private void UpdateLatched()
        {
            if (latchedEnemy == null)
            {
                StartReeling(); // The creature is gone.
                return;
            }

            if (sub.IsDestroyed())
            {
                latchedEnemy.BreakFree();
                StartReeling();
                return;
            }

            duel.Step();
            PlayMoment(duel.TakeMoment());     // Claw.Effects.cs

            if (duel.IsWon())
            {
                carriedSalvage = latchedEnemy.Extract();
                PlayMoment(TugMoment.CoreOut);
                StartReeling();
            }
            else if (duel.IsLost())
            {
                latchedEnemy.BreakFree();
                PlayMoment(TugMoment.BrokeFree);
                StartReeling();
            }
        }

        // ---------------------------------------------------------------- Reeling

        private void StartReeling()
        {
            state = State.Reeling;
            latchedEnemy = null;
            duel = null;
            body.simulated = false; // No more collisions on the way back.
        }

        private void UpdateReeling()
        {
            Vector2 target = sub.transform.position;
            transform.position = Vector2.MoveTowards(transform.position, target,
                weapon.projectileSpeed * Time.fixedDeltaTime);

            if (Vector2.Distance(transform.position, target) <= ArriveDistance)
            {
                if (carriedSalvage > 0)
                {
                    sub.AddSalvage(carriedSalvage);
                }
                Destroy(gameObject); // Back in the sub: it can be fired again.
            }
        }
    }
}
