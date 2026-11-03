using Depths.Combat;
using Depths.Core;
using Depths.Progression;
using UnityEngine;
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
    ///       SetPlayerControl / SetAutoSteering / StartRun, and watches IsDestroyed() / RanOutOfOxygen().
    ///
    /// ONE CLASS, SEVERAL FILES: "partial" lets a class be written in more than one file. The compiler joins
    /// the parts into the one Submarine class, so every file can use every field and method of the others,
    /// and Unity sees a single component. (This file must keep the name Submarine.cs: Unity finds the
    /// component by it, and the Sub prefab points to this file's .meta.)
    ///   - Submarine.cs           (this file) what the sub IS: every field (Inspector and private), the Unity
    ///                            events (what runs each frame) and Control: either the player steers it, or it
    ///                            "holds keys" set from outside (the launch). It starts with NO player control.
    ///   - Submarine.Movement.cs  WASD with a heavy underwater feel (speeds up gradually, drifts after you
    ///                            let go). Horizontal (propeller) and vertical (ballast) are tuned separately.
    ///                            Also the dodge (Space): a burst of speed on a cooldown.
    ///   - Submarine.Weapons.cs   aiming (the turret points at the mouse), weapon slots (keys 1/2, the loadout)
    ///                            and firing (a projectile, or the extraction claw: only one claw out at a time).
    ///   - Submarine.Health.cs    the hull (hits, invulnerability after a hit) and the oxygen (drains while
    ///                            the player has control): at 0 the sub is destroyed.
    ///   - Submarine.Visuals.cs   the hull faces where it moves and blinks after a hit; HUD-only values (depth).
    /// Every field stays in this file: the Inspector lists fields in the order they are written, and across
    /// several files that order isn't guaranteed. The other files only hold methods.
    ///
    /// The dive's numbers (hull, oxygen, salvage, depth, weapons) are written into the RunState asset,
    /// where the HUD reads them.
    ///
    /// Setup on the Sub root object, together with a Rigidbody2D (Gravity Scale 0,
    /// Freeze Rotation Z) and a collider. Assign the InputReader and RunState assets, the Turret child,
    /// the Weapon SpriteRenderer (under Turret), the weapon slots and the hull SpriteRenderer (on Visuals).
    /// The scene also needs a GameFlow, or the sub never gets player control.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public partial class Submarine : MonoBehaviour, IHittable
    {
        /// <summary>
        /// How many weapon slots the sub has. The HUD and the base's loadout screen use it too.
        /// CHANGE CHECKLIST (see ARCHITECTURE.md, "Change the number of weapon slots"): also change
        /// the Weapon Slots size on the Sub prefab, the slot-N elements in Hud.uxml, the
        /// slot-N-dropdown elements in Base.uxml, and the slot keys (DepthsControls + InputReader.GetSlotPressedThisFrame).
        /// </summary>
        public const int SlotCount = 2;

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

        [Header("Dodge (Space)")]
        [Tooltip("Speed added at once by a dodge, in units per second. The sub's normal movement eases it away again.")]
        [SerializeField] private float dodgeSpeed = 6f;

        [Tooltip("Seconds before the sub can dodge again.")]
        [SerializeField] private float dodgeCooldown = 1.2f;

        [Header("Aiming")]
        [Tooltip("The object that rotates. Place it at the mount point on the hull.")]
        [SerializeField] private Transform turret;

        [Tooltip("Which way the weapon art points before any rotation, in degrees. " +
                 "0 = right, 90 = up, -90 = down. Our weapon sprites are drawn pointing down.")]
        [SerializeField] private float weaponArtAngle = -90f;

        [Header("Weapons")]
        [Tooltip("The weapon in each slot. Key 1 selects the first slot, key 2 the second. Slots may be empty.")]
        [SerializeField] private WeaponData[] weaponSlots = new WeaponData[SlotCount];

        [Tooltip("The SpriteRenderer on the turret that shows the selected weapon.")]
        [SerializeField] private SpriteRenderer weaponRenderer;

        [Header("Hull")]
        [Tooltip("Hull points when the dive starts. At 0 the sub is destroyed.")]
        [SerializeField] private float maxHull = 100f;

        [Tooltip("After taking a hit, the sub ignores further hits for this many seconds (and blinks).")]
        [SerializeField] private float invulnerableTime = 0.8f;

        [Header("Oxygen")]
        [Tooltip("Seconds of air when the dive starts. At 0 the dive is over.")]
        [SerializeField] private float maxOxygen = 120f;

        [Header("Visuals")]
        [Tooltip("The hull art. Drawn facing right; flipped when the sub faces left.")]
        [SerializeField] private SpriteRenderer hullRenderer;

        [Tooltip("The hull only turns around once it moves sideways faster than this (units per second). " +
                 "Stops the hull flickering left/right while the sub is nearly still.")]
        [SerializeField] private float facingSpeedThreshold = 0.3f;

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
        private float nextFireTime;                  // Weapons
        private float nextDodgeTime;                 // Movement; Visuals (the HUD's dodge bar)
        private int dodgeCount;                      // Movement
        private float accelerationBoost = 1f;        // Movement; used up by the next physics step
        private Claw activeClaw;                     // Weapons; the claw that is out right now, or null
        private float invulnerableUntil;             // Health; Visuals (the blink)
        private Color normalHullColor;               // Visuals; the hull's color without a flash
        private Color hullFlashColor;                // Visuals
        private float hullFlashAmount;               // Visuals; 0 = no flash, 1 = a flash just started
        private bool isDestroyed;                    // Health; checked everywhere
        private bool ranOutOfOxygen;                 // Health; why it was destroyed: true = air, false = hull
        private bool playerControl;                  // this file; starts false: the sub only moves once SetPlayerControl(true) is called
        private Vector2 autoSteering;                // this file; the keys "held" while the player isn't in control

        // ---------------------------------------------------------------- Unity events

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            mainCamera = Camera.main;
            normalHullColor = hullRenderer.color;

            SelectSlot(0);   // Show the first weapon on the turret.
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
            UpdateHullFlash();                 // Submarine.Visuals.cs
            UpdateDamageBlink();               // Submarine.Visuals.cs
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
        /// first slot selected. GameFlow calls it when the dive begins.
        ///
        /// Example:  sub.StartRun();
        /// </summary>
        public void StartRun()
        {
            run.StartRun(maxHull, maxOxygen, weaponSlots);
            SelectSlot(0);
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
    }
}
