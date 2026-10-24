using Depths.Enemies;
using Depths.Player;
using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// The extraction claw. Launched by the sub on a line; everything about extraction lives here:
    ///   - Flying:  flies straight out. Passes THROUGH enemy bodies and only reacts to their core
    ///              (weak point). Core of a STUNNED enemy = latch. Core of an awake enemy, a wall,
    ///              or reaching clawRange = miss, reel back empty.
    ///   - Latched: tug of war. The creature pulls the sub toward itself; the player must thrust
    ///              AWAY from it to fill the extraction meter (it drains when they stop).
    ///              If the enemy's stun wears off first, it breaks free = fail.
    ///   - Reeling: flies back to the sub. If extraction succeeded it carries the salvage, which is
    ///              added to the sub on arrival, and the creature flees.
    /// All numbers come from the WeaponData that launched it.
    ///
    /// Prefab setup: Layer = PlayerProjectile. Rigidbody2D (Gravity Scale 0, Collision Detection
    /// Continuous), a small collider with Is Trigger on, a LineRenderer (2 points, world space),
    /// Core Layers = Core, and the art on a child named Visuals (pointing RIGHT).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(LineRenderer))]
    public class Claw : MonoBehaviour
    {
        private enum State
        {
            Flying,
            Latched,
            Reeling,
        }

        [Tooltip("The layer(s) of enemy weak points. Set to Core.")]
        [SerializeField] private LayerMask coreLayers;

        // How hard the line pulls (on both ends) for each unit it is stretched beyond its length.
        private const float LineStiffness = 10f;

        // On latching, the enemy's stun is extended to at least extractTime + this many seconds,
        // so a real effort always fits, but dawdling still lets it wake up and break free.
        private const float StunGraceTime = 1.5f;

        // How close the reeling claw must get to the sub to count as "back".
        private const float ArriveDistance = 0.5f;

        private Submarine sub;
        private WeaponData weapon;
        private Rigidbody2D body;
        private LineRenderer line;

        private State state = State.Flying;
        private Vector2 launchPosition;
        private Enemy latchedEnemy;
        private Transform latchedCore;
        private float lineLength;
        private float extractProgress;   // 0 = just latched, 1 = core torn out
        private int carriedSalvage;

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
        }

        /// <summary>
        /// How far the current extraction is, for showing it on screen.
        /// </summary>
        /// <returns>0 to 1 while latched (1 = done). -1 when not latched.</returns>
        public float GetExtractProgress()
        {
            if (state != State.Latched)
            {
                return -1f;
            }
            return extractProgress;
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
        }

        // After everything has moved this frame: draw the line from the sub to the claw.
        private void LateUpdate()
        {
            line.SetPosition(0, sub.transform.position);
            line.SetPosition(1, transform.position);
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
            state = State.Latched;
            latchedEnemy = enemy;
            latchedCore = core;
            lineLength = Vector2.Distance(sub.transform.position, core.position);
            extractProgress = 0f;

            enemy.ExtendStun(weapon.extractTime + StunGraceTime);

            body.simulated = false; // From now on the claw is moved by this script, not by physics.
        }

        // ---------------------------------------------------------------- Tug of war

        private void UpdateLatched()
        {
            // The creature woke up (or is gone) before the core came out: it breaks free.
            if (latchedEnemy == null || !latchedEnemy.IsStunned())
            {
                StartReeling();
                return;
            }

            transform.position = latchedCore.position; // Stay hooked on the core as it drifts.

            Vector2 fromCore = (Vector2)sub.transform.position - (Vector2)latchedCore.position;
            float distance = fromCore.magnitude;
            if (distance < 0.01f)
            {
                return;
            }
            Vector2 awayFromCore = fromCore / distance;

            // The winch keeps the line tight: if the sub drifts closer, the line gets shorter.
            if (distance < lineLength)
            {
                lineLength = distance;
            }

            // The creature pulls the sub toward itself (tugStrength).
            // When the player stretches the line by pulling away, the line pulls on BOTH ends:
            // the sub is held back, and the limp creature is dragged toward the sub.
            float stretch = distance - lineLength;
            float lineTension = stretch * LineStiffness;
            sub.AddVelocity(-awayFromCore * (weapon.tugStrength + lineTension) * Time.fixedDeltaTime);
            latchedEnemy.AddVelocity(awayFromCore * lineTension * Time.fixedDeltaTime);

            // The player wins ground by thrusting AWAY from the creature.
            float extractRate = Time.fixedDeltaTime / weapon.extractTime;
            if (IsSubPullingAway(awayFromCore))
            {
                extractProgress += extractRate;
            }
            else
            {
                extractProgress -= extractRate * 0.5f; // Easing off loses grip, but slower than pulling gains it.
            }
            extractProgress = Mathf.Clamp01(extractProgress);

            if (extractProgress >= 1f)
            {
                carriedSalvage = latchedEnemy.Extract();
                StartReeling();
            }
        }

        // True when the player is steering mostly away from the creature.
        private bool IsSubPullingAway(Vector2 awayFromCore)
        {
            Vector2 steering = sub.GetMoveInput();
            if (steering == Vector2.zero)
            {
                return false;
            }
            return Vector2.Dot(steering.normalized, awayFromCore) > 0.5f; // within about 60 degrees
        }

        // ---------------------------------------------------------------- Reeling

        private void StartReeling()
        {
            state = State.Reeling;
            latchedEnemy = null;
            latchedCore = null;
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
