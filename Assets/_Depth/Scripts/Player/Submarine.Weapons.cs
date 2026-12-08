using Depths.Combat;
using Depths.World;
using Unity.Cinemachine;
using UnityEngine;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Aiming:  the turret rotates to point at the mouse cursor. While a claw is out its rope is tied to the end of
    //          the weapon, so the claw limits the turret (Claw.LimitAim): straight at the claw while the rope is
    //          tight, only as far as the slack allows otherwise. Q / E do nothing until the claw is back.
    // Weapons: two slots, stun and extraction, each holding WeaponsPerSlot weapons.
    //          Which slot a weapon belongs in is its WeaponKind.
    //            - Q = stun slot, E = extraction slot. The first press switches to that slot, with the weapon
    //              last used there; pressing the same key again switches to the slot's other weapon.
    //            - left click fires the active slot's selected weapon:
    //                stun slot:       a click fires a projectile.
    //                extraction slot: after holding left click for aimShowTime (a moment), the camera zooms in
    //                                 and an arc appears around the aim: a slightly bent strip of paper with
    //                                 tick marks, and a rust pointer outside it showing the aim. The claw can
    //                                 only be aimed inside it. Let go to fire, but only after holding for fireHoldTime:
    //                                 letting go sooner just cancels. Only one claw out at a time.
    //          The turret shows the weapon left click would fire.
    // Claw shot: from the start of aiming until the claw latches (or comes back empty), the shot is
    //          "committed": Movement.cs then slows the sub and blocks the dodge (IsClawShotCommitted).
    // Both only run while the player controls the sub (see Update in Submarine.cs).
    public partial class Submarine
    {
        // How many straight pieces the aiming arc is drawn with. More = smoother.
        private const int AimArcSegments = 16;

        // How far the arc's paper strip bends away from a perfect circle, in units, so it looks hand-placed like
        // the HUD's paper tags. 0 = a perfect curve.
        private const float AimArcWobble = 0.03f;

        // How far the middle of the aim pointer sits beyond the outer edge of the strip, in units.
        private const float AimPointerGap = 0.14f;

        // When the cursor is pushed back into the aiming cone, it goes this many degrees inside the edge.
        private const float AimConeEdgeMargin = 0.3f;

        // While a claw is out, how fast the rope swings the turret round, in degrees per second.
        private const float RopeTurretTurnSpeed = 540f;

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
        /// Where the creature on the rope is, so the CameraDirector can keep it on screen during a tug of war.
        ///
        /// Example:  if (sub.TryGetTugPoint(out Vector2 creature)) { /* frame the sub and the creature */ }
        /// </summary>
        /// <param name="point">The claw's position (it holds the creature's core), in world units. Zero when false.</param>
        /// <returns>True while a tug of war runs. False while no claw is out, it is flying, or it reels back.</returns>
        public bool TryGetTugPoint(out Vector2 point)
        {
            point = Vector2.zero;
            if (activeClaw == null || !activeClaw.IsTugging())
            {
                return false;
            }
            point = activeClaw.transform.position;
            return true;
        }

        /// <summary>
        /// Keeps the aim camera (the zoomed view while aiming) inside these bounds, so aiming near a wall doesn't
        /// show past it. The CameraDirector calls this whenever the sub enters another room.
        ///
        /// Example:  sub.SetCameraBounds(room.GetCameraBounds());
        /// </summary>
        /// <param name="bounds">The room's camera bounds (Room.GetCameraBounds()), or null to not limit it (the sea).</param>
        public void SetCameraBounds(Collider2D bounds)
        {
            if (aimCamera == null)
            {
                return;
            }
            CinemachineConfiner2D confiner = aimCamera.GetComponent<CinemachineConfiner2D>();
            if (confiner == null)
            {
                confiner = aimCamera.gameObject.AddComponent<CinemachineConfiner2D>();
            }
            aimCameraBounds = bounds;
            confiner.BoundingShape2D = bounds;
            confiner.OversizeWindow = CameraDirector.MakeOversizeWindow(GetAimCameraSize());
            confiner.InvalidateBoundingShapeCache();   // without this it keeps using the old room
        }

        /// <summary>
        /// One weapon in one of the sub's two slots. The base's loadout screen uses it to show the current picks,
        /// and GameFlow to save the loadout.
        ///
        /// Example:  WeaponData claw = sub.GetWeapon(WeaponKind.Extraction, 0);
        /// </summary>
        /// <param name="slot">Which slot: WeaponKind.Stun or WeaponKind.Extraction.</param>
        /// <param name="index">Which weapon in the slot: 0 to WeaponsPerSlot - 1.</param>
        /// <returns>The weapon asset, or null if that place is empty or doesn't exist.</returns>
        public WeaponData GetWeapon(WeaponKind slot, int index)
        {
            WeaponData[] weapons = GetSlot(slot);
            if (index < 0 || index >= weapons.Length)
            {
                return null;
            }
            return weapons[index];
        }

        /// <summary>
        /// Puts a weapon in one of the sub's slots and selects it (that slot becomes the active one),
        /// so the turret shows it at once. The base's loadout screen calls it when the player picks a weapon.
        /// Note: after StartRun, the RunState's weapon arrays ARE this sub's slot arrays (the same objects,
        /// not copies), so a change here also shows on the HUD.
        ///
        /// Example:  sub.SetWeapon(WeaponKind.Stun, 1, torpedo);   // torpedo as the second stun weapon
        /// </summary>
        /// <param name="slot">Which slot: WeaponKind.Stun or WeaponKind.Extraction. Use the weapon's own kind:
        /// a weapon in the wrong slot can't fire.</param>
        /// <param name="index">Which weapon in the slot: 0 to WeaponsPerSlot - 1. Ignored if it doesn't exist.</param>
        /// <param name="weapon">The weapon asset, or null to empty that place.</param>
        public void SetWeapon(WeaponKind slot, int index, WeaponData weapon)
        {
            WeaponData[] weapons = GetSlot(slot);
            if (index < 0 || index >= weapons.Length)
            {
                return;
            }
            weapons[index] = weapon;

            activeSlot = slot;
            SetSelectedIndex(slot, index);
            ShowSelection();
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
        /// Remembers that a creature's core was extracted this dive, for its creature log page (GameFlow unlocks it
        /// when the dive's results are saved). Called by the claw the moment it wins the tug of war. The same
        /// creature twice is remembered once.
        ///
        /// Example (in Claw):  sub.RecordExtractedCreature(latchedEnemy.GetCreatureLogId());
        /// </summary>
        /// <param name="creatureLogId">The creature's id in the CreatureLog asset, e.g. "crab". Ignored if empty.</param>
        public void RecordExtractedCreature(string creatureLogId)
        {
            if (string.IsNullOrEmpty(creatureLogId) || run.ExtractedCreatures.Contains(creatureLogId))
            {
                return;
            }
            run.ExtractedCreatures.Add(creatureLogId);
        }

        /// <summary>
        /// Is a claw shot holding the sub back right now? True while the claw is being aimed, and while a fired
        /// claw is out and hasn't latched yet (flying out, or reeling back after a miss). Once it latches, the
        /// tug of war needs the sub's full controls, so it is false again.
        /// Movement uses it to slow the sub (aimingSpeedFactor) and to block the dodge.
        ///
        /// Example:  if (IsClawShotCommitted()) maxSpeed *= aimingSpeedFactor;
        /// </summary>
        /// <returns>True while aiming, or while the fired claw is out and hasn't latched.</returns>
        public bool IsClawShotCommitted()
        {
            if (isAiming)
            {
                return true;
            }
            return activeClaw != null && !activeClaw.HasLatched();
        }

        /// <summary>
        /// Is the claw latched onto a creature's core, with the tug of war running? The TutorialGuide uses it to
        /// show the Pull card.
        ///
        /// Example:  if (Submarine.Current.IsClawTugging()) { /* the duel is on */ }
        /// </summary>
        /// <returns>True while the duel runs; false while aiming, flying, reeling back, or with no claw out.</returns>
        public bool IsClawTugging()
        {
            return activeClaw != null && activeClaw.IsTugging();
        }

        /// <summary>
        /// Is this kind of claw latched on, with the tug of war running? The Hook only latches onto crabs and
        /// worms, so the TutorialGuide uses IsClawTugging(ClawKind.Hook) to show the Lunge and Surge cards.
        ///
        /// Example:  if (Submarine.Current.IsClawTugging(ClawKind.Hook)) { /* a crab or worm duel */ }
        /// </summary>
        /// <param name="kind">Harpoon or Hook.</param>
        /// <returns>True while a duel runs with that kind of claw; false otherwise.</returns>
        public bool IsClawTugging(ClawKind kind)
        {
            return IsClawTugging() && activeClaw.GetKind() == kind;
        }

        // ---------------------------------------------------------------- Aiming

        private void UpdateAiming()
        {
            // 1. Where is the mouse in the game world?
            Vector2 mouseWorld = mainCamera.ScreenToWorldPoint(input.GetAimScreenPosition());

            Vector2 previousAim = aimDirection;

            // 2. Which direction is that from the turret? (Mouse exactly on the turret: keep the previous direction.)
            Vector2 toMouse = mouseWorld - (Vector2)turret.position;
            if (toMouse.sqrMagnitude >= 0.0001f)
            {
                aimDirection = toMouse.normalized;
            }

            // While the claw is being aimed, it can only point inside the arc, and the cursor can't leave the
            // arc's cone either (it is pushed back onto the cone's edge).
            if (isAiming)
            {
                KeepCursorInAimCone(toMouse);
                aimDirection = ClampToAimArc(aimDirection);
                PlaceAimPointer();
            }

            // While a claw is out, its rope is tied to the end of the weapon: the rope decides how far the turret
            // can turn (straight at the claw while it is tight). The turret swings there at a limited speed, like
            // something heavy pulled round by a rope, instead of jumping.
            if (activeClaw != null)
            {
                Vector2 allowed = activeClaw.LimitAim(aimDirection, turret.position);
                float maxTurn = RopeTurretTurnSpeed * Mathf.Deg2Rad * Time.deltaTime;
                aimDirection = Vector3.RotateTowards(previousAim, allowed, maxTurn, 0f).normalized;
            }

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
            if (pressedSlot == 0)
            {
                PressSlotKey(WeaponKind.Stun);
            }
            else if (pressedSlot == 1)
            {
                PressSlotKey(WeaponKind.Extraction);
            }

            if (activeSlot == WeaponKind.Stun)
            {
                if (input.PrimaryFirePressedThisFrame())
                {
                    TryFireStun();
                }
            }
            else
            {
                UpdateClawShot();
            }

            if (activeClaw == null && hookAudioSource.isPlaying) //stops the hook reel sound
            {
                hookAudioSource.Stop();
            }
        }

        // The array that holds a slot's weapons.
        private WeaponData[] GetSlot(WeaponKind slot)
        {
            if (slot == WeaponKind.Stun)
            {
                return stunWeapons;
            }
            return extractionWeapons;
        }

        // Which weapon of a slot is selected: an index into GetSlot(slot).
        private int GetSelectedIndex(WeaponKind slot)
        {
            if (slot == WeaponKind.Stun)
            {
                return selectedStunWeapon;
            }
            return selectedExtractionWeapon;
        }

        private void SetSelectedIndex(WeaponKind slot, int index)
        {
            if (slot == WeaponKind.Stun)
            {
                selectedStunWeapon = index;
            }
            else
            {
                selectedExtractionWeapon = index;
            }
        }

        // The weapon left click fires: the selected weapon of the active slot, or null if that place is empty.
        private WeaponData GetActiveWeapon()
        {
            return GetWeapon(activeSlot, GetSelectedIndex(activeSlot));
        }

        // Q / E: in another slot, switches to this slot (with the weapon last used in it).
        // Already in this slot: switches to the slot's other weapon.
        // Not while a claw is out: its rope is tied to the extraction weapon, so that weapon stays on the turret.
        private void PressSlotKey(WeaponKind slot)
        {
            if (activeClaw != null)
            {
                return;
            }

            if (slot != activeSlot)
            {
                StopAiming(); // Leaving the extraction slot drops a held aim.
                activeSlot = slot;
                ShowSelection();

                PlaySound(WswitchSound, 0.85f); //Weapon Switch Sound effect

                return;
            }

            SwitchToNextWeapon();
        }

        // Switches to the next weapon of the active slot that isn't empty (with 2 per slot: the other one).
        // Stays on the current weapon if the others are empty. Not in the extraction slot while aiming or while
        // its claw is out: the claw belongs to the selected extraction weapon.
        private void SwitchToNextWeapon()
        {
            if (activeSlot == WeaponKind.Extraction && (isAiming || activeClaw != null))
            {
                return;
            }

            WeaponData[] weapons = GetSlot(activeSlot);
            int current = GetSelectedIndex(activeSlot);
            for (int step = 1; step < weapons.Length; step++)
            {
                int next = (current + step) % weapons.Length;
                if (weapons[next] != null)
                {
                    SetSelectedIndex(activeSlot, next);
                    ShowSelection();
                    PlaySound(WswitchSound, 0.85f); //Weapon Switch Sound effect
                    return;
                }
            }
        }

        // The first weapon of each slot, with the stun slot active. When the sub is created and when a dive starts.
        private void ResetWeaponSelection()
        {
            activeSlot = WeaponKind.Stun;
            selectedStunWeapon = 0;
            selectedExtractionWeapon = 0;
            ShowSelection();
        }

        // Writes the selection into the RunState (for the HUD) and shows the active weapon on the turret.
        // Called after every change to the selection.
        private void ShowSelection()
        {
            run.ActiveSlot = activeSlot;
            run.SelectedStunWeapon = selectedStunWeapon;
            run.SelectedExtractionWeapon = selectedExtractionWeapon;

            UpdateTurretArt();                 // Submarine.Visuals.cs
        }

        // Fires the selected stun weapon's projectile from the end of the barrel, if it is ready.
        private void TryFireStun()
        {
            WeaponData weapon = GetActiveWeapon();
            if (weapon == null)
            {
                return; // Empty.
            }

            // One cooldown shared by both stun weapons, so switching can't be used to fire faster.
            if (Time.time < nextStunFireTime)
            {
                return;
            }
            if (!cheatNoCooldowns)                       // cheat: Submarine.Cheats.cs
            {
                nextStunFireTime = Time.time + weapon.fireCooldown;
            }

            if (weapon.displayName == "Gun")
            {
                PlaySound(GunSound, 0.08f); //Gun sound effect
            }
            else if (weapon.displayName == "Torpedo") {
                PlaySound(TorpedoSound, 0.08f); //Torpedo sound effect
            }
            Projectile projectile = Instantiate(weapon.projectilePrefab, GetMuzzlePosition(weapon), GetMuzzleRotation());
            projectile.Launch(aimDirection, weapon);
        }

        // ---------------------------------------------------------------- Claw shot (extraction slot)

        // Hold left click to aim, let go to fire. Two times, so the aim feels instant but a stray click never fires:
        //   - aimShowTime:  after this short hold the zoom and the arc appear (aiming starts).
        //   - fireHoldTime: letting go fires only if left click was held at least this long; sooner just cancels.
        // Runs every frame while the extraction slot is active.
        private void UpdateClawShot()
        {
            if (input.PrimaryFirePressedThisFrame())
            {
                aimHoldStartTime = Time.time;
            }
            if (aimHoldStartTime < 0f)
            {
                return; // Left click isn't held (or was pressed in the other slot).
            }

            if (input.PrimaryFireReleasedThisFrame() || !input.PrimaryFireHeld())
            {
                if (isAiming && Time.time - aimHoldStartTime >= fireHoldTime)
                {
                    FireClaw();
                }
                StopAiming(); // A click shorter than fireHoldTime ends here without firing.
                return;
            }

            // Held for a moment: start aiming. If the claw isn't ready yet (still out, or cooling down),
            // aiming starts as soon as it is, as long as the button stays held.
            if (!isAiming && Time.time - aimHoldStartTime >= aimShowTime && IsClawReady())
            {
                StartAiming();
            }
        }

        // Can a claw be launched now? There must be a weapon, no claw out (only one at a time), and its cooldown done.
        private bool IsClawReady()
        {
            if (GetActiveWeapon() == null || activeClaw != null)
            {
                return false;
            }
            return Time.time >= nextExtractionFireTime;
        }

        // The arc is centered on where the turret points now, and is as wide as the weapon's aimArc.
        private void StartAiming()
        {
            isAiming = true;
            aimArcCenter = aimDirection;
            aimArcHalfAngle = GetActiveWeapon().aimArc / 2f;

            DrawAimArc();
            PlaceAimPointer();
            aimArcLine.enabled = true;
            aimArcPointer.enabled = true;
            ZoomIn();
        }

        // Ends a held aim (fired, cancelled, or control lost), hides the arc and zooms back out.
        // Safe to call at any time.
        private void StopAiming()
        {
            isAiming = false;
            aimHoldStartTime = -1f;
            aimArcLine.enabled = false;
            aimArcPointer.enabled = false;
            aimCamera.gameObject.SetActive(false);
        }

        // Switches the aim camera on. It has a higher Priority than the DiveCamera, so Cinemachine blends to it
        // (the blend time is in the CinemachineBrain's Custom Blends); switching it off blends back.
        // It is a child of the sub, so it follows the sub by itself, shifted toward the aim.
        private void ZoomIn()
        {
            Vector3 position = aimCamera.transform.localPosition;
            position.x = aimArcCenter.x * aimCameraLead;
            position.y = aimArcCenter.y * aimCameraLead;
            aimCamera.transform.localPosition = position;   // z (the distance in front of the scene) stays as set

            // Zoom to fit: in a room narrower than the aim view (a wide screen), zoom in a bit more so it doesn't
            // show past the walls (see CameraDirector.FitViewToBox).
            // The room's box comes from the collider's size, not its .bounds: the bounds collider is switched off
            // (it only shapes the camera), and Unity gives a switched-off collider empty bounds.
            float size = GetAimCameraSize();
            BoxCollider2D roomBox = aimCameraBounds as BoxCollider2D;
            if (roomBox != null)
            {
                Vector2 center = roomBox.transform.TransformPoint(roomBox.offset);
                Rect room = new Rect(center - roomBox.size / 2f, roomBox.size);
                size = CameraDirector.FitViewToBox(size, room, mainCamera.aspect);
            }
            aimCamera.Lens.OrthographicSize = size;

            aimCamera.gameObject.SetActive(true);
        }

        // The aim camera's Orthographic Size as set on the Sub prefab (read once, before ZoomIn ever changes it).
        private float GetAimCameraSize()
        {
            if (aimCameraSize < 0f)
            {
                aimCameraSize = aimCamera.Lens.OrthographicSize;
            }
            return aimCameraSize;
        }

        // The cone is every point between the arc's two edge directions, at any distance from the turret. If the
        // cursor is outside it, moves the cursor onto the nearest edge, just as far from the turret as it was.
        // toMouse: from the turret to the cursor, in world units.
        private void KeepCursorInAimCone(Vector2 toMouse)
        {
            if (toMouse.sqrMagnitude < 0.0001f)
            {
                return; // Right on the turret: no direction to check.
            }

            float angle = Vector2.SignedAngle(aimArcCenter, toMouse);
            if (Mathf.Abs(angle) <= aimArcHalfAngle)
            {
                return;
            }

            // A hair inside the edge, so rounding to whole pixels doesn't put it outside again next frame.
            float edgeAngle = Mathf.Sign(angle) * Mathf.Max(aimArcHalfAngle - AimConeEdgeMargin, 0f);
            Vector2 allowedPoint = (Vector2)turret.position + RotateAimArcCenter(edgeAngle) * toMouse.magnitude;
            input.MoveAimCursor(mainCamera.WorldToScreenPoint(allowedPoint));
        }

        // Turns a direction back inside the arc: a direction outside it becomes the arc's nearest edge.
        private Vector2 ClampToAimArc(Vector2 direction)
        {
            float angle = Vector2.SignedAngle(aimArcCenter, direction);
            angle = Mathf.Clamp(angle, -aimArcHalfAngle, aimArcHalfAngle);
            return RotateAimArcCenter(angle);
        }

        // The arc's middle direction, turned by an angle in degrees (positive = counterclockwise).
        private Vector2 RotateAimArcCenter(float angle)
        {
            return Quaternion.Euler(0f, 0f, angle) * aimArcCenter;
        }

        // Draws the arc: the paper strip, about aimArcRadius from the turret, from one edge of the allowed aim to
        // the other. The material stretches the strip picture (with its tick marks) from end to end. Drawn once
        // when aiming starts. Its points are in the line's local space (Use World Space off), so it moves with the
        // sub without being redrawn.
        private void DrawAimArc()
        {
            Vector2 origin = aimArcLine.transform.InverseTransformPoint(turret.position);

            aimArcLine.positionCount = AimArcSegments + 1;
            for (int i = 0; i <= AimArcSegments; i++)
            {
                float along = (float)i / AimArcSegments;
                float angle = Mathf.Lerp(-aimArcHalfAngle, aimArcHalfAngle, along);
                aimArcLine.SetPosition(i, origin + RotateAimArcCenter(angle) * GetAimArcRadius(along));
            }
        }

        // Puts the pointer just outside the strip, on the line from the turret along the aim, its tip toward the
        // turret. Called every frame while aiming.
        private void PlaceAimPointer()
        {
            Vector2 origin = aimArcLine.transform.InverseTransformPoint(turret.position);
            float aimAngle = Vector2.SignedAngle(aimArcCenter, aimDirection);
            float along = Mathf.InverseLerp(-aimArcHalfAngle, aimArcHalfAngle, aimAngle);
            float distance = GetAimArcRadius(along) + aimArcLine.widthMultiplier / 2f + AimPointerGap;

            Transform pointer = aimArcPointer.transform;
            pointer.localPosition = origin + aimDirection * distance;
            pointer.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg);
        }

        // How far from the turret the strip runs at one point along it: aimArcRadius, bent in and out a little
        // (AimArcWobble) so it isn't a perfect curve. The same bend every time, so the strip doesn't jitter.
        // along: 0 = one end of the arc, 1 = the other end.
        private float GetAimArcRadius(float along)
        {
            float bend = Mathf.Sin(along * 4.1f + 0.4f) + 0.4f * Mathf.Sin(along * 12.9f + 1.7f);
            return aimArcRadius + AimArcWobble * bend / 1.4f;
        }


        // Launches the selected extraction weapon's claw from the end of the barrel, along the aim (inside the arc).
        private void FireClaw()
        {
            if (!IsClawReady())
            {
                return;
            }

            WeaponData weapon = GetActiveWeapon();
            if (!cheatNoCooldowns)                       // cheat: Submarine.Cheats.cs
            {
                nextExtractionFireTime = Time.time + weapon.fireCooldown;
            }

            
            activeClaw = Instantiate(weapon.clawPrefab, GetMuzzlePosition(weapon), GetMuzzleRotation());

            hookAudioSource.clip = hookSound;
            hookAudioSource.Play(); //plays the shoock reel sound

            activeClaw.Launch(this, aimDirection, weapon);
        }

        // Shots spawn at the barrel's end...
        private Vector2 GetMuzzlePosition(WeaponData weapon)
        {
            return (Vector2)turret.position + aimDirection * weapon.muzzleDistance;
        }

        // ...rotated to fly along the aim direction (their art points right).
        private Quaternion GetMuzzleRotation()
        {
            return Quaternion.Euler(0f, 0f, GetAimAngle());
        }

        // Says in the Console what is set up wrong on the Sub prefab, once when the sub is created.
        // A weapon in the wrong slot has nothing to fire there (a harpoon has no projectile).
        private void CheckWeaponSetup()
        {
            if (aimArcLine == null || aimArcPointer == null || aimCamera == null)
            {
                Debug.LogError("Submarine: assign the Aim Arc Line (a LineRenderer on a child of the Sub, Use World " +
                               "Space off), the Aim Arc Pointer (a sprite under it) and the Aim Camera (a " +
                               "CinemachineCamera child of the Sub) in the Sub's Inspector.");
            }

            CheckSlot(WeaponKind.Stun, "Stun Weapons");
            CheckSlot(WeaponKind.Extraction, "Extraction Weapons");
        }

        private void CheckSlot(WeaponKind slot, string fieldName)
        {
            WeaponData[] weapons = GetSlot(slot);
            if (weapons.Length != WeaponsPerSlot)
            {
                Debug.LogError("Submarine: " + fieldName + " should hold " + WeaponsPerSlot + " weapons, not " +
                               weapons.Length + ". Change its size in the Sub's Inspector.");
            }

            foreach (WeaponData weapon in weapons)
            {
                if (weapon != null && weapon.kind != slot)
                {
                    Debug.LogError("Submarine: " + weapon.name + " is a " + weapon.kind + " weapon, but it is in " +
                                   fieldName + ". Move it to the other slot in the Sub's Inspector.");
                }
            }
        }
    }
}
