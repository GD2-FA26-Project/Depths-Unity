using Depths.Combat;
using Depths.Player;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// A creature in the trench. Everything an enemy does lives in this class, in sections:
    ///   - AI:         Idle (waits) > Chase (goes after the sub) > Stunned (helpless for a while)
    ///                 > Fleeing (after its core was extracted: swims away, then disappears for good).
    ///   - Attack:     touching the sub damages and pushes it (not while stunned or fleeing).
    ///   - Stun:       weapon hits fill a stun meter; when full, the enemy is stunned. Weapons never kill.
    ///   - Extraction: while stunned, the claw can latch onto its core; when extracted it gives salvage and flees.
    ///   - Visuals:    the sprites turn more yellow as the meter fills, and blue while stunned.
    /// All numbers come from its EnemyData asset.
    ///
    /// Species that MOVE differently (e.g. Worm) extend this class and override the movement hooks:
    /// IdleMovement, ChaseMovement, FleeMovement, RecoilAfterAttack. Everything else is shared.
    ///
    /// Prefab setup: Layer = Enemy. This component with its Data assigned. A Rigidbody2D
    /// (Gravity Scale 0, Freeze Rotation Z, Interpolate) and a collider (not a trigger), either on
    /// this object or on its first child. The art on child objects named Visuals (found automatically).
    /// Weak point: a child object on the Core layer with a small collider, placed where the core is drawn.
    /// </summary>
    public class Enemy : MonoBehaviour, IHittable
    {
        private enum State
        {
            Idle,
            Chase,
            Stunned,
            Fleeing,
        }

        // Fleeing enemies swim this much faster than their normal speed.
        private const float FleeSpeedFactor = 1.5f;

        // How quickly a stunned (limp) enemy drifts to a stop, in units per second, per second.
        // Low on purpose, so pushes and the claw's line can drag it around.
        private const float StunnedDrag = 2f;

        [SerializeField] protected EnemyData data;

        private static readonly Color StunnedColor = new Color(0.45f, 0.75f, 1f);
        private static readonly Color AlmostStunnedColor = new Color(1f, 0.9f, 0.3f);

        /// <summary>The body that moves and chases (for a worm: the head).</summary>
        protected Rigidbody2D body;

        private SpriteRenderer[] spriteRenderers;
        private Color[] normalColors;

        private State state = State.Idle;
        private float stunMeter;
        private float stunTimer;
        private float nextAttackTime;
        private float fleeTimer;
        private Vector2 fleeDirection;

        // ---------------------------------------------------------------- Unity events

        protected virtual void Awake()
        {
            // The first Rigidbody2D found: on this object (crab) or the first child (worm head).
            body = GetComponentInChildren<Rigidbody2D>();

            // All sprites, so multi-part enemies change color as a whole.
            spriteRenderers = GetComponentsInChildren<SpriteRenderer>();
            normalColors = new Color[spriteRenderers.Length];
            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                normalColors[i] = spriteRenderers[i].color;
            }
        }

        // Thinking and moving go in FixedUpdate, in step with physics.
        protected virtual void FixedUpdate()
        {
            if (state == State.Idle)
            {
                UpdateIdle();
            }
            else if (state == State.Chase)
            {
                UpdateChase();
            }
            else if (state == State.Stunned)
            {
                UpdateStunned();
            }
            else if (state == State.Fleeing)
            {
                UpdateFleeing();
            }

            UpdateStunMeterDecay();
        }

        // Everything the player sees goes in Update.
        protected virtual void Update()
        {
            UpdateColor();
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Called when something hits this enemy (e.g. a torpedo). Hitting ANY part of the enemy counts.
        /// The push is always applied. The stun is added to the stun meter, unless already stunned.
        /// Being hit makes an idle enemy start chasing.
        /// </summary>
        public void Hit(HitInfo hit)
        {
            body.linearVelocity += hit.Push;

            if (state == State.Stunned || state == State.Fleeing)
            {
                return; // Already helpless, or already extracted: no more stun.
            }

            Debug.Log(
    $"Hit! stunMeter={stunMeter} threshold={data.stunThreshold}"
);
            stunMeter += hit.Stun;
            if (stunMeter >= data.stunThreshold)
            {
                Debug.Log("THRESHOLD REACHED");
                BecomeStunned();
            }
            else if (state == State.Idle)
            {
                state = State.Chase; // Getting shot wakes it up.
            }
        }

        /// <summary>
        /// Called by the Submarine while it touches this enemy. Damages and pushes the sub,
        /// unless this enemy is stunned or still on its attack cooldown.
        ///
        /// Example (in Submarine):  enemy.TryAttack(this, collision.GetContact(0).point);
        /// </summary>
        /// <param name="sub">The sub being touched.</param>
        /// <param name="contactPoint">Where they touch, in world space. The sub is pushed away from this point.</param>
        public void TryAttack(Submarine sub, Vector2 contactPoint)
        {
            if (state == State.Stunned || state == State.Fleeing || Time.time < nextAttackTime)
            {
                return;
            }
            nextAttackTime = Time.time + data.attackCooldown;

            Vector2 pushDirection = ((Vector2)sub.transform.position - contactPoint).normalized;
            sub.Hit(new HitInfo
            {
                Damage = data.contactDamage,
                Push = pushDirection * data.contactPush,
            });

            RecoilAfterAttack(pushDirection);
        }

        /// <summary>
        /// Makes the current stun last at least this many more seconds. Does nothing if not stunned.
        /// Called by the claw when it latches on, so a fair extraction attempt always fits in the stun.
        ///
        /// Example:  enemy.ExtendStun(weapon.extractTime + 1.5f);
        /// </summary>
        /// <param name="seconds">Minimum seconds of stun left from now.</param>
        public void ExtendStun(float seconds)
        {
            if (state == State.Stunned)
            {
                stunTimer = Mathf.Max(stunTimer, seconds);
            }
        }

        /// <summary>
        /// Changes this enemy's velocity directly, without stun (unlike Hit).
        /// Used for pulls, e.g. the claw's line dragging a stunned enemy toward the sub.
        /// Call it every physics step for a continuous pull.
        ///
        /// Example:  enemy.AddVelocity(towardSub * pullStrength * Time.fixedDeltaTime);
        /// </summary>
        /// <param name="change">Added to the velocity, in units per second.</param>
        public void AddVelocity(Vector2 change)
        {
            body.linearVelocity += change;
        }

        /// <summary>
        /// Is this enemy stunned right now? Only stunned enemies can be latched onto by the claw.
        /// When it returns false while the claw is latched, the enemy has woken up and breaks free.
        /// </summary>
        /// <returns>True while stunned.</returns>
        public bool IsStunned()
        {
            Debug.Log(gameObject.name + " State: " + state);
            Debug.Log(
$"[{name}] InstanceID={GetEntityId()} State={state}"
 );
            return state == State.Stunned;
        }

        /// <summary>
        /// Tears out this enemy's core. Called by the claw when the tug of war is won.
        /// The enemy wakes up and flees (away from the sub), then disappears for good.
        ///
        /// Example (in Claw):  carriedSalvage = latchedEnemy.Extract();
        /// </summary>
        /// <returns>How much salvage the core is worth (from EnemyData).</returns>
        public int Extract()
        {
            state = State.Fleeing;
            fleeTimer = data.fleeDuration;

            fleeDirection = Random.insideUnitCircle.normalized; // If there is no sub: any direction.
            if (Submarine.Current != null)
            {
                fleeDirection = (body.position - (Vector2)Submarine.Current.transform.position).normalized;
            }

            return data.salvageAmount;
        }

        // ---------------------------------------------------------------- AI

        private void UpdateIdle()
        {
            IdleMovement();

            if (Submarine.Current != null && DistanceToSub() <= data.detectionRange)
            {
                state = State.Chase;
            }
        }

        private void UpdateChase()
        {
            if (Submarine.Current == null || DistanceToSub() > data.loseInterestRange)
            {
                state = State.Idle;
                return;
            }

            Vector2 toSub = (Vector2)Submarine.Current.transform.position - body.position;
            ChaseMovement(toSub);
        }

        private void UpdateStunned()
        {

            Debug.Log("UPDATE STUNNED RUNNING");
            Debug.Log(
            $"[{name}] InstanceID={GetEntityId()} State={state}"
             );

            // Helpless and limp: drifts slowly to a stop (not with its own acceleration).
            body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, Vector2.zero,
                StunnedDrag * Time.fixedDeltaTime);

            stunTimer -= Time.fixedDeltaTime;
            if (stunTimer <= 0f)
            {
               // Debug.Log("STUN TIMER EXPIRED");
                state = State.Chase; // Wakes up angry. Goes back to Idle if the sub is far away.
            }
        }

        private void UpdateFleeing()
        {
            FleeMovement(fleeDirection);

            fleeTimer -= Time.fixedDeltaTime;
            if (fleeTimer <= 0f)
            {
                Destroy(gameObject); // Gone for good (it is off-screen by now).
            }
        }

        private float DistanceToSub()
        {
            return Vector2.Distance(body.position, Submarine.Current.transform.position);
        }

        // ---------------------------------------------------------------- Movement (override these per species)

        /// <summary>What the enemy does while it hasn't noticed the sub. Default: drift to a stop.</summary>
        protected virtual void IdleMovement()
        {
            MoveToward(Vector2.zero);
        }

        /// <summary>
        /// What the enemy does every physics step while it has noticed the sub.
        /// Default: swim straight at the sub.
        /// </summary>
        /// <param name="toSub">From this enemy's body to the sub (direction and distance).</param>
        protected virtual void ChaseMovement(Vector2 toSub)
        {
            MoveToward(toSub.normalized * data.moveSpeed);
        }

        /// <summary>
        /// What the enemy does every physics step after its core was extracted.
        /// Default: swim away fast in a straight line.
        /// </summary>
        /// <param name="direction">The direction to flee in (away from the sub), length 1.</param>
        protected virtual void FleeMovement(Vector2 direction)
        {
            MoveToward(direction * data.moveSpeed * FleeSpeedFactor);
        }

        /// <summary>
        /// What happens to the enemy right after it hits the sub. Default: bounce back,
        /// so it doesn't stay glued to the sub.
        /// </summary>
        /// <param name="pushDirection">The direction the sub was pushed in, length 1.</param>
        protected virtual void RecoilAfterAttack(Vector2 pushDirection)
        {
            body.linearVelocity = -pushDirection * data.moveSpeed;
        }

        /// <summary>
        /// Moves the velocity a small step toward the wanted velocity (same feel as the sub).
        /// Knockback from hits is eased away by this too.
        /// </summary>
        protected void MoveToward(Vector2 wantedVelocity)
        {
            body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, wantedVelocity,
                data.acceleration * Time.fixedDeltaTime);
        }

        // ---------------------------------------------------------------- Stun

        private void BecomeStunned()
        {
            Debug.Log($"BECOME STUNNED CALLED ON {name}");
            Debug.Log(
$"[{name}] InstanceID={GetEntityId()} State={state}"
 );

            state = State.Stunned;
            stunTimer = data.stunDuration;
            stunMeter = 0f;

            Debug.Log($"NEW STATE = {state}");
        }

        // The meter slowly drains when the enemy isn't being hit, so stray shots don't add up forever.
        private void UpdateStunMeterDecay()
        {
            if (state == State.Stunned || state == State.Fleeing)
            {
                return;
            }
            stunMeter = Mathf.MoveTowards(stunMeter, 0f, data.stunDecayPerSecond * Time.fixedDeltaTime);
        }

        // ---------------------------------------------------------------- Visuals

        // Placeholder feedback until we have real effects: yellow-ish as the meter fills, blue when stunned,
        // normal colors again while fleeing.
        private void UpdateColor()
        {
            float fill = stunMeter / data.stunThreshold;  // 0 = empty, 1 = full

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (state == State.Stunned)
                {
                    spriteRenderers[i].color = StunnedColor;
                }
                else if (state == State.Fleeing)
                {
                    spriteRenderers[i].color = normalColors[i];
                }
                else
                {
                    spriteRenderers[i].color = Color.Lerp(normalColors[i], AlmostStunnedColor, fill);
                }
            }
        }

        // ---------------------------------------------------------------- Editor helpers

        // Draws the detection (yellow) and lose-interest (gray) ranges in the Scene view
        // when this enemy is selected, to help with tuning.
        private void OnDrawGizmosSelected()
        {
            if (data == null)
            {
                return;
            }

            Vector3 center = transform.position;
            Rigidbody2D movingBody = GetComponentInChildren<Rigidbody2D>();
            if (movingBody != null)
            {
                center = movingBody.transform.position; // Worm: centered on the head.
            }

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(center, data.detectionRange);
            Gizmos.color = Color.gray;
            Gizmos.DrawWireSphere(center, data.loseInterestRange);
        }
    }
}
