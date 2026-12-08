using System.Collections.Generic;
using Depths.Combat;
using Depths.Core;
using Depths.Progression;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

namespace Depths.Player
{
    /// <summary>
    /// THE SUB: the player's vehicle. Everything the sub itself does lives in this class.
    ///
    /// Owns: how the sub moves, aims, fires, takes damage, uses air and gets destroyed (the rule for when
    ///       it dies lives only here), and writing the dive's numbers into the RunState.
    /// Never does: decide WHEN things happen in the game (base, launch, end of dive): that is GameFlow.
    ///       The sub doesn't know GameFlow exists. GameFlow controls it from outside with
    ///       SetPlayerControl / SetAutoSteering / SetAutoPath / StartRun, and watches IsDestroyed() /
    ///       RanOutOfOxygen() / HasFinishedAutoPath().
    ///
    /// ONE CLASS, SEVERAL FILES: "partial" lets a class be written in more than one file. The compiler joins
    /// the parts into the one Submarine class, so every file can use every field and method of the others,
    /// and Unity sees a single component. (This file must keep the name Submarine.cs: Unity finds the
    /// component by it, and the Sub prefab points to this file's .meta.)
    ///   - Submarine.cs           (this file) what the sub IS: every field (Inspector and private), the Unity
    ///                            events (what runs each frame) and Control: either the player steers it, or it
    ///                            "holds keys" or glides along a path set from outside (the launch). It starts
    ///                            with NO player control.
    ///   - Submarine.Movement.cs  WASD with a heavy underwater feel (speeds up gradually, drifts after you
    ///                            let go). Horizontal (propeller) and vertical (ballast) are tuned separately.
    ///                            Also the dodge (Space): a burst of speed on a cooldown.
    ///   - Submarine.Weapons.cs   aiming (the turret points at the mouse), the two weapon slots (Q = stun slot,
    ///                            E = extraction slot; pressed again, the slot's other weapon) and firing (left click: a projectile from the stun
    ///                            slot; in the extraction slot, hold to aim the claw inside an arc and let go to
    ///                            fire it, only one claw out at a time). Movement.cs reads IsClawShotCommitted()
    ///                            to slow the sub and block the dodge while a claw shot is aimed or flying.
    ///   - Submarine.Health.cs    the hull (hits, invulnerability after a hit) and the oxygen (drains while
    ///                            the player has control): at 0 the sub is destroyed.
    ///   - Submarine.Visuals.cs   the hull faces where it moves (on the rope: away from the creature while pulling)
    ///                            and shakes while pulling hard; it blinks after a hit; a dash leaves fading
    ///                            afterimages of the hull; bubbles (propeller, dodge, leak when the hull is low)
    ///                            and hull shards (hits, destruction); the deep lamps (the spotlights switch on
    ///                            only deep down); HUD-only values (depth).
    ///   - Submarine.Cheats.cs    testing only: the hooks the DevCheats panel uses (no damage, endless air, no
    ///                            cooldowns, refill, teleport, win the tug). Never called by game code.
    /// This file also applies the player's upgrades when a dive starts (StartRun → "Upgrades" section): the
    /// Inspector values are the starting values (no upgrades), and owned upgrades set some of them for the dive.
    /// Every field stays in this file: the Inspector lists fields in the order they are written, and across
    /// several files that order isn't guaranteed. The other files only hold methods.
    ///
    /// The dive's numbers (hull, oxygen, salvage, depth, weapons) are written into the RunState asset,
    /// where the HUD reads them.
    ///
    /// Setup on the Sub root object, together with a Rigidbody2D (Gravity Scale 0,
    /// Freeze Rotation Z) and a collider. Assign the InputReader and RunState assets, the Turret child,
    /// the Weapon SpriteRenderer (under Turret), the weapons of both slots, the Aim Arc Line (a LineRenderer on a
    /// child of the Sub, not of the Turret, with Use World Space OFF) and its Aim Arc Pointer (a sprite under it), the Aim Camera (a CinemachineCamera child,
    /// see its tooltip) and the hull SpriteRenderer (on Visuals).
    /// The scene also needs a GameFlow, or the sub never gets player control.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public partial class Submarine : MonoBehaviour, IHittable
    {
        /// <summary>
        /// How many weapons each of the two slots (stun, extraction) holds. The HUD, the base's loadout screen
        /// and the saved loadout use it too.
        /// CHANGE CHECKLIST (see ARCHITECTURE.md, "Change the number of weapons per slot"): also change
        /// the Stun Weapons and Extraction Weapons sizes on the Sub prefab, the stun-N / extraction-N elements
        /// in Hud.uxml, and the stun-N-slot / extraction-N-slot buttons in Base.uxml. The keys need no change:
        /// Q / E step through however many weapons a slot has.
        /// </summary>
        public const int WeaponsPerSlot = 2;

        [SerializeField] private InputReader input;

        [Tooltip("The current dive's numbers. The sub writes them, the HUD reads them.")]
        [SerializeField] private RunState run;

        // FormerlySerializedAs keeps the values you already tuned under the old field names.
        [Header("Horizontal movement (A / D, propeller)")]
        [Tooltip("Top left/right speed, in units (meters) per second.")]
        [FormerlySerializedAs("maxSpeed")]
        [SerializeField] private float horizontalMaxSpeed = 6f;

        [Tooltip("How quickly left/right speed builds up while A or D is held. Higher = snappier.")]
        [FormerlySerializedAs("acceleration")]
        [SerializeField] private float horizontalAcceleration = 12f;

        [Tooltip("How quickly left/right speed fades after letting go. Lower = longer drift.")]
        [FormerlySerializedAs("deceleration")]
        [SerializeField] private float horizontalDeceleration = 4f;

        [Header("Vertical movement (W / S, ballast)")]
        [Tooltip("Top up/down speed, in units (meters) per second.")]
        [SerializeField] private float verticalMaxSpeed = 3.5f;

        [Tooltip("How quickly up/down speed builds up while W or S is held. Higher = snappier.")]
        [SerializeField] private float verticalAcceleration = 6f;

        [Tooltip("How quickly up/down speed fades after letting go. Lower = longer drift.")]
        [SerializeField] private float verticalDeceleration = 3f;

        // The dash. Players see it as "Dash"; the code still calls it "dodge" (dodgeSpeed, UpdateDodge, ...).
        [Header("Dash (Space)")]
        [Tooltip("Whether the sub can dash when a dive starts. Off for the real game: the Dash upgrade turns it on " +
                 "(StartRun). Tick it on a test scene's sub to dash without the upgrade.")]
        [SerializeField] private bool hasDash = false;

        [Tooltip("Speed added at once by a dash, in units per second. The sub's normal movement eases it away again.")]
        [SerializeField] private float dodgeSpeed = 6f;

        [Tooltip("Seconds before the sub can dash again.")]
        [SerializeField] private float dodgeCooldown = 1.2f;

        [Tooltip("How many afterimages (faded copies of the hull) a dash leaves along its path. 0 = none.")]
        [Min(0)]
        [SerializeField] private int dashAfterimageCount = 3;

        [Tooltip("Seconds between two afterimages of one dash. The first appears the moment the dash starts.")]
        [SerializeField] private float dashAfterimageInterval = 0.07f;

        [Tooltip("Seconds an afterimage takes to fade away.")]
        [SerializeField] private float dashAfterimageFadeTime = 0.45f;

        [Tooltip("The afterimage's tint. Its alpha is how see-through it starts (0.45 = a bit less than half).")]
        [SerializeField] private Color dashAfterimageColor = new Color(0.85f, 0.93f, 1f, 0.45f);

        [Header("Aiming")]
        [Tooltip("The object that rotates. Place it at the mount point on the hull.")]
        [SerializeField] private Transform turret;

        [Tooltip("Which way the weapon art points before any rotation, in degrees. " +
                 "0 = right, 90 = up, -90 = down. Our weapon sprites are drawn pointing down.")]
        [SerializeField] private float weaponArtAngle = -90f;

        [Header("Weapons")]
        [Tooltip("The stun slot (Q): weapons of Kind Stun. Pressing Q again switches between them. Entries may be empty.")]
        [SerializeField] private WeaponData[] stunWeapons = new WeaponData[WeaponsPerSlot];

        [Tooltip("The extraction slot (E): weapons of Kind Extraction. Pressing E again switches between them. Entries may be empty.")]
        [SerializeField] private WeaponData[] extractionWeapons = new WeaponData[WeaponsPerSlot];

        [Tooltip("The SpriteRenderer on the turret that shows the selected weapon of the active slot.")]
        [SerializeField] private SpriteRenderer weaponRenderer;

        [Header("Claw shot (extraction slot)")]
        [Tooltip("How long left click must be held before the camera zooms in and the arc appears, in seconds. " +
                 "Keep it tiny so aiming feels instant.")]
        [SerializeField] private float aimShowTime = 0.05f;

        [Tooltip("How long left click must be held before letting go fires the claw, in seconds. Letting go sooner " +
                 "only cancels the aim, so a stray click never fires the claw.")]
        [SerializeField] private float fireHoldTime = 0.25f;

        [Tooltip("While a claw shot is aimed, and until the claw latches (or comes back empty), the sub's top speed " +
                 "is multiplied by this, and it can't dodge. 1 = no slowdown.")]
        [SerializeField] private float aimingSpeedFactor = 0.3f;

        [Tooltip("How far from the turret the aiming arc is drawn, in units.")]
        [SerializeField] private float aimArcRadius = 2.5f;

        [Tooltip("Draws the aiming arc: a strip of paper with tick marks (the AimGauge material), bent along the " +
                 "directions the claw can be aimed in. A LineRenderer on a child of the Sub, with Use World Space OFF " +
                 "and Texture Mode Stretch. Its Width is the strip's width.")]
        [SerializeField] private LineRenderer aimArcLine;

        [Tooltip("The rust pointer that slides along the outside of the arc to show the aim. A SpriteRenderer on a " +
                 "child of the Aim Arc Line's object, its sprite drawn pointing left (at the turret).")]
        [SerializeField] private SpriteRenderer aimArcPointer;

        [Tooltip("The zoomed-in camera, switched on only while aiming: a CinemachineCamera child of the Sub (not of " +
                 "the Turret) with no Tracking Target, no Position or Rotation Control, Z = -10, a smaller Lens " +
                 "Orthographic Size than the DiveCamera, and Priority above it. Inactive in the prefab.")]
        [SerializeField] private CinemachineCamera aimCamera;

        [Tooltip("While aiming, the zoomed view is shifted this far toward where the claw is aimed, in units, " +
                 "so the target stays in view. 0 = centered on the sub.")]
        [SerializeField] private float aimCameraLead = 2f;

        [Header("Hull")]
        [Tooltip("Hull points when the dive starts. At 0 the sub is destroyed.")]
        [SerializeField] private float maxHull = 100f;

        [Tooltip("After taking a hit, the sub ignores further hits for this many seconds (and blinks).")]
        [SerializeField] private float invulnerableTime = 0.8f;

        [Header("Oxygen")]
        [Tooltip("Seconds of air when the dive starts. At 0 the dive is over.")]
        [SerializeField] private float maxOxygen = 120f;

        [Header("Visuals")]
        [Tooltip("The hull art. Drawn facing right; flipped when the sub faces left. Everything under it (e.g. the " +
                 "lights) is set up for facing right too, and is mirrored with it.")]
        [SerializeField] private SpriteRenderer hullRenderer;

        [Tooltip("The hull art shown instead while the hull is low (below Leak Below Hull, the same moment the leak " +
                 "starts). Must be drawn like the normal hull art: same size and pivot, facing right. " +
                 "Empty = the hull art never changes.")]
        [SerializeField] private Sprite hurtHullSprite;

        [Tooltip("The hull's tint while it blinks after a hit: strongest right after the hit, back to normal when " +
                 "the blink ends (Invulnerable Time). The same red as the Air & hull tutorial's hits. " +
                 "White = no tint, only the blink.")]
        [SerializeField] private Color hitBlinkColor = new Color(1f, 0.45f, 0.45f, 1f);

        [Tooltip("The hull only turns around once it moves sideways faster than this (units per second). " +
                 "Stops the hull flickering left/right while the sub is nearly still.")]
        [SerializeField] private float facingSpeedThreshold = 0.3f;

        [Tooltip("How far the hull and weapon art shake while the player pulls against a fully loaded rope, in units. " +
                 "A looser rope shakes it less. 0 = no shake.")]
        [SerializeField] private float pullShake = 0.06f;

        [Header("Bubbles and shards")]
        [Tooltip("Bubbles per second from the propeller at top speed: fewer when slower, none while the sub drifts. " +
                 "0 = none.")]
        [SerializeField] private float thrusterBubbles = 30f;

        [Tooltip("How many bubbles a dodge throws out behind the sub.")]
        [SerializeField] private int dodgeBubbles = 25;

        [Tooltip("How many hull shards a hit knocks off, with a puff of half as many bubbles. When the sub is " +
                 "destroyed it bursts with three times as many.")]
        [SerializeField] private int hitShards = 12;

        [Tooltip("Below this much hull (0.35 = 35%) the sub looks badly damaged: air leaks out of a crack in the " +
                 "hull (a thin stream of bubbles, faster the lower the hull) and the hull art changes to Hurt Hull " +
                 "Sprite. 0 = never.")]
        [Range(0f, 1f)]
        [SerializeField] private float leakBelowHull = 0.35f;

        [Tooltip("Bubbles per second the leak lets out when the hull is almost gone.")]
        [SerializeField] private float leakBubbles = 12f;

        [Tooltip("The bubbles' color; alpha = how visible they are.")]
        [SerializeField] private Color bubbleColor = new Color(0.8f, 0.92f, 1f, 0.7f);

        [Tooltip("The shards' colors, like the hull's paint: each shard is one or the other.")]
        [SerializeField] private Color shardColor = new Color(0.85f, 0.88f, 0.9f);
        [SerializeField] private Color shardAccentColor = new Color(0.95f, 0.55f, 0.15f);

        [Header("Lamps")]
        [Tooltip("The lamps that only shine deep down (the spotlights): off at the surface, they come on as the sub " +
                 "goes deeper. Lights under the sub that are NOT in this list (the warm light in the viewport) are " +
                 "always on. Each lamp's full brightness is its own Intensity, as set on the prefab.")]
        [SerializeField] private Light2D[] deepLamps;

        [Tooltip("The depth, in metres, where the deep lamps start to come on (1 unit = 1 metre; the surface is 0).")]
        [SerializeField] private float lampsOnDepth = 40f;

        [Tooltip("How many metres deeper than Lamps On Depth they are fully on. They brighten smoothly in between, " +
                 "and dim the same way when the sub comes back up.")]
        [SerializeField] private float lampsFadeDistance = 10f;

        [Header("Audio Non-Constant")]
        [SerializeField] private AudioSource sfxSource;

        [Tooltip("Sound when sub is hit by an entity.")]
        [SerializeField] private AudioClip hitSound;
        [Tooltip("Sound when the sub shoots the Gun.")]
        [SerializeField] private AudioClip GunSound;
        [Tooltip("Sound when the sub shoots the Torpedo.")]
        [SerializeField] private AudioClip TorpedoSound;
        [Tooltip("Sound when the sub uses the boost.")]
        [SerializeField] private AudioClip boostSound;
        [Tooltip("Sound when the sub dies.")]
        [SerializeField] private AudioClip deathsound;
        [Tooltip("Sound when the sub SwitchesWeapon.")]
        [SerializeField] private AudioClip WswitchSound;

        [Header("Movement Audio")]
        [SerializeField] private AudioSource engineSource;
        [Tooltip("Sound when the sub moves .")]
        [SerializeField] private AudioClip movementSound;

        [Header("Hook Reel Audio")]
        [SerializeField] private AudioSource hookAudioSource;
        [Tooltip("Sound when the sub shoots the hook.")]
        [SerializeField] private AudioClip hookSound;


        /// <summary>
        /// The player's sub that is currently in the scene, or null if there is none.
        /// Enemies use it to know whom to chase; GameFlow and the BaseScreen use it to find the sub.
        ///
        /// Example:  if (Submarine.Current != null) target = Submarine.Current.transform.position;
        /// </summary>
        public static Submarine Current { get; private set; }

        // What the sub remembers while it plays. The comment says which file mostly uses it.
        private Rigidbody2D body;                    // all files
        private Camera mainCamera;                   // Weapons (aiming)
        private Vector2 aimDirection = Vector2.right; // Weapons
        private WeaponKind activeSlot;               // Weapons; the slot left click fires (Q / E)
        private int selectedStunWeapon;              // Weapons; index into stunWeapons
        private int selectedExtractionWeapon;        // Weapons; index into extractionWeapons
        private float nextStunFireTime;              // Weapons; shared by both stun weapons
        private float nextExtractionFireTime;        // Weapons
        private float nextDodgeTime;                 // Movement; Visuals (the HUD's dodge bar)
        private int dodgeCount;                      // Movement
        private int dashAfterimagesLeft;             // Movement starts a dash's afterimages; Visuals places them
        private float nextDashAfterimageTime;        // Visuals; when the next afterimage of this dash appears
        private SpriteRenderer[] dashAfterimages;    // Visuals; the copies of the hull, reused dash after dash
        private float[] dashAfterimageStartTimes;    // Visuals; when each one appeared (it fades from then)
        private int nextDashAfterimage;              // Visuals; which copy the next afterimage uses
        private float accelerationBoost = 1f;        // Movement; used up by the next physics step
        private Claw activeClaw;                     // Weapons; the claw that is out right now, or null
        private float aimHoldStartTime = -1f;        // Weapons; when left click went down in the extraction slot; -1 = not held
        private bool isAiming;                       // Weapons; the claw is being aimed inside the arc
        private Vector2 aimArcCenter;                // Weapons; the middle of the arc (the aim when aiming started)
        private float aimArcHalfAngle;               // Weapons; how far the aim may turn from the middle, in degrees
        private Collider2D aimCameraBounds;          // Weapons; the room the aim camera stays inside (null = the sea)
        private float aimCameraSize = -1f;           // Weapons; the aim camera's Orthographic Size as set on the prefab; -1 = not read yet
        private float invulnerableUntil;             // Health; Visuals (the blink)
        private Color normalHullColor;               // Visuals; the hull's color without a flash
        private Sprite normalHullSprite;             // Visuals; the hull art as set on the prefab (not hurt)
        private Color hullFlashColor;                // Visuals
        private float hullFlashAmount;               // Visuals; 0 = no flash, 1 = a flash just started
        private Vector3 hullRestPosition;            // Visuals; where the hull art sits when it isn't shaking
        private Vector3 weaponRestPosition;          // Visuals; the same for the weapon art, on the turret
        private Transform[] hullAttachments;         // Visuals; everything under the hull art (the lights), mirrored with it
        private Vector3[] attachmentRestPositions;   // Visuals; where each sits when the sub faces right
        private Quaternion[] attachmentRestRotations; // Visuals; how each is turned when the sub faces right
        private bool attachmentsMirrored;            // Visuals; true while they are set up for facing left
        private ParticleSystem bubbleSystem;         // Visuals; every bubble the sub makes (propeller, dodge, hits, leak)
        private ParticleSystem shardSystem;          // Visuals; the hull shards hits knock off
        private float[] deepLampIntensities;         // Visuals; each deep lamp's full brightness, as set on the prefab
        private float thrusterBubblesOwed;           // Visuals; propeller bubbles due but not made yet (a fraction each frame)
        private float leakBubblesOwed;               // Visuals; the same for the leak
        private bool underwaterLastFrame;            // Visuals; was the hull below the sea surface last frame (for the splash)
        private bool runStarted;                     // this file (StartRun); Visuals: false at the base, where the RunState still holds the last dive's hull
        private bool isDestroyed;                    // Health; checked everywhere
        private bool ranOutOfOxygen;                 // Health; why it was destroyed: true = air, false = hull
        private bool playerControl;                  // this file; starts false: the sub only moves once SetPlayerControl(true) is called
        private Vector2 autoSteering;                // this file; the keys "held" while the player isn't in control
        private Vector2[] autoPath;                  // this file; Movement; the points the sub glides along by itself, or null
        private float autoPathSpeed;                 // Movement; the cruising speed along autoPath, in units per second
        private float autoPathLength;                // this file; Movement; the whole length of autoPath, in units
        private float autoPathTravelled;             // this file; Movement; how far along autoPath the sub is, in units
        private float dashWindowBonus;               // this file (upgrades); seconds added to every duel's dodge window
        private bool cheatNoDamage;                  // Cheats; Health: hits still push, but take no hull
        private bool cheatInfiniteAir;               // Cheats; Health: the air doesn't drain
        private bool cheatNoCooldowns;               // Cheats; Weapons: both slots fire again right away

        // The sub has finished its auto path once it is this close to the last point, in units.
        private const float AutoPathEndDistance = 0.3f;
        // The slowest the sub glides along its auto path (Movement), in units per second.
        private const float MinAutoPathSpeed = 0.2f;

        // ---------------------------------------------------------------- Unity events

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            mainCamera = Camera.main;
            normalHullColor = hullRenderer.color;
            normalHullSprite = hullRenderer.sprite;
            hullRestPosition = hullRenderer.transform.localPosition;
            weaponRestPosition = weaponRenderer.transform.localPosition;
            RememberHullAttachments();         // Submarine.Visuals.cs
            CreateDashAfterimages();           // Submarine.Visuals.cs
            CreateBubblesAndShards();          // Submarine.Visuals.cs
            RememberDeepLamps();               // Submarine.Visuals.cs

            CheckWeaponSetup();               // Submarine.Weapons.cs
            ResetWeaponSelection();            // Submarine.Weapons.cs; shows the first stun weapon on the turret
            StopAiming();                      // Submarine.Weapons.cs; hides the aiming arc
        }

