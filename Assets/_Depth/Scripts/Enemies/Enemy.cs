using System.Collections.Generic;
using Depths.Combat;
using Depths.Player;
using Depths.World;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// A creature in the trench. Everything an enemy does lives in this class, in sections:
    ///   - AI:         Idle (waits) > Chase (goes after the sub) > Stunned (helpless for a while)
    ///                 > Tugged (the claw latched on: fights the rope, moved by the TugDuel)
    ///                 > Fleeing (after its core was extracted: swims away, then disappears for good).
    ///   - Attack:     touching the sub damages and pushes it (not while stunned, tugged or fleeing).
    ///   - Stun:       weapon hits fill a stun meter; when full, the enemy is stunned (a burst of sparks around it,
    ///                 from Effects). Weapons never kill.
    ///   - Extraction: while stunned, the claw can latch onto its core; the tug of war decides whether it
    ///                 gives salvage and flees, or breaks free.
    ///   - Visuals:    a Stun Meter bar under the body fills as hits add up; while stunned it drains as the stun
    ///                 wears off, and the Stun Effect plays (looping) on the creature. On the rope the
    ///                 art shakes under strain, swells and takes the move's warning color when a move is coming
    ///                 (red = surge), sags when tired,
    ///                 and rattles and flashes at the big moments. Just before a surge's dodge window it plays
    ///                 its Surge Shine once: the player's cue to dodge.
    /// All numbers come from its EnemyData asset, the looks on the rope from its TugProfile.
    ///
    /// Species that MOVE differently (e.g. Worm) extend this class and override the movement hooks:
    /// IdleMovement, ChaseMovement, TugMovement, FleeMovement, RecoilAfterAttack. Species that need their own
    /// moves on the rope also override PoseTugArt. Everything else is shared.
    ///
    /// Prefab setup: Layer = Enemy. This component with its Data assigned. A Rigidbody2D
    /// (Gravity Scale 0, Freeze Rotation Z, Interpolate) and a collider (not a trigger), either on
    /// this object or on its first child. The art on child objects named Visuals (found automatically).
    /// Weak point: a child object on the Core layer with a small collider, placed where the core is drawn.
    /// Surge cue (creatures with a Drummer phase): drag Prefabs/Projectiles/shine_effect_0000 in as a child, name it
    /// Surge Shine (found automatically), move and scale it until it sits well on the art, and switch it off.
    /// Put it under a Visuals object, so it moves with the drawn art (shakes, swells, and swings with a worm's body).
    /// Without one there is no shine.
    /// Stun look: drag Prefabs/Projectiles/stun_effect_0000 in as a child, name it Stun Effect (found automatically),
    /// place it on the creature (e.g. over the head) and switch it off, the same way as the Surge Shine.
    /// Drag Prefabs/Sprites/Stun Meter in as a child of the root and move it just under the body (see StunMeterBar).
    /// Without them there is no stun look and no bar.
    /// </summary>
    public class Enemy : MonoBehaviour, IHittable
    {
        private enum State
        {
            Idle,
            Chase,
            Stunned,
            Tugged,
            Fleeing,
        }

        // Fleeing enemies swim this much faster than their normal speed.
        private const float FleeSpeedFactor = 1.5f;

        // How quickly a stunned (limp) enemy drifts to a stop, in units per second, per second.
        // Low on purpose, so pushes can move it around.
        private const float StunnedDrag = 2f;

        // The name of the child objects that hold the art.
        private const string VisualsName = "Visuals";

        // The name of the switched-off child that plays the surge cue (see the prefab setup above).
        private const string SurgeShineName = "Surge Shine";

        // The name of the switched-off child that plays (looping) while the creature is stunned.
        private const string StunEffectName = "Stun Effect";

        // How fast the art shakes on the rope. Higher = a faster shiver.
        private const float TugShakeSpeed = 30f;

        // How quickly the creature goes tired and recovers, per second. 6 = in about 0.15 seconds.
        private const float TiredFadeSpeed = 6f;

        // How quickly a kick settles, per second. Higher = snappier.
        private const float KickFadeSpeed = 10f;

        // Below this a fading kick counts as over (1 = the biggest kick).
        private const float KickOver = 0.02f;

        // How quickly a flash fades, per second. 4 = in a quarter of a second.
        private const float FlashFadeSpeed = 4f;

        [SerializeField] protected EnemyData data;

        private static readonly Color TugTiredTint = new Color(0.6f, 0.6f, 0.7f);

        /// <summary>The body that moves and chases (for a worm: the head).</summary>
        protected Rigidbody2D body;

        private Collider2D[] colliders;          // every part's collider, core included
        private SpriteRenderer[] spriteRenderers;
        private Color[] normalColors;
        private Transform[] visuals;             // the art objects: only these shake, so the core and rope stay put
        private Vector3[] visualPositions;
        private Vector3[] visualScales;

        private State state = State.Idle;
        private float stunMeter;
        private float stunTimer;
        private float nextAttackTime;
        private float fleeTimer;
        private Vector2 fleeDirection;
        private float tugWarning;     // 0 = no move coming, 1 = fully in the warning color
        private Color tugWarningColor;
        private float tugStrain;      // 0 = slack rope, 1 = full load
        private bool tugResting;      // the creature is tired right now
        private float tugTiredness;   // eases toward tugResting: 0 = fighting, 1 = tired
        private Transform tugCore;    // the core the claw holds
        private float kickAmount;     // the last kick, fading: 1 = the biggest kick just happened, 0 = none
        private float flashAmount;    // 0 = no flash, 1 = a flash just started
        private Color flashColor;
        private bool tugLooksShown;   // the art has been moved and must be put back after the duel
        private float shakeSeed;      // so two creatures don't shake in step
        private GameObject surgeShine;   // the Surge Shine child, or null if the prefab has none
        private float shineLength;       // seconds its animation runs
        private float shineTimeLeft;     // seconds until it switches off again, 0 = not playing
        private GameObject stunEffect;   // the Stun Effect child, or null if the prefab has none
        private StunMeterBar stunMeterBar; // the Stun Meter child, or null if the prefab has none

        // Every switched-on enemy in the scene (for AnyStunned). Each one adds itself in OnEnable and removes
        // itself in OnDisable.
        private static readonly List<Enemy> enabledEnemies = new List<Enemy>();

        // ---------------------------------------------------------------- Unity events

        protected virtual void Awake()
        {
            // The first Rigidbody2D found: on this object (crab) or the first child (worm head).
            body = GetComponentInChildren<Rigidbody2D>();
            colliders = GetComponentsInChildren<Collider2D>();

            // First, so they are switched off and the color changes below leave them alone.
            FindSurgeShine();
            FindStunLooks();

            // All sprites, so multi-part enemies change color as a whole.
            spriteRenderers = GetComponentsInChildren<SpriteRenderer>();
            normalColors = new Color[spriteRenderers.Length];
            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                normalColors[i] = spriteRenderers[i].color;
            }

            DrawEffectsOnTop();
            FindVisuals();
            shakeSeed = Random.value * 100f;
        }

        protected virtual void OnEnable()
        {
            enabledEnemies.Add(this);
        }

        // Also runs when Play mode exits, so the list never keeps enemies from an old Play session.
        protected virtual void OnDisable()
        {
            enabledEnemies.Remove(this);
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
            // Tugged: nothing here, the TugDuel moves it through MoveInTug every physics step.

            UpdateStunMeterDecay();
        }

        // Everything the player sees goes in Update.
        protected virtual void Update()
        {
            UpdateColor();
            UpdateStunLooks();
            UpdateTugLooks();
            UpdateShine();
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

            if (state == State.Stunned || state == State.Tugged || state == State.Fleeing)
            {
                return; // Already helpless, on the rope, or already extracted: no more stun.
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
        /// unless this enemy is stunned, on the rope, fleeing, or still on its attack cooldown.
        ///
        /// Example (in Submarine):  enemy.TryAttack(this, collision.GetContact(0).point);
        /// </summary>
        /// <param name="sub">The sub being touched.</param>
        /// <param name="contactPoint">Where they touch, in world space. The sub is pushed away from this point.</param>
        public void TryAttack(Submarine sub, Vector2 contactPoint)
        {
            if (state == State.Stunned || state == State.Tugged || state == State.Fleeing
                || Time.time < nextAttackTime)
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
        /// Whether any enemy in the scene is stunned right now. The TutorialGuide checks it every frame during the
        /// tutorial dive, to show the claw cards the first time the player stuns one.
        ///
        /// Example:  if (Enemy.AnyStunned()) { /* explain the claw */ }
        /// </summary>
        /// <returns>true if at least one switched-on enemy is stunned; false otherwise.</returns>
        public static bool AnyStunned()
        {
            foreach (Enemy enemy in enabledEnemies)
            {
                if (enemy.state == State.Stunned)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Is this enemy stunned right now? Only stunned enemies can be latched onto by the claw.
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
        /// Is any part of this enemy touching that collider? As of the last physics step.
        ///
        /// Example (in TugDuel):  enemy.IsTouching(subCollider)
        /// </summary>
        /// <param name="other">The collider to check, e.g. the sub's.</param>
        /// <returns>True while they touch.</returns>
        public bool IsTouching(Collider2D other)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i].IsTouching(other))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Which claw can extract this enemy (from its EnemyData). The claw compares it with its weapon's Claw Kind.
        ///
        /// Example:  bool canHold = enemy.GetExtractedBy() == weapon.clawKind;
        /// </summary>
        /// <returns>The claw kind that can latch onto its core.</returns>
        public ClawKind GetExtractedBy()
        {
            return data.extractedBy;
        }

        /// <summary>
        /// Is the enemy holding itself in place on purpose during a tug of war (the coral, still stuck to the rock)?
        /// The TugDuel then counts only its real movement: it isn't a wall stopping it (see TugDuel, THE TUG BAR).
        /// Default: false. A creature that holds on by itself overrides it.
        ///
        /// Example (in TugDuel):  if (!enemy.IsHoldingOn()) { /* a wall may be in the way */ }
        /// </summary>
        /// <returns>True while it holds on by itself.</returns>
        public virtual bool IsHoldingOn()
        {
            return false;
        }

        /// <summary>
        /// How this enemy fights the claw in a tug of war.
        /// </summary>
        /// <returns>The profile from its EnemyData, or null if none is assigned.</returns>
        public TugProfile GetTugProfile()
        {
            return data.tugProfile;
        }

        /// <summary>
        /// Puts this enemy on the rope: it stops its own AI until the tug of war ends with Extract or BreakFree.
        /// Its stun no longer counts: from now on only the tug of war decides what happens.
        /// Called by the claw when it latches on.
        ///
        /// Example (in Claw):  enemy.BeginTug(core);
        /// </summary>
        /// <param name="core">The core the claw latched onto. A creature can have several.</param>
        public void BeginTug(Transform core)
        {
            state = State.Tugged;
            tugCore = core;
            tugTiredness = 0f;
        }

        /// <summary>
        /// Moves this enemy during a tug of war. Called by the TugDuel from FixedUpdate, every physics step.
        ///
        /// Example (in TugDuel):  enemy.MoveInTug(awayFromCore * creatureSpeed, aiming, aimPoint);
        /// </summary>
        /// <param name="velocity">The velocity the duel wants, in units per second.</param>
        /// <param name="aiming">Does the playing phase want the creature to aim at a point (e.g. a charge)?
        /// False = no wish: the species faces its own way.</param>
        /// <param name="aimPoint">Where it aims, in world space. Only used while aiming is true.</param>
        public void MoveInTug(Vector2 velocity, bool aiming, Vector2 aimPoint)
        {
            TugMovement(velocity, aiming, aimPoint);
        }

        /// <summary>
        /// Sets how the creature looks during a tug of war. Only looks: nothing here changes the fight.
        /// Called by the TugDuel, every physics step.
        ///
        /// Example (in TugDuel):  enemy.ShowTugLooks(warning, warningColor, GetRopeLoad(), resting);
        /// </summary>
        /// <param name="warning">0 = no move coming, 1 = a move is about to hit: fully colored and swollen.</param>
        /// <param name="warningColor">The color of the move that is coming: red for a surge, another for a charge.</param>
        /// <param name="strain">How hard the rope is pulling: 0 = slack, 1 = full load, shaking the most.</param>
        /// <param name="resting">True while the creature is tired: it stops shaking and sags.</param>
        public void ShowTugLooks(float warning, Color warningColor, float strain, bool resting)
        {
            tugWarning = warning;
            tugWarningColor = warningColor;
            tugStrain = strain;
            tugResting = resting;
        }

        /// <summary>
        /// Rattles the art for a moment, at a big moment of the tug of war. It stays centered on the creature,
        /// so the rope stays attached. It may keep playing just after the duel ended.
        ///
        /// Example (in Claw):  latchedEnemy.PlayTugKick(kick);
        /// </summary>
        /// <param name="kick">How big the moment is: 1 = the biggest kick.</param>
        public void PlayTugKick(float kick)
        {
            kickAmount = kick;
        }

        /// <summary>
        /// Tints the whole creature for a moment. Sprites can only be tinted, so use a strong color, not white.
        /// It may keep playing while the creature flees.
        ///
        /// Example (in Claw):  latchedEnemy.PlayTugFlash(DodgeColor);
        /// </summary>
        /// <param name="color">The color it flashes.</param>
        public void PlayTugFlash(Color color)
        {
            flashColor = color;
            flashAmount = 1f;
        }

        /// <summary>
        /// Plays the Surge Shine child once, from its first frame: the player's cue to dodge a surge. It switches
        /// itself off when its animation ends. Does nothing if the prefab has no Surge Shine.
        ///
        /// Example (in Claw):  latchedEnemy.PlayTugShine();
        /// </summary>
        public void PlayTugShine()
        {
            if (surgeShine == null)
            {
                return;
            }

            surgeShine.SetActive(false); // Switching it off and on restarts its animation.
            surgeShine.SetActive(true);
            shineTimeLeft = shineLength;
        }

        /// <summary>
        /// Where the rope's end is drawn during a tug of war: on the core, moved along with the art for a species
        /// whose art swings (e.g. Worm). Only looks: the duel always uses the real core.
        ///
        /// Example (in Claw):  transform.position = latchedEnemy.GetHookPosition();
        /// </summary>
        /// <returns>The point in world space. Only valid between BeginTug and the end of the tug of war.</returns>
        public Vector3 GetHookPosition()
        {
            return tugCore.position + GetHookArtOffset();
        }

        /// <summary>
        /// Ends a lost tug of war: the enemy wakes up and goes back to its normal AI.
        /// Called by the claw when the creature wins, or when the sub is gone.
        ///
        /// Example (in Claw):  latchedEnemy.BreakFree();
        /// </summary>
        public void BreakFree()
        {
            state = State.Chase; // Wakes up angry, like at the end of a stun.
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
        /// How the enemy moves on the rope. Default: its body takes exactly the velocity the duel wants,
        /// and walls stop it as usual. It doesn't turn, so it ignores the aim.
        /// </summary>
        /// <param name="velocity">The velocity the duel wants, in units per second.</param>
        /// <param name="aiming">Does the phase want it to aim at a point?</param>
        /// <param name="aimPoint">Where it aims, in world space. Only used while aiming is true.</param>
        protected virtual void TugMovement(Vector2 velocity, bool aiming, Vector2 aimPoint)
        {
            body.linearVelocity = velocity;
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
        /// How the art moves on the rope. Only looks: move the art (the Visuals objects), never the body, the core
        /// or the rope, or the fight changes. Called every frame while tugged or while a kick fades, then once more
        /// with tugged false and kick 0, to put the art back.
        /// Default: the art shakes under strain and before a move, swells before a move, sags when tired and rattles
        /// at a kick, all by the Looks numbers in the TugProfile. Override it for a body that needs its own moves.
        ///
        /// Example (in Worm):  protected override void PoseTugArt(...) { ...swing the body... }
        /// </summary>
        /// <param name="tugged">True during the tug of war. False = it ended: put the art back once the kick is over.</param>
        /// <param name="warning">0 = no move coming, 1 = a move is about to hit.</param>
        /// <param name="strain">How hard the rope pulls: 0 = slack, 1 = full load.</param>
        /// <param name="tiredness">0 = fighting, 1 = tired. It eases in and out.</param>
        /// <param name="kick">The last big moment, fading: 1 = the biggest kick just happened, 0 = none.</param>
        protected virtual void PoseTugArt(bool tugged, float warning, float strain, float tiredness, float kick)
        {
            TugProfile looks = data.tugProfile;
            float shake = kick * looks.kickShake;
            float size = 1f;
            if (tugged)
            {
                shake += looks.strainShake * strain * (1f - tiredness) + looks.warningShake * warning;
                size = (1f + looks.warningSwell * warning) * (1f - looks.tiredSag * tiredness);
            }

            Vector3 offset = GetShakeOffset(shake);
            for (int i = 0; i < visuals.Length; i++)
            {
                visuals[i].localPosition = visualPositions[i] + offset;
                visuals[i].localScale = visualScales[i] * size;
            }
        }

        /// <summary>
        /// How far the art has moved the rope's end away from the core, for a species whose art swings (e.g. Worm).
        /// Default: not at all, so the rope stays on the core while the art shakes.
        /// </summary>
        /// <returns>The offset in world space, in units.</returns>
        protected virtual Vector3 GetHookArtOffset()
        {
            return Vector3.zero;
        }

        /// <summary>Is this enemy in a tug of war right now? For species that move differently on the rope.</summary>
        /// <returns>True from BeginTug until Extract or BreakFree.</returns>
        protected bool IsTugged()
        {
            return state == State.Tugged;
        }

        /// <summary>
        /// Has this enemy noticed the sub? From when the sub comes within Detection Range (or the enemy is shot)
        /// until the sub is farther than Lose Interest Range. Not while stunned, on the rope or fleeing.
        ///
        /// Example:  if (HasNoticedSub()) { Shoot(); }
        /// </summary>
        /// <returns>True while it is after the sub.</returns>
        protected bool HasNoticedSub()
        {
            return state == State.Chase;
        }

        /// <summary>Has this enemy's core been extracted? It is leaving and will disappear.</summary>
        /// <returns>True from Extract until it is destroyed.</returns>
        protected bool IsFleeing()
        {
            return state == State.Fleeing;
        }

        /// <summary>The core the claw holds, for species whose art moves around it (e.g. Worm).</summary>
        /// <returns>The core, or null when not in a tug of war.</returns>
        protected Transform GetTugCore()
        {
            if (state != State.Tugged)
            {
                return null;
            }
            return tugCore;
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
            PlayStunnedBurst();

            Debug.Log($"NEW STATE = {state}");
        }

        // The moment the stun lands: a ring of sparks and bubbles bursts out around the whole creature (Effects).
        private void PlayStunnedBurst()
        {
            if (colliders.Length == 0)
            {
                Effects.Play(EffectType.Stunned, body.position, Vector2.zero, 1f);
                return;
            }
            Bounds around = colliders[0].bounds;
            for (int i = 1; i < colliders.Length; i++)
            {
                around.Encapsulate(colliders[i].bounds);
            }
            Effects.Play(EffectType.Stunned, around.center, Vector2.zero, Mathf.Max(around.extents.x, around.extents.y));
        }

        // The meter slowly drains when the enemy isn't being hit, so stray shots don't add up forever.
        private void UpdateStunMeterDecay()
        {
            if (state == State.Stunned || state == State.Tugged || state == State.Fleeing)
            {
                return;
            }
            stunMeter = Mathf.MoveTowards(stunMeter, 0f, data.stunDecayPerSecond * Time.fixedDeltaTime);
        }

        // ---------------------------------------------------------------- Visuals

        // On the rope: tired tint, the move's warning color when a move is coming, and flashes. Otherwise the normal
        // colors, plus a flash that may still be fading (e.g. while fleeing). The stun shows on the bar and the
        // Stun Effect instead (UpdateStunLooks).
        private void UpdateColor()
        {
            flashAmount = Mathf.MoveTowards(flashAmount, 0f, FlashFadeSpeed * Time.deltaTime);

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (state == State.Tugged)
                {
                    Color tugColor = Color.Lerp(normalColors[i], normalColors[i] * TugTiredTint, tugTiredness);
                    tugColor = Color.Lerp(tugColor, tugWarningColor, tugWarning);
                    spriteRenderers[i].color = Color.Lerp(tugColor, flashColor, flashAmount);
                }
                else
                {
                    spriteRenderers[i].color = Color.Lerp(normalColors[i], flashColor, flashAmount);
                }
            }
        }

        // The bar fills as hits add up and drains as a stun wears off; the Stun Effect plays while stunned.
        // On the rope or fleeing the stun no longer counts, so neither shows.
        private void UpdateStunLooks()
        {
            bool stunned = state == State.Stunned;
            if (stunEffect != null && stunEffect.activeSelf != stunned)
            {
                stunEffect.SetActive(stunned); // Switching it on starts its animation from the first frame.
            }

            if (stunMeterBar == null)
            {
                return;
            }
            if (stunned)
            {
                stunMeterBar.Show(stunTimer / data.stunDuration, true);
            }
            else if (state == State.Idle || state == State.Chase)
            {
                stunMeterBar.Show(stunMeter / data.stunThreshold, false); // Hides itself when empty.
            }
            else
            {
                stunMeterBar.Hide();
            }
        }

        // Remembers where the art objects normally sit, to put them back after shaking.
        private void FindVisuals()
        {
            List<Transform> found = new List<Transform>();
            foreach (Transform child in GetComponentsInChildren<Transform>())
            {
                if (child.name == VisualsName)
                {
                    found.Add(child);
                }
            }

            visuals = found.ToArray();
            visualPositions = new Vector3[visuals.Length];
            visualScales = new Vector3[visuals.Length];
            for (int i = 0; i < visuals.Length; i++)
            {
                visualPositions[i] = visuals[i].localPosition;
                visualScales[i] = visuals[i].localScale;
            }
        }

        // On the rope the art moves around its normal place (PoseTugArt). After the duel it goes back there.
        private void UpdateTugLooks()
        {
            bool tugged = state == State.Tugged;
            bool kicking = kickAmount > 0f;
            if (!tugged && !kicking && !tugLooksShown)
            {
                return;
            }
            tugLooksShown = tugged || kicking;

            if (tugged)
            {
                float wantedTiredness = tugResting ? 1f : 0f;
                tugTiredness = Mathf.MoveTowards(tugTiredness, wantedTiredness, TiredFadeSpeed * Time.deltaTime);
            }

            kickAmount *= Mathf.Exp(-KickFadeSpeed * Time.deltaTime);
            if (kickAmount < KickOver)
            {
                kickAmount = 0f;
            }

            PoseTugArt(tugged, tugWarning, tugStrain, tugTiredness, kickAmount);
        }

        // Finds the Surge Shine child (it is switched off, so it must look at inactive children too), switches it
        // off in case it was left on, and reads how long its animation runs.
        private void FindSurgeShine()
        {
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (child.name == SurgeShineName)
                {
                    surgeShine = child.gameObject;
                    break;
                }
            }
            if (surgeShine == null)
            {
                return;
            }

            surgeShine.SetActive(false);
            shineLength = 1f; // Without an animation: shown for a second.
            Animator animator = surgeShine.GetComponent<Animator>();
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                shineLength = 0f;
                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                {
                    shineLength = Mathf.Max(shineLength, clip.length);
                }
            }
        }

        // Finds the Stun Effect child (switched off, like the Surge Shine) and the Stun Meter bar, and switches both
        // off until they are needed. Both are optional.
        private void FindStunLooks()
        {
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (child.name == StunEffectName)
                {
                    stunEffect = child.gameObject;
                    stunEffect.SetActive(false);
                    break;
                }
            }

            stunMeterBar = GetComponentInChildren<StunMeterBar>(true);
            if (stunMeterBar != null)
            {
                stunMeterBar.Follow(body.transform); // Stays under the moving body (for a worm: the head).
                stunMeterBar.Hide();
            }
        }

        // The shine, the stun effect and the bar are drawn in front of every part of the creature, whatever order
        // the art uses. The bar's own parts keep their order among themselves (outline, paper, fill, edge).
        private void DrawEffectsOnTop()
        {
            int frontOrder = 0;
            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                frontOrder = Mathf.Max(frontOrder, spriteRenderers[i].sortingOrder);
            }

            if (surgeShine != null)
            {
                foreach (SpriteRenderer shineRenderer in surgeShine.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    shineRenderer.sortingOrder = frontOrder + 1;
                }
            }
            if (stunEffect != null)
            {
                foreach (SpriteRenderer effectRenderer in stunEffect.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    effectRenderer.sortingOrder = frontOrder + 1;
                }
            }
            if (stunMeterBar != null)
            {
                foreach (SpriteRenderer barRenderer in stunMeterBar.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    barRenderer.sortingOrder += frontOrder + 2;
                }
            }
        }

        // Switches the shine off once its animation has played.
        private void UpdateShine()
        {
            if (shineTimeLeft <= 0f)
            {
                return;
            }

            shineTimeLeft -= Time.deltaTime;
            if (shineTimeLeft <= 0f)
            {
                surgeShine.SetActive(false);
            }
        }

        // A smooth wobble in both directions, up to the given distance.
        private Vector3 GetShakeOffset(float distance)
        {
            float time = Time.time * TugShakeSpeed;
            float x = Mathf.PerlinNoise(time, shakeSeed) * 2f - 1f;
            float y = Mathf.PerlinNoise(shakeSeed, time) * 2f - 1f;
            return new Vector3(x, y, 0f) * distance;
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
