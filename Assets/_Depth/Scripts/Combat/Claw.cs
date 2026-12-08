using System.Collections.Generic;
using Depths.Enemies;
using Depths.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// The extraction claw. Launched by the sub on a line. It owns the claw's journey:
    ///   - Flying:  flies straight out. Passes THROUGH enemy bodies and only reacts to their core
    ///              (weak point). Core of a STUNNED enemy this claw can hold (its weapon's Claw Kind = the
    ///              enemy's Extracted By, e.g. the Hook for crabs and worms) = latch. Core of an awake enemy, of
    ///              one this claw can't hold, a wall, or reaching clawRange = miss, reel back empty.
    ///   - Latched: tug of war. The rules live in TugDuel; the claw starts it, runs it every physics
    ///              step and ends it: won = the core comes out, lost = the creature breaks free.
    ///   - Reeling: flies back to the sub. If extraction succeeded it carries the core (the Core Sprite,
    ///              shown at the claw's tip), whose salvage is added to the sub on arrival, and the creature sinks and crumbles away.
    /// Its numbers come from the WeaponData that launched it, the creature's from its TugProfile.
    /// Its looks too: the weapon's Claw Sprite replaces the prefab's art, and its Chain Sprite the plain line
    /// (both optional). After it leaves, the claw hangs along the end of the rope (but never faces the sub), and the
    /// drawn rope always ends at the claw's back.
    ///
    /// The rope is tied to the mouth of the weapon's barrel (the weapon's Rope Start from the turret's center, along
    /// the aim), and the claw reels back to where the loaded weapon draws it (Muzzle Distance). So the rope also
    /// decides where the turret may point (LimitAim): straight at the claw while the rope is tight, and only as far
    /// as the slack allows while it isn't.
    /// How the rope looks is in Claw.Rope.cs, the kicks at the big moments of a duel in Claw.Effects.cs.
    ///
    /// Prefab setup: Layer = PlayerProjectile. Rigidbody2D (Gravity Scale 0, Collision Detection
    /// Continuous), a small collider with Is Trigger on, a LineRenderer (world space, its width
    /// is the width of a slack rope), Core Layers = Core, Core Sprite = Art/Projectiles/core, and the art on a
    /// child named Visuals (pointing RIGHT).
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

        [Header("Carried core")]
        [Tooltip("The art of an extracted core. The claw holds it at its tip on the way back. Empty = no core shown.")]
        [SerializeField] private Sprite coreSprite;

        [Tooltip("How big the carried core is drawn, in units (its widest side).")]
        [SerializeField] private float coreSize = 0.5f;

        [Tooltip("How far in front of the claw's center the core sits, in units: move it until it sits in the claw's tip.")]
        [SerializeField] private float coreTipOffset = 0.25f;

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

        [Tooltip("Sound that plays when duel is won")]
        [SerializeField] private AudioClip DuelWinClip;

        // How close the reeling claw must get to the end of the weapon to count as "back". Small, so it is put
        // away exactly where the turret draws it.
        private const float ArriveDistance = 0.1f;

        // Drawing order, back to front: the sub's hull (0), the rope (1), the claw's art (2), the carried core (3),
        // the weapon on the turret (4), sparks (5). The rope and claw orders are set on the prefab's renderers.
        private const int CoreSortingOrder = 3;

        // The name of the child object that holds the claw's art.
        private const string VisualsName = "Visuals";

        // The weapon art is drawn pointing down; the claw points right. Turning it this far lines them up.
        private const float WeaponArtTurn = 90f;

        // How the claw hangs on the rope (FaceAlongRope): how far back along the rope it looks to see which way the
        // rope runs (units), how far it may turn from pointing straight away from the sub (degrees: 90 = never toward
        // it), and how fast it turns (degrees per second).
        private const float RopeLookBack = 0.6f;
        private const float ClawMaxTurnFromSub = 90f;
        private const float ClawTurnSpeed = 720f;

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
        private Vector2[] ropeShown;     // Rope: where each point is drawn this frame
        private List<SpriteRenderer> chainPieces = new List<SpriteRenderer>(); // Rope: the chain art, if the weapon has one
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

            UseWeaponArt();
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

        /// <summary>
        /// Which kind of claw this is (from the weapon that fired it).
        ///
        /// Example:  if (claw.GetKind() == ClawKind.Hook) { /* a crab or a worm */ }
        /// </summary>
        /// <returns>Harpoon or Hook.</returns>
        public ClawKind GetKind()
        {
            return weapon.clawKind;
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
        /// Where the turret may point while this claw is out. The rope is tied to the end of the weapon, so turning
        /// the turret moves the rope's end:
        ///   - Rope tight (flying, reeling, or stretched in a tug of war): straight at the claw. The mouse can't turn it.
        ///   - Rope slack: where the player aims, but turned back just enough that the weapon's end doesn't pull
        ///     the rope tight again.
        /// The sub calls it every frame while the claw is out, after reading the mouse.
        ///
        /// Example (in Submarine):  aimDirection = activeClaw.LimitAim(aimDirection, turret.position);
        /// </summary>
        /// <param name="wanted">The direction the player aims in (length 1).</param>
        /// <param name="turretPosition">The turret's center, in world space.</param>
        /// <returns>The direction the turret may point in (length 1).</returns>
        public Vector2 LimitAim(Vector2 wanted, Vector2 turretPosition)
        {
            Vector2 toClaw = (Vector2)transform.position - turretPosition;
            float distance = toClaw.magnitude;
            if (distance < 0.0001f)
            {
                return wanted; // The claw is right on the turret: nothing to follow.
            }
            Vector2 atClaw = toClaw / distance;

            float barrel = weapon.ropeStart;   // from the turret's center to where the rope is tied
            if (duel == null || barrel <= 0f)
            {
                return atClaw; // Flying or reeling: the rope is always tight.
            }

            // The rope reaches from the weapon's end to the claw. Pointed straight at the claw, the weapon's end is
            // "barrel" closer to it than the turret's center, so the rope from there is that much shorter. Turning
            // the turret moves the end away from the claw; it may turn as far as the rope still reaches.
            float ropeFromEnd = duel.GetRopeLength() - barrel;
            float cosLimit = (distance * distance + barrel * barrel - ropeFromEnd * ropeFromEnd) / (2f * distance * barrel);
            if (cosLimit >= 1f)
            {
                return atClaw;                 // Tight: no room to turn.
            }
            if (cosLimit <= -1f)
            {
                return wanted;                 // So much slack the turret can point anywhere.
            }

            float limit = Mathf.Acos(cosLimit) * Mathf.Rad2Deg;
            float angle = Mathf.Clamp(Vector2.SignedAngle(atClaw, wanted), -limit, limit);
            return Quaternion.Euler(0f, 0f, angle) * atClaw;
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

        // After everything has moved this frame: keep the claw hooked on the core, turn it along the rope, and
        // draw the rope. The creature says where: a species whose art swings takes the rope's end along.
        // Only looks: the duel uses the real core.
        private void LateUpdate()
        {
            if (state == State.Latched && latchedEnemy != null)
            {
                transform.position = latchedEnemy.GetHookPosition();
            }

            BuildShownRope();                  // Claw.Rope.cs
            FaceAlongRope();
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
                if (enemy.IsStunned() && enemy.GetExtractedBy() == weapon.clawKind)
                {
                    Latch(enemy, other.transform);
                }
                else
                {
                    // Awake, or the wrong claw (e.g. the Harpoon on a crab): it bounces off the core.
                    StartReeling();
                }
            }
            else if (enemy == null)
            {
                StartReeling(); // Hit a wall or something else solid.
            }
            // An enemy's body (not its core): fly on through.
        }

        // ---------------------------------------------------------------- Looks

        // Puts the weapon's claw art on the Visuals child, in place of the prefab's own art. Called once by Launch.
        // The art is drawn like the turret art (pointing down, full size), so it is turned to point right
        // and shown at its own size.
        private void UseWeaponArt()
        {
            if (weapon.clawSprite == null)
            {
                return; // Keep the prefab's art.
            }

            Transform visuals = transform.Find(VisualsName);
            if (visuals == null || visuals.GetComponent<SpriteRenderer>() == null)
            {
                Debug.LogError("Claw: the prefab needs a child named " + VisualsName + " with a SpriteRenderer.");
                return;
            }

            visuals.GetComponent<SpriteRenderer>().sprite = weapon.clawSprite;
            visuals.localPosition = Vector3.zero;
            visuals.localRotation = Quaternion.Euler(0f, 0f, WeaponArtTurn);
            visuals.localScale = Vector3.one;
        }

        // Once it no longer flies (latched or reeling), the claw hangs on the end of the rope: it points the way the
        // last stretch of drawn rope runs into it (measured RopeLookBack along the rope, so one wobbling point
        // can't flip it). Two limits:
        //   - It never faces the sub: at most ClawMaxTurnFromSub away from pointing straight away from it.
        //   - It turns at most ClawTurnSpeed, so it swings round instead of jumping.
        // While flying it keeps pointing where it was fired. Only looks. Needs this frame's drawn rope (BuildShownRope).
        private void FaceAlongRope()
        {
            if (state == State.Flying)
            {
                return;
            }

            Vector2 clawPoint = transform.position;
            Vector2 alongRope = clawPoint - GetPointAlongRope(RopeLookBack, out _);
            Vector2 awayFromSub = clawPoint - (Vector2)sub.transform.position;
            if (alongRope.sqrMagnitude < 0.0001f || awayFromSub.sqrMagnitude < 0.0001f)
            {
                return; // Too close to tell: keep the last direction.
            }

            float turnFromSub = Mathf.Clamp(Vector2.SignedAngle(awayFromSub, alongRope), -ClawMaxTurnFromSub, ClawMaxTurnFromSub);
            float wanted = Mathf.Atan2(awayFromSub.y, awayFromSub.x) * Mathf.Rad2Deg + turnFromSub;
            float angle = Mathf.MoveTowardsAngle(transform.eulerAngles.z, wanted, ClawTurnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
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

        /// <summary>
        /// TESTING ONLY (the DevCheats panel, through Submarine.CheatWinTug): fills the tug bar, so the core comes
        /// out on the next physics step, exactly like a won duel.
        ///
        /// Example:  claw.WinTugNow();
        /// </summary>
        /// <returns>true if a duel was running; false if the claw isn't latched.</returns>
        public bool WinTugNow()
        {
            if (duel == null)
            {
                return false;
            }
            duel.GainBar(1f);
            return true;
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
                AudioSource.PlayClipAtPoint(DuelWinClip, transform.position);

                sub.RecordExtractedCreature(latchedEnemy.GetCreatureLogId());   // its creature log page (saved with the dive)
                carriedSalvage = latchedEnemy.Extract();
                PlayMoment(TugMoment.CoreOut);
                ShowCarriedCore();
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

        // Puts the extracted core's art in the claw's tip. It is a child of the claw, so it rides back to the sub
        // with it and disappears with it on arrival. Only looks: the salvage is in carriedSalvage.
        private void ShowCarriedCore()
        {
            if (coreSprite == null)
            {
                return;
            }

            GameObject core = new GameObject("Carried Core");
            core.transform.SetParent(transform, false);
            core.transform.localPosition = Vector3.right * coreTipOffset; // the claw points RIGHT

            SpriteRenderer coreRenderer = core.AddComponent<SpriteRenderer>();
            coreRenderer.sprite = coreSprite;
            coreRenderer.sortingOrder = CoreSortingOrder;

            // Scale the art so its widest side is coreSize units, whatever size the image is.
            Vector3 artSize = coreSprite.bounds.size;
            float widest = Mathf.Max(artSize.x, artSize.y);
            if (widest > 0f)
            {
                core.transform.localScale = Vector3.one * (coreSize / widest);
            }
        }

        // Back to where the loaded weapon draws the claw (Muzzle Distance along the aim). There the turret shows the
        // loaded weapon again, with the claw drawn in the same place.
        private void UpdateReeling()
        {
            Vector2 target = sub.GetPhysicsPosition() + sub.GetAimDirection() * weapon.muzzleDistance;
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
