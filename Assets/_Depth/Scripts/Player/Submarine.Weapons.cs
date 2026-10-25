using Depths.Combat;
using UnityEngine;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Aiming:  the turret rotates to point at the mouse cursor.
    // Weapons: keys 1/2 select a weapon slot, left click fires the selected weapon
    //          (a projectile, or the extraction claw: only one claw out at a time).
    // Both only run while the player controls the sub (see Update in Submarine.cs).
    public partial class Submarine
    {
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
        /// Note: after StartRun, RunState.Weapons IS this sub's slot array (the same object, not a copy),
        /// so a change here also shows on the HUD.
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
    }
}
