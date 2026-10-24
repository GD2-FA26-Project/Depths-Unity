using Depths.Combat;
using UnityEngine;

namespace Depths.Progression
{
    /// <summary>
    /// Everything about the CURRENT dive: hull, oxygen, salvage carried, depth, equipped weapons.
    /// One shared asset (like the InputReader), so any script can reach it by an Inspector field.
    ///   - The Submarine writes these values while it plays.
    ///   - The HUD only reads them. It never needs to know the Submarine exists.
    ///
    /// The values are NOT saved in the asset file (they only exist while playing).
    /// StartRun resets them at the start of every dive, which also clears leftovers from the
    /// previous Play session (domain reload is disabled).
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

        /// <summary>How deep the sub is, in meters below the surface (y = 0). Display only, for now.</summary>
        public float Depth { get; set; }

        /// <summary>The weapons in the sub's slots for this dive (entries may be null = empty slot).</summary>
        public WeaponData[] Weapons { get; private set; }

        /// <summary>Which weapon slot is selected: 0 = first slot (key 1), 1 = second slot (key 2).</summary>
        public int SelectedSlot { get; set; }

        /// <summary>Progress of the current extraction, 0 to 1. -1 when the claw is not latched.</summary>
        public float ExtractProgress { get; set; }

        /// <summary>
        /// Resets everything for a new dive: full hull and oxygen, no salvage, first slot selected.
        /// Call once when the dive starts (currently: when the Submarine wakes up; later: game flow).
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
            Weapons = weapons;
            SelectedSlot = 0;
            ExtractProgress = -1f;
        }
    }
}
