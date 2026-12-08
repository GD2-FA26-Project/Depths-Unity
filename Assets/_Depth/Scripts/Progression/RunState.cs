using System.Collections.Generic;
using Depths.Combat;
using UnityEngine;

namespace Depths.Progression
{
    /// <summary>
    /// RUN STATE: the numbers of the CURRENT dive: hull, oxygen, salvage carried, depth, equipped weapons, the
    /// creatures whose core was extracted.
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
        /// The creature log ids of every creature whose core was extracted this dive, each once (e.g. "crab").
        /// GameFlow unlocks their creature log pages in the Profile when the dive's results are saved.
        /// </summary>
        public List<string> ExtractedCreatures { get; private set; } = new List<string>();

        /// <summary>
        /// The weapons in the sub's stun slot for this dive (entries may be null = empty).
        /// Note: this IS the Submarine's own array (the same object, not a copy), so changing a weapon
        /// on the sub (Submarine.SetWeapon) changes it here too.
        /// </summary>
        public WeaponData[] StunWeapons { get; private set; }

        /// <summary>
        /// The weapons in the sub's extraction slot for this dive (entries may be null = empty).
        /// Like StunWeapons, this IS the Submarine's own array.
        /// </summary>
        public WeaponData[] ExtractionWeapons { get; private set; }

        /// <summary>Which slot is active (Q / E): the one whose selected weapon left click fires.</summary>
        public WeaponKind ActiveSlot { get; set; }

        /// <summary>Which stun weapon is selected: an index into StunWeapons (Q = 0, E = 1).</summary>
        public int SelectedStunWeapon { get; set; }

        /// <summary>Which extraction weapon is selected: an index into ExtractionWeapons (Q = 0, E = 1).</summary>
        public int SelectedExtractionWeapon { get; set; }

        /// <summary>Progress of the current extraction, 0 to 1. -1 when the claw is not latched.</summary>
        public float ExtractProgress { get; set; }

        /// <summary>
        /// Seconds left in the current extraction before the creature breaks free.
        /// -1 when the claw is not latched, or when the creature has no time limit.
        /// </summary>
        public float ExtractTimeLeft { get; set; }

        /// <summary>How ready the dash is, 0 to 1. 0 = just used, 1 = ready.</summary>
        public float DodgeCharge { get; set; }

        /// <summary>Whether the sub can dash this dive (the Dash upgrade). The HUD hides the dash bar without it.</summary>
        public bool HasDash { get; set; }

        /// <summary>
        /// How ready the stun slot is to fire again, 0 to 1. 0 = just fired, 1 = ready.
        /// Both stun weapons share one cooldown, so this is for the slot, not one weapon.
        /// </summary>
        public float StunCharge { get; set; }

        /// <summary>
        /// How ready the extraction slot's cooldown is, 0 to 1. 0 = just fired, 1 = done.
        /// The slot also can't fire while a claw is out (see ClawOut).
        /// </summary>
        public float ExtractionCharge { get; set; }

        /// <summary>Whether a claw is out (from the shot until it is back on the sub).</summary>
        public bool ClawOut { get; set; }

        /// <summary>
        /// Where the mouse is on the screen, in pixels (0, 0 = bottom left). Only for the HUD's cooldown ring,
        /// which is drawn around the mouse.
        /// </summary>
        public Vector2 AimScreenPosition { get; set; }

        /// <summary>
        /// Resets everything for a new dive: full hull and oxygen, no salvage, the stun slot active and the first
        /// weapon of each slot selected.
        /// Call once when the dive starts. Game flow does this through Submarine.StartRun(),
        /// because the sub holds the starting hull, air and weapons.
        ///
        /// Example:  run.StartRun(maxHull, maxOxygen, stunWeapons, extractionWeapons);
        /// </summary>
        /// <param name="maxHull">Hull points at the start.</param>
        /// <param name="maxOxygen">Seconds of air at the start.</param>
        /// <param name="stunWeapons">The weapons in the stun slot for this dive.</param>
        /// <param name="extractionWeapons">The weapons in the extraction slot for this dive.</param>
        public void StartRun(float maxHull, float maxOxygen, WeaponData[] stunWeapons, WeaponData[] extractionWeapons)
        {
            MaxHull = maxHull;
            Hull = maxHull;
            MaxOxygen = maxOxygen;
            Oxygen = maxOxygen;
            Salvage = 0;
            Depth = 0f;
            DeepestDepth = 0f;
            ExtractedCreatures.Clear();
            StunWeapons = stunWeapons;
            ExtractionWeapons = extractionWeapons;
            ActiveSlot = WeaponKind.Stun;
            SelectedStunWeapon = 0;
            SelectedExtractionWeapon = 0;
            ExtractProgress = -1f;
            ExtractTimeLeft = -1f;
            DodgeCharge = 1f;
            HasDash = false;   // the sub sets it right after (Submarine.StartRun)
            StunCharge = 1f;
            ExtractionCharge = 1f;
            ClawOut = false;
        }
    }
}