        // While the player's sub exists in the scene, it is the one enemies chase.
        // (Input is switched on only by SetPlayerControl(true).)
        private void OnEnable()
        {
            Current = this;
        }

        // Also runs when you exit Play mode, so Current never points to a sub from an old Play session.
        private void OnDisable()
        {
            input.DisableGameplayInput();
            if (Current == this)
            {
                Current = null;
            }
        }

        // The afterimages aren't children of the sub (they stay where it was), so they go away with it here.
        private void OnDestroy()
        {
            DestroyDashAfterimages();          // Submarine.Visuals.cs
        }

        // Physics goes in FixedUpdate, which runs in step with the physics engine.
        private void FixedUpdate()
        {
            if (isDestroyed)
            {
                return;
            }
            UpdateMovement();                  // Submarine.Movement.cs
        }

        // Everything the player sees goes in Update, which runs once per rendered frame.
        private void Update()
        {
            UpdateDashAfterimages();           // Submarine.Visuals.cs; first, so the last ones still fade if the sub is destroyed

            if (isDestroyed)
            {
                return;
            }
            // Only the player aims, fires and dodges (not at the base or during the launch).
            if (playerControl)
            {
                UpdateAiming();                // Submarine.Weapons.cs
                UpdateWeapons();               // Submarine.Weapons.cs; after aiming, so shots use this frame's aim
                UpdateDodge();                 // Submarine.Movement.cs
            }

            UpdateOxygen();                    // Submarine.Health.cs
            UpdateRunDisplayValues();          // Submarine.Visuals.cs
            UpdateFacing();                    // Submarine.Visuals.cs
            MirrorHullAttachments();           // Submarine.Visuals.cs; after facing, so the lights turn with the hull
            UpdateTurretArt();                // Submarine.Visuals.cs
            UpdatePullShake();                 // Submarine.Visuals.cs
            UpdateHurtHullArt();               // Submarine.Visuals.cs
            UpdateHullFlash();                 // Submarine.Visuals.cs
            UpdateDamageBlink();               // Submarine.Visuals.cs
            UpdateBubbles();                   // Submarine.Visuals.cs
            UpdateDeepLamps();                 // Submarine.Visuals.cs
        }

