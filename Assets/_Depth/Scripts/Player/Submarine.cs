using Depths.Combat;
using Depths.Core;
using Depths.Enemies;
using Depths.Progression;
using UnityEngine;
using UnityEngine.Serialization;

namespace Depths.Player
{
    /// <summary>Who is steering the sub right now.</summary>
    public enum SubControl
    {
        Player,     // the player steers, aims and fires (the normal dive)
        Parked,     // at the base: controls off, the sub holds still, no air is used
        Autopilot,  // the launch: the sub steers itself for a few seconds, then the player takes over
    }

    /// <summary>
    /// The player's submarine. Everything the sub does lives in this class, in sections:
    ///   - Control:  the player steers it, it is parked at the base, or the autopilot drives it into the sea.
    ///   - Movement: WASD with a heavy underwater feel (speeds up gradually, drifts after you let go).
    ///               Horizontal (propeller) and vertical (ballast) are tuned separately.
    ///   - Aiming:   the turret rotates to point at the mouse cursor.
    ///   - Weapons:  keys 1/2 select a weapon slot, left click fires the selected weapon
    ///               (a projectile, or the extraction claw: only one claw out at a time).
    ///   - Hull:     takes damage from hits, is briefly invulnerable afterwards, and is destroyed at 0.
    ///   - Oxygen:   drains every second; at 0 the dive is over.
    ///   - Visuals:  the hull art faces the direction the sub is actually moving, and blinks after a hit.
    /// The dive's numbers (hull, oxygen, salvage, depth, weapons) are written into the RunState asset,
    /// where the HUD reads them.
    ///
    /// Setup on the Sub root object, together with a Rigidbody2D (Gravity Scale 0,
    /// Freeze Rotation Z) and a collider. Assign the InputReader and RunState assets, the Turret child,
    /// the Weapon SpriteRenderer (under Turret), the weapon slots and the hull SpriteRenderer (on Visuals).
    /// The sub starts under player control; at the base, the BaseScreen parks it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Submarine : MonoBehaviour, IHittable
    {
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

        [Header("Aiming")]
        [Tooltip("The object that rotates. Place it at the mount point on the hull.")]
        [SerializeField] private Transform turret;

        [Tooltip("Which way the weapon art points before any rotation, in degrees. " +
                 "0 = right, 90 = up, -90 = down. Our weapon sprites are drawn pointing down.")]
        [SerializeField] private float weaponArtAngle = -90f;

        [Header("Weapons")]
        [Tooltip("The weapon in each slot. Key 1 selects the first slot, key 2 the second. Slots may be empty.")]
        [SerializeField] private WeaponData[] weaponSlots = new WeaponData[2];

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
        /// Enemies use it to know whom to chase.
        ///
        /// TEMPORARY: replaced by Game.Run.Sub once the Game systems exist (M4/M5).
        /// Example:  if (Submarine.Current != null) target = Submarine.Current.transform.position;
        /// </summary>
        public static Submarine Current { get; private set; }

        private Rigidbody2D body;
        private Camera mainCamera;
        private Vector2 aimDirection = Vector2.right;
        private float nextFireTime;
        private float invulnerableUntil;
        private bool isDestroyed;
        private Claw activeClaw;   // the claw that is out right now, or null
        private SubControl control = SubControl.Player;
        private Vector2 autopilotSteering;   // the fake WASD input the autopilot holds down
        private float autopilotEndTime;      // when the autopilot hands over to the player (Time.time)

        // ---------------------------------------------------------------- Unity events

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            mainCamera = Camera.main;

            // TEMPORARY: the sub starts the dive when it wakes up. In M5, game flow starts it.
            run.StartRun(maxHull, maxOxygen, weaponSlots);
            SelectSlot(0);
        }

        // While the player's sub exists in the scene, it is the one enemies chase,
        // and the player can control it unless it starts parked.
        // (Temporary owner: once we build game flow in M5, game flow will decide when input is on.)
        private void OnEnable()
        {
            if (control == SubControl.Player)
            {
                input.EnableGameplayInput();
            }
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
            UpdateMovement();
        }

