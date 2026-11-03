using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// What a weapon does when fired, and so which of the sub's two slots it goes in.
    /// The sub has one slot of each kind, with Submarine.WeaponsPerSlot weapons in each.
    /// </summary>
    public enum WeaponKind
    {
        Stun,        // stun slot (key 1): fires a Projectile (torpedo, gun) that stuns what it hits
        Extraction,  // extraction slot (key 2): launches the Claw on a line, which latches onto a
                     // stunned enemy's core and extracts salvage
    }

    /// <summary>
    /// The definition of one weapon: how it looks on the turret, what it fires, and its numbers.
    /// Each weapon is one asset (e.g. Torpedo.asset, Harpoon.asset) in _Depth/Data/Weapons.
    ///
    /// Create one: right-click in the Project window > Create > Depths > Weapon, and give it its own Id.
    /// Use it: drag the asset into the Submarine's Stun Weapons or Extraction Weapons (whichever fits its Kind),
    /// and into the BaseScreen's Weapon Choices so the player can pick it (see "Add a weapon" in ARCHITECTURE.md).
    /// </summary>
    [CreateAssetMenu(fileName = "NewWeapon", menuName = "Depths/Weapon")]
    public class WeaponData : ScriptableObject
    {
        [Header("Saving")]
        [Tooltip("A short name only for the save file, e.g. \"torpedo\". The saved loadout remembers weapons by it. " +
                 "Every weapon needs a different one. Don't change it once players have saves: " +
                 "their saved loadout would forget this weapon.")]
        public string id = "";

        [Header("Looks")]
        [Tooltip("Name shown to the player (HUD, upgrade screen).")]
        public string displayName = "New Weapon";

        [Tooltip("Shown on the turret while this weapon is selected. Drawn pointing down, mount at the canvas center.")]
        public Sprite turretSprite;

        [Header("Firing")]
        [Tooltip("Stun: fires a projectile that stuns (stun slot, key 1). " +
                 "Extraction: launches the extraction claw (extraction slot, key 2).")]
        public WeaponKind kind = WeaponKind.Stun;

        [Tooltip("What this weapon fires when Kind = Stun. A prefab with a Projectile component.")]
        public Projectile projectilePrefab;

        [Tooltip("What this weapon launches when Kind = Extraction. A prefab with a Claw component.")]
        public Claw clawPrefab;

        [Tooltip("Seconds between shots.")]
        public float fireCooldown = 0.6f;

        [Tooltip("Distance from the turret's center to the end of the barrel, in units. Shots spawn there.")]
        public float muzzleDistance = 1f;

        [Header("Flight")]
        [Tooltip("Speed of the projectile or claw, in units per second. The claw also reels back at this speed.")]
        public float projectileSpeed = 14f;

        [Tooltip("Projectile only: seconds before it disappears if it hits nothing.")]
        public float projectileLifetime = 2f;

        [Header("Effect on hit (Projectile only)")]
        [Tooltip("How much one hit fills the enemy's stun meter.")]
        public float stun = 25f;

        [Tooltip("How hard one hit pushes the enemy back, in units per second.")]
        public float push = 2f;

        [Header("Extraction (Claw only)")]
        [Tooltip("How far the claw flies before it gives up and reels back, in units.")]
        public float clawRange = 9f;

        [Tooltip("How wide the aiming arc is, in degrees. When aiming starts, the arc is centered on the mouse; " +
                 "the claw can then only be aimed inside it.")]
        public float aimArc = 45f;

        [Tooltip("The speed the player pulls the creature with while steering straight away from it, in units per " +
                 "second. The creature's offset is added to it, so it must be stronger than that offset.")]
        public float pullSpeed = 3f;

        [Tooltip("While the player pulls away, the sub's acceleration is multiplied by this. " +
                 "Higher = it recovers faster after being yanked. 1 = no boost.")]
        public float recoveryBoost = 3f;

        [Header("Rope (Claw only)")]
        [Tooltip("The shortest the rope can be, in units. A claw that latches closer than this starts with a slack rope.")]
        public float minRopeLength = 4f;

        [Tooltip("How hard a stretched rope pulls the sub back. Per fraction of the rope's length, " +
                 "so short and long ropes feel the same.")]
        public float ropeStiffness = 200f;

        [Tooltip("Extra pull while the sub is moving away faster than the creature. Calms the sub's bouncing on the rope.")]
        public float ropeDamping = 10f;

        [Tooltip("How far the rope can stretch, as a fraction of its length. 0.08 = 8% longer.")]
        public float maxStretch = 0.08f;
    }
}