        // Called by Unity on the first physics step the sub touches another collider.
        private void OnCollisionEnter2D(Collision2D collision)
        {
            TouchEnemy(collision);             // Submarine.Health.cs
        }

        // Called by Unity on every following physics step while the sub keeps touching it.
        private void OnCollisionStay2D(Collision2D collision)
        {
            TouchEnemy(collision);             // Submarine.Health.cs
        }

        // ---------------------------------------------------------------- Control (used by GameFlow)

        /// <summary>
        /// Starts a new dive in the RunState: full hull and air, no salvage, this sub's weapons,
        /// the stun slot active and the first weapon of each slot selected. GameFlow calls it when the dive begins.
        ///
        /// First it applies the player's upgrades, in this order:
        ///   1. every equipped weapon is swapped for a copy of itself (UseWeaponCopies), so the upgrades
        ///      change the copies and never the WeaponData assets;
        ///   2. each change sets one value (ApplyUpgradeChange), in list order: a later change to the same
        ///      value wins (so the highest owned Hull level is the one that counts);
        ///   3. the RunState gets the upgraded hull, air and weapons.
        /// The sub doesn't know where the changes come from (GameFlow asks the UpgradeTree for them).
        /// The scene reloads after every dive, so each dive starts again from the Sub prefab's values.
        ///
        /// Example:  sub.StartRun(upgradeTree.GetOwnedChanges(profile));
        /// </summary>
        /// <param name="upgradeChanges">The changes of every owned upgrade, in list order.
        /// Empty or null = no upgrades (a new player, or a test scene without an UpgradeTree).</param>
        public void StartRun(List<UpgradeChange> upgradeChanges)
        {
            UseWeaponCopies();
            if (upgradeChanges != null)
            {
                foreach (UpgradeChange change in upgradeChanges)
                {
                    ApplyUpgradeChange(change);
                }
            }

            run.StartRun(maxHull, maxOxygen, stunWeapons, extractionWeapons);
            run.HasDash = hasDash;
            ResetWeaponSelection();
            runStarted = true;
        }