        // Everything the player sees goes in Update, which runs once per rendered frame.
        private void Update()
        {
            if (isDestroyed)
            {
                return;
            }
            UpdateAutopilot();

            // Only the player aims and fires (not while parked at the base or during the launch).
            if (control == SubControl.Player)
            {
                UpdateAiming();
                UpdateWeapons();   // after aiming, so shots use this frame's aim direction
            }

            UpdateOxygen();
            UpdateRunDisplayValues();
            UpdateFacing();
            UpdateDamageBlink();
        }

        // Called by Unity on the first physics step the sub touches another collider.
        private void OnCollisionEnter2D(Collision2D collision)
        {
            TouchEnemy(collision);
        }

        // Called by Unity on every following physics step while the sub keeps touching it.
        private void OnCollisionStay2D(Collision2D collision)
        {
            TouchEnemy(collision);
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// The direction the turret is aiming in, in world space.
        /// Weapons use this to know which way to fire.
        ///
        /// Example:  rb.linearVelocity = sub.GetAimDirection() * projectileSpeed;
        /// </summary>
        /// <returns>
        /// A direction of length 1 (e.g. (1, 0) = right, (0, 1) = up).
        /// Starts as (1, 0) until the mouse first moves.
        /// </returns>
        public Vector2 GetAimDirection()
        {
            return aimDirection;
        }

        /// <summary>
        /// How fast and in which direction the sub is moving right now.
        /// Enemies use it to predict where the sub is going (e.g. the worm cutting off its path).
        ///
        /// Example:  Vector2 soon = sub.transform.position + (Vector3)(sub.GetVelocity() * 1f);
        /// </summary>
        /// <returns>Velocity in units per second. (0, 0) when standing still.</returns>
        public Vector2 GetVelocity()
        {
            return body.linearVelocity;
        }

        /// <summary>
        /// The direction the sub is being steered right now, even if something holds the sub back:
        /// the player's WASD, or the autopilot's direction during the launch.
        /// The claw uses it to tell whether the player is pulling away during extraction.
        /// </summary>
        /// <returns>
        /// Each axis -1, 0 or 1 (e.g. (1, 1) = right + up). (0, 0) when no key is held, while parked,
        /// or after the sub is destroyed.
        /// </returns>
        public Vector2 GetMoveInput()
        {
            if (isDestroyed)
            {
                return Vector2.zero;
            }
            return GetSteering();
        }

        /// <summary>
        /// Who is steering the sub right now. Game flow uses it to see when the launch is over.
        ///
        /// Example:  if (sub.GetControl() == SubControl.Player) { /* the launch is over, the dive has begun */ }
        /// </summary>
        /// <returns>Player (normal dive), Parked (at the base) or Autopilot (during the launch).</returns>
        public SubControl GetControl()
        {
            return control;
        }

        /// <summary>
        /// Takes the controls away from the player: the sub coasts to a stop and holds still,
        /// doesn't aim or fire, and uses no air. Used at the base while the menus are open.
        ///
        /// Example:  sub.Park();
        /// </summary>
        public void Park()
        {
            control = SubControl.Parked;
            input.DisableGameplayInput();
        }

        /// <summary>
        /// The sub steers itself as if the player held down keys, then hands control to the player.
        /// It moves with its normal movement code, so its speed carries straight over when the player
        /// takes control: the launch from the base into the sea looks like one smooth move.
        /// The player cannot steer, aim or fire until the autopilot is done.
        ///
        /// Example:  sub.StartAutopilot(new Vector2(1f, -1f), 2f);   // right + down for 2 seconds
        /// </summary>
        /// <param name="steering">The keys to "hold": each axis -1, 0 or 1, like WASD (e.g. (1, -1) = right + down).</param>
        /// <param name="seconds">How long the autopilot drives before the player takes over.</param>
        public void StartAutopilot(Vector2 steering, float seconds)
        {
            control = SubControl.Autopilot;
            autopilotSteering = steering;
            autopilotEndTime = Time.time + seconds;
            input.DisableGameplayInput();
        }

        /// <summary>
        /// Gives the sub to the player: WASD steers, the mouse aims, left click fires.
        /// Called automatically when the autopilot is done; call it yourself to skip the autopilot.
        ///
        /// Example:  sub.GiveControlToPlayer();
        /// </summary>
        public void GiveControlToPlayer()
        {
            if (isDestroyed)
            {
                return;
            }
            control = SubControl.Player;
            input.EnableGameplayInput();
        }

        /// <summary>
        /// Changes the sub's velocity directly, without damage or invulnerability (unlike Hit).
        /// Used for pulls, e.g. a latched creature dragging the sub toward itself.
        /// Call it every physics step for a continuous pull; the sub's own movement fights against it.
        ///
        /// Example:  sub.AddVelocity(towardCreature * pullStrength * Time.fixedDeltaTime);
        /// </summary>
        /// <param name="change">Added to the velocity, in units per second.</param>
        public void AddVelocity(Vector2 change)
        {
            body.linearVelocity += change;
        }

        /// <summary>
        /// The weapon in one of the sub's slots. The base's loadout screen uses it to show the current pick.
        ///
        /// Example:  WeaponData first = sub.GetWeapon(0);
        /// </summary>
        /// <param name="slot">0 = first slot (key 1), 1 = second slot (key 2).</param>
        /// <returns>The weapon asset, or null if the slot is empty or doesn't exist.</returns>
        public WeaponData GetWeapon(int slot)
        {
            if (slot < 0 || slot >= weaponSlots.Length)
            {
                return null;
            }
            return weaponSlots[slot];
        }

        /// <summary>
        /// Puts a weapon in one of the sub's slots and selects that slot, so the turret shows it at once.
        /// The base's loadout screen calls it when the player picks a weapon.
        /// (RunState.Weapons is this same slot list, so the HUD shows the change too.)
        ///
        /// Example:  sub.SetWeapon(1, torpedo);   // torpedo in the second slot
        /// </summary>
        /// <param name="slot">0 = first slot (key 1), 1 = second slot (key 2). Ignored if the slot doesn't exist.</param>
        /// <param name="weapon">The weapon asset, or null to empty the slot.</param>
        public void SetWeapon(int slot, WeaponData weapon)
        {
            if (slot < 0 || slot >= weaponSlots.Length)
            {
                return;
            }
            weaponSlots[slot] = weapon;
            SelectSlot(slot);
        }

        /// <summary>
        /// Adds salvage to what the sub is carrying. Called by the claw when it brings back an extracted core.
        /// </summary>
        /// <param name="amount">How much salvage to add.</param>
        public void AddSalvage(int amount)
        {
            run.Salvage += amount;
        }

        /// <summary>
        /// Called when something hits the sub (e.g. an enemy ramming it).
        /// Applies the damage to the hull and the push to the velocity, then makes the sub
        /// invulnerable for a moment. Ignored while invulnerable or after the sub is destroyed.
        /// </summary>
        public void Hit(HitInfo hit)
        {
            if (isDestroyed || Time.time < invulnerableUntil)
            {
                return;
            }

            body.linearVelocity += hit.Push;
            run.Hull = Mathf.Max(run.Hull - hit.Damage, 0f);
            invulnerableUntil = Time.time + invulnerableTime;

            if (run.Hull <= 0f)
            {
                DestroySub();
            }
        }

        // ---------------------------------------------------------------- Control

        // Which keys are "held" this moment, whoever is steering: the player, the autopilot, or nobody.
        private Vector2 GetSteering()
        {
            if (control == SubControl.Autopilot)
            {
                return autopilotSteering;
            }
            if (control == SubControl.Parked)
            {
                return Vector2.zero;  // No keys held: the sub coasts to a stop.
            }
            return input.GetMove();
        }

        // When the autopilot's time is up, the player takes over (the sub keeps its speed).
        private void UpdateAutopilot()
        {
            if (control == SubControl.Autopilot && Time.time >= autopilotEndTime)
            {
                GiveControlToPlayer();
            }
        }

        // ---------------------------------------------------------------- Movement

        // Horizontal and vertical are handled separately, each with its own speed and feel.
        private void UpdateMovement()
        {
            Vector2 moveInput = GetSteering();
            Vector2 velocity = body.linearVelocity;

            velocity.x = MoveAxis(velocity.x, moveInput.x,
                horizontalMaxSpeed, horizontalAcceleration, horizontalDeceleration);
            velocity.y = MoveAxis(velocity.y, moveInput.y,
                verticalMaxSpeed, verticalAcceleration, verticalDeceleration);

            body.linearVelocity = velocity;
        }

        // Moves one axis of the velocity a small step toward the speed the player wants.
        // The step size (rate * time) is what creates the gradual, underwater feel.
        private float MoveAxis(float currentSpeed, float axisInput, float maxSpeed, float acceleration, float deceleration)
        {
            float targetSpeed = axisInput * maxSpeed;

            // Key held on this axis: speed up with acceleration. No key: coast to a stop with deceleration.
            float rate;
            if (axisInput == 0f)
            {
                rate = deceleration;
            }
            else
            {
                rate = acceleration;
            }

            return Mathf.MoveTowards(currentSpeed, targetSpeed, rate * Time.fixedDeltaTime);
        }

        // ---------------------------------------------------------------- Aiming

        private void UpdateAiming()
        {
            // 1. Where is the mouse in the game world?
            Vector2 mouseWorld = mainCamera.ScreenToWorldPoint(input.GetAimScreenPosition());

            // 2. Which direction is that from the turret?
            Vector2 toMouse = mouseWorld - (Vector2)turret.position;
            if (toMouse.sqrMagnitude < 0.0001f)
            {
                return; // Mouse is exactly on the turret: keep the previous direction.
            }
            aimDirection = toMouse.normalized;

            // 3. Rotate the turret. Subtract weaponArtAngle so art drawn pointing down
            //    ends up pointing at the mouse.
            turret.rotation = Quaternion.Euler(0f, 0f, GetAimAngle() - weaponArtAngle);
        }

        // The aim direction as an angle in degrees: 0 = right, 90 = up, 180 = left, -90 = down.
        private float GetAimAngle()
        {
            return Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;
        }

        // ---------------------------------------------------------------- Weapons

        private void UpdateWeapons()
        {
            int pressedSlot = input.GetSlotPressedThisFrame();
            if (pressedSlot != -1)
            {
                SelectSlot(pressedSlot);
            }

            if (input.PrimaryFirePressedThisFrame())
            {
                TryFire();
            }
        }

        // Makes a slot the active one and shows its weapon on the turret.
        private void SelectSlot(int slot)
        {
            if (slot >= weaponSlots.Length)
            {
                return; // No such slot (e.g. key 2 pressed while only one slot exists).
            }
            run.SelectedSlot = slot;

            WeaponData weapon = weaponSlots[slot];
            if (weapon != null)
            {
                weaponRenderer.sprite = weapon.turretSprite;
            }
            else
            {
                weaponRenderer.sprite = null; // Empty slot: nothing on the turret.
            }
        }

        // Fires the selected weapon from the end of the barrel, if it is ready.
        private void TryFire()
        {
            WeaponData weapon = weaponSlots[run.SelectedSlot];
            if (weapon == null)
            {
                return; // Empty slot.
            }

            // Only one claw can be out at a time: wait until it has reeled back in.
            if (weapon.kind == WeaponKind.Claw && activeClaw != null)
            {
                return;
            }

            // One shared cooldown for all slots, so switching weapons can't be used to fire faster.
            if (Time.time < nextFireTime)
            {
                return;
            }
            nextFireTime = Time.time + weapon.fireCooldown;

            // Spawn at the barrel's end, rotated to fly along the aim direction (art points right).
            Vector2 muzzlePosition = (Vector2)turret.position + aimDirection * weapon.muzzleDistance;
            Quaternion rotation = Quaternion.Euler(0f, 0f, GetAimAngle());

            if (weapon.kind == WeaponKind.Claw)
            {
                activeClaw = Instantiate(weapon.clawPrefab, muzzlePosition, rotation);
                activeClaw.Launch(this, aimDirection, weapon);
                return;
            }

            Projectile projectile = Instantiate(weapon.projectilePrefab, muzzlePosition, rotation);
            projectile.Launch(aimDirection, weapon);
        }

        // ---------------------------------------------------------------- Hull

        // The sub is the one that notices touching an enemy (it receives every contact, whatever
        // part of the enemy it touched). The enemy then decides whether that hurts.
        // collision.collider is the OTHER collider (the enemy's part).
        private void TouchEnemy(Collision2D collision)
        {
            if (isDestroyed)
            {
                return;
            }

            Enemy enemy = collision.collider.GetComponentInParent<Enemy>();
            if (enemy == null)
            {
                return; // Touched a wall or something else harmless.
            }

            // Where they touch. (A collision can rarely report no contact points; use the part's center then.)
            Vector2 contactPoint = collision.collider.bounds.center;
            if (collision.contactCount > 0)
            {
                contactPoint = collision.GetContact(0).point;
            }

            enemy.TryAttack(this, contactPoint);
        }

        // The sub stops working and disappears, and the dive is over (game flow fades out, back to the base).
        private void DestroySub()
        {
            isDestroyed = true;
            input.DisableGameplayInput();

            body.simulated = false;          // No more collisions or movement.
            hullRenderer.enabled = false;    // Placeholder for an explosion effect.
            weaponRenderer.enabled = false;

            GameFlow.Current.EndDive();
        }

        // ---------------------------------------------------------------- Oxygen

        // Air runs out over time. At 0 the dive is over (for now the same as being destroyed).
        private void UpdateOxygen()
        {
            if (control == SubControl.Parked)
            {
                return;  // At the base: the dive hasn't started, no air is used.
            }

            run.Oxygen = Mathf.Max(run.Oxygen - Time.deltaTime, 0f);
            if (run.Oxygen <= 0f)
            {
                DestroySub();
            }
        }

        // ---------------------------------------------------------------- Run display values

        // Values that only exist for showing on the HUD.
        private void UpdateRunDisplayValues()
        {
            run.Depth = Mathf.Max(0f, -transform.position.y);  // The surface is at y = 0; 1 unit = 1 meter.

            run.ExtractProgress = -1f;
            if (activeClaw != null)
            {
                run.ExtractProgress = activeClaw.GetExtractProgress();
            }
        }

        // ---------------------------------------------------------------- Visuals

        // Face the direction the sub is actually moving left or right.
        // When reversing, the hull turns once the sub has slowed down and starts moving the other way.
        // Only the hull art flips; the collider and the turret are not affected.
        private void UpdateFacing()
        {
            float sidewaysSpeed = body.linearVelocity.x;

            if (sidewaysSpeed < -facingSpeedThreshold)
            {
                hullRenderer.flipX = true;   // Moving left: face left.
            }
            else if (sidewaysSpeed > facingSpeedThreshold)
            {
                hullRenderer.flipX = false;  // Moving right: face right.
            }
            // Nearly still sideways (idle, or only moving up/down): keep facing the same way.
        }

        // While invulnerable after a hit, the hull blinks so the player knows they can't be hit.
        private void UpdateDamageBlink()
        {
            Color color = hullRenderer.color;

            if (Time.time < invulnerableUntil)
            {
                bool dimmed = Mathf.FloorToInt(Time.time * 12f) % 2 == 0;  // switches 12 times per second
                if (dimmed)
                {
                    color.a = 0.35f;
                }
                else
                {
                    color.a = 1f;
                }
            }
            else
            {
                color.a = 1f;
            }

            hullRenderer.color = color;
        }
    }
}
