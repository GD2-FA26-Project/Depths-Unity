using Depths.Combat;
using UnityEngine;

namespace Depths.Progression
{
    /// <summary>
    /// RUN STATE: the numbers of the CURRENT dive: hull, oxygen, salvage carried, depth, equipped weapons.
    /// One shared asset (like the InputReader), so any script can reach it by an Inspector field.
    ///
    /// Owns: the values only. Never does: any logic (no rules, no decisions).
    ///   - The Submarine writes these values while it plays (it is the only writer).
    ///   - The HUD and the results screen only read them. They never need to know the Submarine exists.
    ///
    /// The values are NOT saved in the asset file (they only exist while playing).
    /// StartRun resets them at the start of every dive (GameFlow → Submarine.StartRun → here).
    /// Until then they still hold the previous dive's values (also across scene reloads and Play sessions,
    /// since it is an asset), so don't read them at the base.
    ///
    /// Create it once: right-click in _Depth/Settings > Create > Depths > Run State.
    /// Use it: [SerializeField] private RunState run;  then e.g.  run.Salvage += 3;
    /// </summary>
    [CreateAssetMenu(fileName = "RunState", menuName = "Depths/Run State")]
    public class RunState : ScriptableObject
    {
        /// <summary>Hull points left. 0 = the sub is destroyed.</summary>
        public float Hull { get; set; }

        /// <summary>Hull points at the start of the dive.</summary>
        public float MaxHull { get; private set; }

        /// <summary>Oxygen left, in seconds of air. 0 = the dive is over.</summary>
        public float Oxygen { get; set; }

        /// <summary>Oxygen at the start of the dive, in seconds of air.</summary>
        public float MaxOxygen { get; private set; }

        /// <summary>Salvage the sub is carrying (brought back by the claw).</summary>
        public int Salvage { get; set; }

        /// <summary>How deep the sub is, in meters below the surface (y = 0). Shown on the HUD.</summary>
        public float Depth { get; set; }

        /// <summary>The deepest the sub has been this dive, in meters. Shown on the results screen.</summary>
        public float DeepestDepth { get; set; }

        /// <summary>
        /// The weapons in the sub's slots for this dive (entries may be null = empty slot).
        /// Note: this IS the Submarine's own slot array (the same object, not a copy), so changing a slot
        /// on the sub (Submarine.SetWeapon) changes it here too.
        /// </summary>
        public WeaponData[] Weapons { get; private set; }

        /// <summary>Which weapon slot is selected: 0 = first slot (key 1), 1 = second slot (key 2).</summary>
        public int SelectedSlot { get; set; }

        /// <summary>Progress of the current extraction, 0 to 1. -1 when the claw is not latched.</summary>
        public float ExtractProgress { get; set; }

        /// <summary>How ready the dodge is, 0 to 1. 0 = just used, 1 = ready.</summary>
        public float DodgeCharge { get; set; }

        /// <summary>
        /// Resets everything for a new dive: full hull and oxygen, no salvage, first slot selected.
        /// Call once when the dive starts. Game flow does this through Submarine.StartRun(),
        /// because the sub holds the starting hull, air and weapons.
        ///
        /// Example:  run.StartRun(maxHull, maxOxygen, weaponSlots);
        /// </summary>
        /// <param name="maxHull">Hull points at the start.</param>
        /// <param name="maxOxygen">Seconds of air at the start.</param>
        /// <param name="weapons">The weapons equipped for this dive, one per slot.</param>
        public void StartRun(float maxHull, float maxOxygen, WeaponData[] weapons)
        {
            MaxHull = maxHull;
            Hull = maxHull;
            MaxOxygen = maxOxygen;
            Oxygen = maxOxygen;
            Salvage = 0;
            Depth = 0f;
            DeepestDepth = 0f;
            Weapons = weapons;
            SelectedSlot = 0;
            ExtractProgress = -1f;
            DodgeCharge = 1f;
        }
    }
}