        /// <summary>
        /// Seconds the Reflex upgrade adds to every creature's dodge window in a duel. 0 without it.
        /// Set when the dive starts (StartRun).
        ///
        /// Example (in TugDuel):  return sub.GetDashWindowBonus();
        /// </summary>
        /// <returns>Seconds to add, 0 or more.</returns>
        public float GetDashWindowBonus()
        {
            return dashWindowBonus;
        }

        /// <summary>
        /// Whether the sub can dash this dive (the Dash upgrade, or Has Dash ticked on a test sub).
        ///
        /// Example:  if (!sub.HasDash()) { /* a duel move can't be answered with a dash */ }
        /// </summary>
        /// <returns>true if Space dashes.</returns>
        public bool HasDash()
        {
            return hasDash;
        }

        /// <summary>
        /// Gives the sub to the player (true) or takes it away (false). Without player control the sub
        /// ignores WASD, the mouse and firing, uses no air, and steers with the keys set by SetAutoSteering.
        /// The sub starts WITHOUT player control. GameFlow calls this: off at the base and during the launch,
        /// on when the dive begins. Ignored after the sub is destroyed.
        ///
        /// Example:  sub.SetPlayerControl(false);
        /// </summary>
        /// <param name="on">true = the player steers, aims and fires; false = they can't.</param>
        public void SetPlayerControl(bool on)
        {
            if (isDestroyed)
            {
                return;
            }

            playerControl = on;
            StopAiming();                      // Submarine.Weapons.cs; a held aim doesn't survive losing control
            if (on)
            {
                input.EnableGameplayInput();
            }
            else
            {
                input.DisableGameplayInput();
            }
        }

