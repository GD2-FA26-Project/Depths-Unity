using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// What a weapon does when fired, and so which of the sub's two slots it goes in.
    /// The sub has one slot of each kind, with Submarine.WeaponsPerSlot weapons in each.
    /// </summary>
    public enum WeaponKind
    {
        Stun,        // stun slot (Q): fires a Projectile (torpedo, gun) that stuns what it hits
        Extraction,  // extraction slot (E): launches the Claw on a line, which latches onto a
                     // stunned enemy's core and extracts salvage
    }

    /// <summary>
    /// Which creatures an extraction weapon's claw can hold. A claw only latches onto a stunned creature whose
    /// EnemyData.extractedBy is the same kind; any other core it bounces off, like an awake one.
    /// Add a kind here for a new claw that holds a different group of creatures.
    /// </summary>
    public enum ClawKind
    {
        Harpoon,  // most creatures (fish, coral, ...): the starting claw
        Hook,     // crabs, worms, crawlers and the boss: bought in the skill tree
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

        [Header("Looks (Claw only)")]
        [Tooltip("Shown on the turret instead while the claw is out (the turret without its claw). " +
                 "Same canvas as Turret Sprite. Empty = Turret Sprite stays on.")]
        public Sprite turretEmptySprite;

        [Tooltip("The claw's art while it is out. Drawn pointing down on the same canvas as Turret Sprite, " +
                 "pivot where it grips. Empty = the Claw prefab's own art.")]
        public Sprite clawSprite;

        [Tooltip("One piece of the chain, drawn pointing down, pivot in its middle. Repeated along the rope " +
                 "instead of the plain line. Empty = the Claw prefab's plain line.")]
        public Sprite chainSprite;

        [Tooltip("The distance between two chain pieces, in units. A bit less than one piece is long, so the " +
                 "links overlap and join up.")]
        public float chainSpacing = 0.68f;

        [Tooltip("How far behind the claw's grip the chain ends, in units: where the claw's back is drawn.")]
        public float chainClawGap = 0.3f;

        [Tooltip("Where the rope comes out of the weapon: the mouth of the empty barrel (Turret Empty Sprite), " +
                 "in units from the turret's center. The rope is tied there and never drawn further in. " +
                 "(Muzzle Distance is where the claw sits when it is loaded.)")]
        public float ropeStart = 0.8f;

        [Header("Firing")]
        [Tooltip("Stun: fires a projectile that stuns (stun slot, Q). " +
                 "Extraction: launches the extraction claw (extraction slot, E).")]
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

        [Tooltip("Projectile only: bubbles it leaves behind for every unit it flies (its wake). 0 = none (the gun), " +
                 "3 = a torpedo's trail.")]
        public float trailBubbles = 0f;

        [Tooltip("Projectile only: how big the puff is where it hits a wall or a creature. 1 = small (the gun), " +
                 "2 = a burst (the torpedo).")]
        public float impactSize = 1f;

        [Header("Extraction (Claw only)")]
        [Tooltip("Which creatures this claw can hold: it only latches onto a stunned creature whose Extracted By " +
                 "(on its EnemyData) is this kind. Any other core it bounces off.")]
        public ClawKind clawKind = ClawKind.Harpoon;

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
