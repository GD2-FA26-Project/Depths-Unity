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
    ///                 > Sinking (after its core was extracted: sinks slowly, walls still stop it, while it darkens and
    ///                 crumbles to dust; then it is gone for good). Only walls touch it then: the sub and shots pass through.
    ///   - Attack:     touching the sub damages and pushes it (not while stunned, tugged or sinking).
    ///   - Stun:       weapon hits fill a stun meter; when full, the enemy is stunned (a burst of sparks around it,
    ///                 from Effects). Weapons never kill.
    ///   - Extraction: while stunned, the claw can latch onto its core; the tug of war decides whether it
    ///                 gives salvage and sinks, or breaks free.
    ///   - Animation:  each drawn part (Art Parts in the Inspector) loops its Idle Frames, plays its Attack Frames
    ///                 once when the species calls PlayAttackAnimation (the coral, when it shoots), shows its Stunned
    ///                 Sprite while stunned and its Extracted Sprite once the core is out (order of importance:
    ///                 extracted, stunned, attack, idle). An empty field keeps the part's prefab picture.
    ///                 A species whose attack frames follow its own moves (the Crawler's leap) picks the frame
    ///                 itself with ShowAttackFrame instead.
    ///                 A weapon hit tints every part Hurt Color, fading back over Hurt Time, while the animation
    ///                 keeps playing.
    ///   - Visuals:    a Stun Meter bar under the body fills as hits add up; while stunned it drains as the stun
    ///                 wears off, and the Stun Effect plays (looping) on the creature. On the rope the
    ///                 art shakes under strain, swells and takes the move's warning color when a move is coming
    ///                 (red = surge), sags when tired,
    ///                 and rattles and flashes at the big moments. Just before a surge's dodge window it plays
    ///                 its Surge Shine once: the player's cue to dodge. Off the rope, a species can tint it a
    ///                 warning color before its own attack (ShowAttackWarning).
    /// All numbers come from its EnemyData asset, the looks on the rope from its TugProfile.
    ///
    /// Species that MOVE differently (e.g. Worm) extend this class and override the movement hooks:
    /// IdleMovement, ChaseMovement, StunnedMovement, TugMovement, SinkMovement, RecoilAfterAttack. Species that need their own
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
        /// <summary>
        /// One drawn part of a creature and its pictures (one entry for a crab, five for a worm). Every picture is
        /// optional: a part with nothing set keeps the picture its SpriteRenderer has in the prefab.
        /// </summary>
        [System.Serializable]
        public class ArtPart
        {
            [Tooltip("The part's SpriteRenderer (e.g. the Visuals child).")]
            public SpriteRenderer renderer;

            [Tooltip("Played in a loop the whole time (swimming, on the rope, sinking). Empty = the prefab's picture.")]
            public Sprite[] idleFrames = new Sprite[0];

            [Tooltip("Played once when the species attacks (the coral, when it shoots). Empty = no attack animation.")]
            public Sprite[] attackFrames = new Sprite[0];

            [Tooltip("Shown while stunned. Empty = none.")]
            public Sprite stunnedSprite;
            [Tooltip("Shown for good once the core was extracted (while it sinks), instead of every picture above. " +
                     "For the part that carried the core, e.g. the worm's core segment with an empty socket. " +
                     "Empty = the part keeps animating as usual.")]
            public Sprite extractedSprite;
        }

        private enum State
        {
            Idle,
            Chase,
            Stunned,
            Tugged,
            Sinking,
        }

        // Sinking: the colour it darkens to (burnt) in the first half of Fade Time, multiplied with its own colour.
        private static readonly Color BurntTint = new Color(0.25f, 0.2f, 0.18f);

        // Sinking: how many ash specks drift off each drawn part each second, per square unit of its picture
        // (counted as at least 0.25 and at most 3 square units).
        private const float AshPerSecond = 20f;

        // How quickly a stunned (limp) enemy drifts to a stop, in units per second, per second.
        // Low on purpose, so pushes can move it around.
        private const float StunnedDrag = 2f;

        // The name of the child objects that hold the art.
        private const string VisualsName = "Visuals";

        // The layer of the rock: the only thing a sinking (extracted) enemy still touches.
        private const string WallsLayerName = "Walls";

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

        [Header("Animation")]
        [Tooltip("Every drawn part and its pictures (see the Animation section in the class summary).")]
        [SerializeField] private ArtPart[] artParts = new ArtPart[0];

        [Tooltip("How fast the idle and attack frames play, in pictures per second.")]
        [Min(0.1f)]
        [SerializeField] private float framesPerSecond = 8f;

        [Tooltip("Seconds the creature stays tinted Hurt Color after a weapon hit (fading back to normal). " +
                 "The animation keeps playing underneath. Keep it shorter than the Gun's fire cooldown (also with " +
                 "Rapid Fire), or a creature under fire stays red the whole time.")]
        [Min(0f)]
        [SerializeField] private float hurtTime = 0.2f;

        [Tooltip("The tint right after a weapon hit, on every part. The same red as the sub's hit blink. " +
                 "White = no tint.")]
        [SerializeField] private Color hurtColor = new Color(1f, 0.45f, 0.45f, 1f);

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
        private float sinkTimeLeft;   // sinking: seconds until it is gone
        private float[] ashOwed;      // sinking: per sprite, the part of an ash speck left over between frames
        private float tugWarning;     // 0 = no move coming, 1 = fully in the warning color
        private Color tugWarningColor;
        private float tugStrain;      // 0 = slack rope, 1 = full load
        private bool tugResting;      // the creature is tired right now
        private float tugTiredness;   // eases toward tugResting: 0 = fighting, 1 = tired
        private Transform tugCore;    // the core the claw holds
        private float kickAmount;     // the last kick, fading: 1 = the biggest kick just happened, 0 = none
        private float flashAmount;    // 0 = no flash, 1 = a flash just started
        private Color flashColor;
        private float attackWarning;  // off the rope: 0 = no attack coming, 1 = fully in the warning color
        private Color attackWarningColor;
        private int chosenAttackFrame = -1;   // the attack frame the species picked (ShowAttackFrame); -1 = none
        private bool tugMovingFreely;  // on the rope: a phase moves it on its own right now (see MoveInTug)
        private bool tugLooksShown;   // the art has been moved and must be put back after the duel
        private float shakeSeed;      // so two creatures don't shake in step
        private GameObject surgeShine;   // the Surge Shine child, or null if the prefab has none
        private float shineLength;       // seconds its animation runs
        private float shineTimeLeft;     // seconds until it switches off again, 0 = not playing
        private GameObject stunEffect;   // the Stun Effect child, or null if the prefab has none
        private StunMeterBar stunMeterBar; // the Stun Meter child, or null if the prefab has none
        private Sprite[] prefabSprites;    // each art part's picture as set in the prefab, for parts without idle frames
        private float animationOffset;     // seconds, random: so two creatures don't animate in step
        private float attackStartTime = -1f; // when the attack animation started; -1 = not playing
        private float hurtUntil;           // the Hurt Color tint lasts until this time (a Time.time value)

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
            RememberPrefabSprites();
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
            else if (state == State.Sinking)
            {
                UpdateSinking();
            }
            // Tugged: nothing here, the TugDuel moves it through MoveInTug every physics step.

            UpdateStunMeterDecay();
        }

        // Everything the player sees goes in Update.
        protected virtual void Update()
        {
            UpdateAnimation();
            UpdateColor();
            UpdateStunLooks();
            UpdateTugLooks();
            UpdateShine();
            UpdateAsh();
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Called when something hits this enemy (e.g. a torpedo). Hitting ANY part of the enemy counts.
        /// The push is always applied. The stun is added to the stun meter, unless already stunned.
        /// Being hit makes an idle enemy start chasing. A sinking (extracted) enemy ignores hits.
        /// </summary>
        public virtual void Hit(HitInfo hit)
        {
            if (state == State.Sinking)
            {
                return; // Already extracted: it is just crumbling away.
            }
            body.linearVelocity += hit.Push;
            hurtUntil = Time.time + hurtTime;   // the red Hurt Color tint (only looks)

            if (state == State.Stunned || state == State.Tugged)
            {
                return; // Already helpless or on the rope: no more stun.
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
        /// unless this enemy is stunned, on the rope, sinking, or still on its attack cooldown.
        ///
        /// Example (in Submarine):  enemy.TryAttack(this, collision.GetContact(0).point);
        /// </summary>
        /// <param name="sub">The sub being touched.</param>
        /// <param name="contactPoint">Where they touch, in world space. The sub is pushed away from this point.</param>
        public void TryAttack(Submarine sub, Vector2 contactPoint)
        {
            if (state == State.Stunned || state == State.Tugged || state == State.Sinking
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
        /// Is any part of this enemy touching that collider? Touching = in contact as of the last physics step, or
        /// overlapping it right now (for a creature that passes through the sub, like the Crawler, which never
        /// makes contact).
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
                if (colliders[i].enabled && other.enabled && colliders[i].Distance(other).isOverlapped)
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
        /// Which page of the creature log extracting this enemy unlocks (its EnemyData's Creature Log Id).
        /// The Claw passes it to the sub when it extracts the core.
        ///
        /// Example (in Claw):  sub.RecordExtractedCreature(latchedEnemy.GetCreatureLogId());
        /// </summary>
        /// <returns>The creature's id in the CreatureLog asset, e.g. "crab", or "" for none.</returns>
        public string GetCreatureLogId()
        {
            return data.creatureLogId;
        }

        /// <summary>
        /// How this enemy fights the claw in a tug of war. The Claw asks when it latches, and the duel keeps that
        /// profile to the end. Default: the one in its EnemyData. A species that fights differently depending on
        /// where it was caught overrides it (the Crawler: an easy pull when stunned in the air).
        ///
        /// Example (in Claw.Latch):  if (enemy.GetTugProfile() == null) { /* can't be extracted */ }
        /// </summary>
        /// <returns>The profile, or null if none is assigned.</returns>
        public virtual TugProfile GetTugProfile()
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
        /// Example (in TugDuel):  enemy.MoveInTug(awayFromCore * creatureSpeed, aiming, aimPoint, false);
        /// </summary>
        /// <param name="velocity">The velocity the duel wants, in units per second.</param>
        /// <param name="aiming">Does the playing phase want the creature to aim at a point (e.g. a charge)?
        /// False = no wish: the species faces its own way.</param>
        /// <param name="aimPoint">Where it aims, in world space. Only used while aiming is true.</param>
        /// <param name="movingFreely">Is a phase moving it on its own, ignoring the rope (the charge itself)?
        /// The species can ask with IsTugMovingFreely (e.g. the Crawler leaps then).</param>
        public void MoveInTug(Vector2 velocity, bool aiming, Vector2 aimPoint, bool movingFreely)
        {
            tugMovingFreely = movingFreely;
            TugMovement(velocity, aiming, aimPoint);
        }

        /// <summary>
        /// Is a phase moving this creature on its own right now, ignoring the rope (the charge itself, after its
        /// wind-up)? For species whose own move replaces it (e.g. the Crawler leaps). Call it in TugMovement.
        ///
        /// Example (in Crawler.TugMovement):  if (IsTugMovingFreely()) { /* leap */ }
        /// </summary>
        /// <returns>True during the free move, as the duel said on its last MoveInTug.</returns>
        protected bool IsTugMovingFreely()
        {
            return tugMovingFreely;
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
        /// It may keep playing while the creature sinks.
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
        /// The body sinks slowly (walls still stop it) and crumbles to dust over Fade Time, then is gone for good.
        /// From now on only walls touch it: the sub and shots pass through.
        ///
        /// Example (in Claw):  carriedSalvage = latchedEnemy.Extract();
        /// </summary>
        /// <returns>How much salvage the core is worth (from EnemyData).</returns>
        public int Extract()
        {
            state = State.Sinking;
            sinkTimeLeft = data.fadeTime;

            int onlyWalls = LayerMask.GetMask(WallsLayerName);
            for (int i = 0; i < colliders.Length; i++)
            {
                colliders[i].excludeLayers = ~onlyWalls; // Touches nothing but the rock.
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

            StunnedMovement();

            stunTimer -= Time.fixedDeltaTime;
            if (stunTimer <= 0f)
            {
               // Debug.Log("STUN TIMER EXPIRED");
                state = State.Chase; // Wakes up angry. Goes back to Idle if the sub is far away.
            }
        }

        private void UpdateSinking()
        {
            SinkMovement();

            sinkTimeLeft -= Time.fixedDeltaTime;
            if (sinkTimeLeft <= 0f)
            {
                Destroy(gameObject); // Crumbled away: gone for good.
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
        /// What the enemy does every physics step while stunned.
        /// Default: helpless and limp, it drifts slowly to a stop (not with its own acceleration), so hits can push
        /// it around.
        /// </summary>
        protected virtual void StunnedMovement()
        {
            body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, Vector2.zero,
                StunnedDrag * Time.fixedDeltaTime);
        }

        /// <summary>
        /// What the enemy does every physics step after its core was extracted.
        /// Default: lifeless, it eases into a slow sink at Sink Speed. Its body is Dynamic, so walls stop it.
        /// </summary>
        protected virtual void SinkMovement()
        {
            MoveToward(Vector2.down * data.sinkSpeed);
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
            TugProfile looks = GetTugProfile();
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
        /// until the sub is farther than Lose Interest Range. Not while stunned, on the rope or sinking.
        ///
        /// Example:  if (HasNoticedSub()) { Shoot(); }
        /// </summary>
        /// <returns>True while it is after the sub.</returns>
        protected bool HasNoticedSub()
        {
            return state == State.Chase;
        }

        /// <summary>Has this enemy's core been extracted? It is sinking and crumbling away.</summary>
        /// <returns>True from Extract until it is destroyed.</returns>
        protected bool IsSinking()
        {
            return state == State.Sinking;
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
            if (state == State.Stunned || state == State.Tugged || state == State.Sinking)
            {
                return;
            }
            stunMeter = Mathf.MoveTowards(stunMeter, 0f, data.stunDecayPerSecond * Time.fixedDeltaTime);
        }

        // ---------------------------------------------------------------- Visuals

        // On the rope: tired tint, the move's warning color when a move is coming, and flashes. Otherwise the normal
        // colors, plus a flash that may still be fading (e.g. while sinking). The stun shows on the bar and the
        // Stun Effect instead (UpdateStunLooks). On top of all of it, the red Hurt Color tint right after a weapon
        // hit, fading back to nothing over Hurt Time. While sinking, it darkens (burnt) and fades out (GetBurnt).
        private void UpdateColor()
        {
            flashAmount = Mathf.MoveTowards(flashAmount, 0f, FlashFadeSpeed * Time.deltaTime);

            Color hurtTint = Color.white;   // white = no tint
            if (Time.time < hurtUntil && hurtTime > 0f)
            {
                float hurtLeft = (hurtUntil - Time.time) / hurtTime;   // 1 = just hit, 0 = over
                hurtTint = Color.Lerp(Color.white, hurtColor, hurtLeft);
            }

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                Color color;
                if (state == State.Tugged)
                {
                    Color tugColor = Color.Lerp(normalColors[i], normalColors[i] * TugTiredTint, tugTiredness);
                    tugColor = Color.Lerp(tugColor, tugWarningColor, tugWarning);
                    color = Color.Lerp(tugColor, flashColor, flashAmount);
                }
                else
                {
                    color = Color.Lerp(normalColors[i], attackWarningColor, attackWarning);
                    color = Color.Lerp(color, flashColor, flashAmount);
                }
                color *= hurtTint;   // a tint multiplies, like the sprite's own colour
                if (state == State.Sinking)
                {
                    color = GetBurnt(color);
                }
                spriteRenderers[i].color = color;
            }
        }

        // Sinking: how far it has crumbled away. Darkens to BurntTint in the first half of Fade Time, and fades out
        // (slowly at first, then faster) over the whole of it.
        private Color GetBurnt(Color color)
        {
            float gone = 1f;   // 0 = just extracted, 1 = gone
            if (data.fadeTime > 0f)
            {
                gone = 1f - Mathf.Clamp01(sinkTimeLeft / data.fadeTime);
            }

            float alpha = color.a * (1f - gone * gone);
            color = Color.Lerp(color, color * BurntTint, Mathf.Clamp01(gone * 2f));
            color.a = alpha;
            return color;
        }

        // Sinking: ash specks drift up off every drawn part while it crumbles away (Effects.Ash). Each part on its
        // own, so a creature that falls apart (the worm) sheds ash from its pieces, not the water between them.
        private void UpdateAsh()
        {
            if (state != State.Sinking)
            {
                return;
            }
            if (ashOwed == null)
            {
                ashOwed = new float[spriteRenderers.Length];
            }

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                SpriteRenderer part = spriteRenderers[i];
                if (!part.enabled || !part.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Bounds art = part.bounds;
                float size = Mathf.Clamp(art.size.x * art.size.y, 0.25f, 3f);
                Effects.Ash(art, AshPerSecond * size, ref ashOwed[i]);
            }
        }

        // The bar fills as hits add up and drains as a stun wears off; the Stun Effect plays while stunned.
        // On the rope or sinking the stun no longer counts, so neither shows.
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

        /// <summary>
        /// Tints the whole creature toward a warning color, for species that telegraph an attack (e.g. the Crawler
        /// winding up a leap). It stays until changed, so call it with 0 when the attack is over. Only looks, and
        /// only off the rope (on the rope the TugProfile's warning colors are used). Hurt and flash tints still show.
        ///
        /// Example (in Crawler, every physics step of a wind-up):  ShowAttackWarning(windUpDone, windUpColor);
        /// </summary>
        /// <param name="amount">0 = normal colors, 1 = fully the warning color. Clamped to 0..1.</param>
        /// <param name="color">The warning color.</param>
        protected void ShowAttackWarning(float amount, Color color)
        {
            attackWarning = Mathf.Clamp01(amount);
            attackWarningColor = color;
        }

        /// <summary>
        /// Shows one attack frame and holds it, instead of playing the attack frames by time. For species whose
        /// attack frames must follow their own moves (e.g. the Crawler: crouch during the wind-up, the jump along
        /// the flight). It stays until changed, so call it with -1 when the attack is over. Stunned and extracted
        /// pictures still win. Call it every frame in Update (before base.Update) or whenever the frame changes.
        ///
        /// Example (in Crawler.Update):  ShowAttackFrame(GetLeapFrame());
        /// </summary>
        /// <param name="frame">Which attack frame, 0 = the first. -1 = back to normal (idle frames).</param>
        protected void ShowAttackFrame(int frame)
        {
            chosenAttackFrame = frame;
        }

        /// <summary>
        /// How many attack frames this creature has: the most any of its art parts has.
        ///
        /// Example (in Crawler):  int last = GetAttackFrameCount() - 1;
        /// </summary>
        /// <returns>0 if no part has attack frames.</returns>
        protected int GetAttackFrameCount()
        {
            int most = 0;
            for (int i = 0; i < artParts.Length; i++)
            {
                most = Mathf.Max(most, artParts[i].attackFrames.Length);
            }
            return most;
        }

        // ---------------------------------------------------------------- Animation

        /// <summary>
        /// Plays every art part's Attack Frames once, from the first frame (then the idle loop again).
        /// For species with an attack moment, e.g. the coral when it shoots. Only looks.
        ///
        /// Example (in Coral.Shoot):  PlayAttackAnimation();
        /// </summary>
        protected void PlayAttackAnimation()
        {
            attackStartTime = Time.time;
        }

        // Remembers each art part's prefab picture, used when the part has no idle frames (e.g. the worm's plain
        // body pieces), so it gets its picture back after being hurt or stunned. Also picks this creature's offset.
        private void RememberPrefabSprites()
        {
            prefabSprites = new Sprite[artParts.Length];
            for (int i = 0; i < artParts.Length; i++)
            {
                if (artParts[i].renderer != null)
                {
                    prefabSprites[i] = artParts[i].renderer.sprite;
                }
            }
            animationOffset = Random.value * 10f;
        }

        // Every frame, each art part shows one picture: extracted (while sinking), else stunned, else the attack
        // frame, else the idle frame (or the prefab picture). Time.time stops while the world is frozen, so the
        // animation pauses too. (Being hurt is a tint, in UpdateColor, not a picture.)
        private void UpdateAnimation()
        {
            int attackFrame = -1;   // -1 = no attack playing
            if (chosenAttackFrame >= 0)
            {
                attackFrame = chosenAttackFrame;
            }
            else if (attackStartTime >= 0f)
            {
                attackFrame = Mathf.FloorToInt((Time.time - attackStartTime) * framesPerSecond);
            }            int idleFrame = Mathf.FloorToInt((Time.time + animationOffset) * framesPerSecond);

            for (int i = 0; i < artParts.Length; i++)
            {
                ArtPart part = artParts[i];
                if (part.renderer == null)
                {
                    continue;
                }

                Sprite picture = prefabSprites[i];
                if (state == State.Sinking && part.extractedSprite != null)
                {
                    picture = part.extractedSprite;
                }
                else if (state == State.Stunned && part.stunnedSprite != null)
                {
                    picture = part.stunnedSprite;
                }
                else if (attackFrame >= 0 && attackFrame < part.attackFrames.Length)
                {
                    picture = part.attackFrames[attackFrame];
                }
                else if (part.idleFrames.Length > 0)
                {
                    picture = part.idleFrames[idleFrame % part.idleFrames.Length];
                }
                part.renderer.sprite = picture;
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