        /// <summary>
        /// The keys the sub "holds" while the player isn't in control, like WASD.
        /// The sub drives with its normal movement code, so when the player takes over it keeps its speed:
        /// the launch from the base into the sea looks like one smooth move.
        ///
        /// Example:  sub.SetAutoSteering(new Vector2(1f, -1f));   // right + down
        /// </summary>
        /// <param name="keys">Each axis -1, 0 or 1. (0, 0) = no keys: the sub coasts to a stop and holds still.</param>
        public void SetAutoSteering(Vector2 keys)
        {
            autoSteering = keys;
            autoPath = null;
        }

        /// <summary>
        /// Makes the sub glide along a path by itself while the player isn't in control: through the points in
        /// order, speeding up gently at the start and slowing down to stop right on the last point.
        /// For a smooth curve, give many points close together. Walls still stop the sub.
        /// Replaces SetAutoSteering until SetAutoSteering is called again. GameFlow uses it for the launch.
        ///
        /// Example:  sub.SetAutoPath(new Vector2[] { sub.GetPhysicsPosition(), new Vector2(20f, -22f) }, 5f);
        /// </summary>
        /// <param name="points">The path, in world units. The first point should be where the sub is now.
        /// At least 2 points.</param>
        /// <param name="speed">The cruising speed along the path, in units per second.</param>
        public void SetAutoPath(Vector2[] points, float speed)
        {
            autoPath = points;
            autoPathSpeed = speed;
            autoPathTravelled = 0f;
            autoPathLength = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                autoPathLength += Vector2.Distance(points[i - 1], points[i]);
            }
            autoSteering = Vector2.zero;       // no keys "held" while gliding (GetMoveInput reports none)
        }

        /// <summary>
        /// Whether the sub has reached the end of the path given to SetAutoPath (it stops there).
        ///
        /// Example:  if (sub.HasFinishedAutoPath()) { /* the launch is over */ }
        /// </summary>
        /// <returns>true once it is at the last point; false while on the way, or if no path is set.</returns>
        public bool HasFinishedAutoPath()
        {
            if (autoPath == null)
            {
                return false;
            }
            Vector2 lastPoint = autoPath[autoPath.Length - 1];
            return autoPathTravelled >= autoPathLength
                && Vector2.Distance(body.position, lastPoint) <= AutoPathEndDistance;
        }

        // Which keys are "held" this moment: the player's WASD, or the auto steering set from outside.
        // Movement uses it, and so does GetMoveInput() for the claw.
        private Vector2 GetSteering()
        {
            if (playerControl)
            {
                return input.GetMove();
            }
            return autoSteering;
        }

        //Method to play the given sound effects
        private void PlaySound(AudioClip clip, float volume)
        {
            if (sfxSource != null && clip != null)
            {
                sfxSource.PlayOneShot(clip, volume);
            }
        }

        // ---------------------------------------------------------------- Upgrades (applied by StartRun)

        // Swaps every equipped weapon for a copy of itself. Upgrades then change the copies, never the WeaponData
        // assets: a changed asset would keep the change on disk (in the Editor, even after Play stops) and would
        // be upgraded again on the next dive. The copies keep the same id, so the saved loadout and the HUD see
        // the same weapons. They are gone when the scene reloads after the dive.
        private void UseWeaponCopies()
        {
            CopyWeapons(stunWeapons);
            CopyWeapons(extractionWeapons);
        }

        private void CopyWeapons(WeaponData[] weapons)
        {
            for (int i = 0; i < weapons.Length; i++)
            {
                if (weapons[i] != null)
                {
                    weapons[i] = Instantiate(weapons[i]);
                }
            }
        }

        // Sets the one value a change is about. With GetStartingValue below, the only place that knows which field
        // each UpgradeStat sets: a new stat needs a case in both (CHANGE CHECKLIST, see ARCHITECTURE.md "Add an upgrade").
        // A change to a weapon the sub isn't carrying does nothing (e.g. a Torpedo upgrade while the torpedo
        // stays at the base).
        private void ApplyUpgradeChange(UpgradeChange change)
        {
            if (change == null)
            {
                return;
            }

            // The sub's own stats.
            if (!UpgradeTree.IsWeaponStat(change.stat))
            {
                switch (change.stat)
                {
                    case UpgradeStat.MaxHull:
                        maxHull = change.value;
                        break;
                    case UpgradeStat.MaxOxygen:
                        maxOxygen = change.value;
                        break;
                    case UpgradeStat.DashCooldown:
                        dodgeCooldown = change.value;
                        break;
                    case UpgradeStat.DashSpeed:
                        dodgeSpeed = change.value;
                        break;
                    case UpgradeStat.DashWindowBonus:
                        dashWindowBonus = change.value;
                        break;
                    case UpgradeStat.HasDash:
                        hasDash = change.value > 0f;
                        break;
                    default:
                        Debug.LogWarning("Submarine: the upgrade stat " + change.stat + " has no case in " +
                                         "ApplyUpgradeChange, so it does nothing.", this);
                        break;
                }
                return;
            }

            // Weapon stats: they change the sub's copy of that weapon.
            WeaponData weapon = FindEquippedWeapon(change.weapon);
            if (weapon == null)
            {
                return;
            }
            switch (change.stat)
            {
                case UpgradeStat.WeaponFireCooldown:
                    weapon.fireCooldown = change.value;
                    break;
                case UpgradeStat.WeaponStun:
                    weapon.stun = change.value;
                    break;
                case UpgradeStat.WeaponClawRange:
                    weapon.clawRange = change.value;
                    break;
                case UpgradeStat.WeaponRecoveryBoost:
                    weapon.recoveryBoost = change.value;
                    break;
                default:
                    Debug.LogWarning("Submarine: the upgrade stat " + change.stat + " has no case in " +
                                     "ApplyUpgradeChange, so it does nothing.", this);
                    break;
            }
        }

        /// <summary>
        /// The value a change's stat has without any upgrade: this sub's own field (the Sub prefab's value, as long
        /// as no dive has started in this scene) or the weapon asset's field. The upgrade page shows it as the
        /// "before" of the first upgrade to that stat ("Hull 100 -> 125").
        /// Mirrors ApplyUpgradeChange: a new stat needs a case here too (CHANGE CHECKLIST, see ARCHITECTURE.md
        /// "Add an upgrade").
        ///
        /// Example (in BaseScreen):  float start = sub.GetStartingValue(change);
        /// </summary>
        /// <param name="change">The change whose stat (and weapon) to read.</param>
        /// <returns>The starting value; HasDash gives 1 or 0; 0 if the change names no weapon for a weapon stat.</returns>
        public float GetStartingValue(UpgradeChange change)
        {
            switch (change.stat)
            {
                case UpgradeStat.MaxHull:         return maxHull;
                case UpgradeStat.MaxOxygen:       return maxOxygen;
                case UpgradeStat.DashCooldown:    return dodgeCooldown;
                case UpgradeStat.DashSpeed:       return dodgeSpeed;
                case UpgradeStat.DashWindowBonus: return dashWindowBonus;
                case UpgradeStat.HasDash:         return hasDash ? 1f : 0f;
            }

            if (change.weapon == null)
            {
                return 0f;
            }
            switch (change.stat)
            {
                case UpgradeStat.WeaponFireCooldown:  return change.weapon.fireCooldown;
                case UpgradeStat.WeaponStun:          return change.weapon.stun;
                case UpgradeStat.WeaponClawRange:     return change.weapon.clawRange;
                case UpgradeStat.WeaponRecoveryBoost: return change.weapon.recoveryBoost;
                default:                              return 0f;
            }
        }

        // The sub's own copy of a weapon (both slots), found by id: the change names the asset, the sub carries a
        // copy. null if the sub isn't carrying it, or no weapon was given.
        private WeaponData FindEquippedWeapon(WeaponData asset)
        {
            if (asset == null)
            {
                return null;
            }
            foreach (WeaponData weapon in stunWeapons)
            {
                if (weapon != null && weapon.id == asset.id)
                {
                    return weapon;
                }
            }
            foreach (WeaponData weapon in extractionWeapons)
            {
                if (weapon != null && weapon.id == asset.id)
                {
                    return weapon;
                }
            }
            return null;
        }

        //Method to play the constant engine sound
        private void UpdateEngineSound()
        {
            engineSource.clip = movementSound;

            float speed = body.linearVelocity.magnitude;

            if (!engineSource.isPlaying)
            {
                engineSource.Play();
            }

            float targetVolume = Mathf.Clamp01(speed / horizontalMaxSpeed) * 0.03f;
            engineSource.volume = Mathf.MoveTowards(
                engineSource.volume,
                targetVolume,
                Time.fixedDeltaTime
            );

            engineSource.pitch = Mathf.Lerp(
                0.8f,
                1.3f,
                speed / horizontalMaxSpeed
            );
        }
    }
    }
