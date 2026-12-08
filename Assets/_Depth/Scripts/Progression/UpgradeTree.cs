using System.Collections.Generic;
using Depths.Combat;
using UnityEngine;

namespace Depths.Progression
{
    /// <summary>
    /// Where an upgrade is shown. Stun, Extraction and Dash are the skill tree's three branches;
    /// Hull and Oxygen are the two rows of the separate hull and oxygen menu.
    /// </summary>
    public enum UpgradeColumn
    {
        Stun,
        Extraction,
        Dash,
        Hull,
        Oxygen,
    }

    /// <summary>
    /// A number an upgrade can change. The Weapon... stats belong to one weapon, so a change to them also names
    /// the weapon (see UpgradeTree.IsWeaponStat). The others belong to the sub itself.
    ///
    /// CHANGE CHECKLIST (see ARCHITECTURE.md, "Add an upgrade"): a new stat also needs one case in
    /// Submarine.ApplyUpgradeChange and Submarine.GetStartingValue, the only places that know which field each
    /// stat sets, and one case in UpgradeTree.GetStatName (and FormatValue if it has a unit), the words the
    /// upgrade page shows for it.
    /// </summary>
    public enum UpgradeStat
    {
        MaxHull,              // the sub's starting and maximum hull
        MaxOxygen,            // the sub's seconds of air
        DashCooldown,         // seconds between dashes
        DashSpeed,            // how fast the dash throws the sub
        DashWindowBonus,      // seconds added to every creature's dodge window in a duel (answered with the dash)
        WeaponFireCooldown,   // WeaponData.fireCooldown of one weapon
        WeaponStun,           // WeaponData.stun of one weapon
        WeaponClawRange,      // WeaponData.clawRange of one weapon
        WeaponRecoveryBoost,  // WeaponData.recoveryBoost of one weapon
        HasDash,              // 1 = the sub can dash (Space); 0 = it can't. The Dash upgrade sets it to 1.
        // Add new stats at the END: the asset saves each stat as its number in this list.
    }

    /// <summary>
    /// One number an upgrade sets, e.g. "the Gun's fire cooldown = 0.15".
    /// It SETS the value, it doesn't add to it: the asset shows the same numbers as the design table.
    /// </summary>
    [System.Serializable]
    public class UpgradeChange
    {
        [Tooltip("Which number this changes.")]
        public UpgradeStat stat = UpgradeStat.MaxHull;

        [Tooltip("Only for the Weapon... stats: which weapon. Leave empty for the sub's own stats.")]
        public WeaponData weapon;

        [Tooltip("The new value. It replaces the starting value (the Sub prefab's or the weapon's); it is not added to it.")]
        public float value;
    }

    /// <summary>
    /// One thing the player can buy: a skill tree node or one hull/oxygen level.
    /// It either unlocks a weapon, or sets some numbers (its Changes), or both.
    /// </summary>
    [System.Serializable]
    public class Upgrade
    {
        [Tooltip("A short name only for the save file, e.g. \"rapid_fire\". Every upgrade needs a different one. " +
                 "Don't change it once players have saves: they would lose this upgrade.")]
        public string id = "";

        [Tooltip("Name shown to the player.")]
        public string displayName = "New upgrade";

        [Tooltip("One line for the player about what it does, in words. The numbers come from the Changes, " +
                 "so don't repeat them here (they would go out of date when tuned).")]
        public string description = "";

        [Tooltip("Where it is shown: a skill tree branch (Stun, Extraction, Dash) or the hull and oxygen menu " +
                 "(Hull, Oxygen). Within a column, upgrades are shown in list order.")]
        public UpgradeColumn column = UpgradeColumn.Stun;

        [Tooltip("Salvage it costs.")]
        [Min(0)]
        public int cost;

        [Tooltip("The deepest depth the player must have reached in any dive, in meters, before it can be bought. " +
                 "0 = no depth needed.")]
        [Min(0f)]
        public float depthNeeded;

        [Tooltip("The Id of an upgrade that must be owned first, e.g. \"torpedo\" for a torpedo upgrade, or the " +
                 "previous level. It must be higher up in the list. Empty = nothing needed.")]
        public string requires = "";

        [Tooltip("A weapon this unlocks. While this upgrade isn't owned, the weapon picker keeps that weapon locked. " +
                 "Empty = it unlocks no weapon.")]
        public WeaponData unlocksWeapon;

        [Tooltip("The numbers it sets when a dive starts, if it is owned.")]
        public List<UpgradeChange> changes = new List<UpgradeChange>();

        [Tooltip("A quiet hint to the player to get this one early: the upgrade page writes its name in stamp " +
                 "colour until it is owned. Only a look: it changes no rule or price.")]
        public bool priority;
    }

    /// <summary>
    /// UPGRADE TREE: every upgrade in the game, in one asset: the skill tree (Stun, Extraction, Dash) and the
    /// hull and oxygen levels. The whole design table can be read and tuned in one Inspector.
    /// Also holds the rules about them: what is owned, what can be bought and why not, which weapons are locked.
    ///
    /// Owns: the list of upgrades and the rules for buying them.
    /// Never does: save anything, take salvage, or change the sub. The Profile only stores which ids are owned;
    ///       GameFlow does the buying and saving, and the Submarine applies the changes when a dive starts.
    ///
    /// Order matters: changes are applied in list order, so for levels (Hull 1, 2, 3) the highest owned level is
    /// applied last and wins. That's why "Requires" must point to an upgrade higher up in the list.
    ///
    /// To change...
    ///   - what counts as a broken tree:          FindProblems() (⋮ menu > Check For Problems).
    ///   - what stops a purchase:                 GetBlockReason().
    ///
    /// Create it once: right-click in _Depth/Data/Upgrades > Create > Depths > Upgrade Tree.
    /// Use it:  [SerializeField] private UpgradeTree upgradeTree;
    ///          then e.g.  List&lt;UpgradeChange&gt; changes = upgradeTree.GetOwnedChanges(profile);
    /// </summary>
    [CreateAssetMenu(fileName = "UpgradeTree", menuName = "Depths/Upgrade Tree")]
    public class UpgradeTree : ScriptableObject
    {
        [Tooltip("Every upgrade. Changes are applied in this order, so keep levels in order (level 1 above level 2).")]
        public List<Upgrade> upgrades = new List<Upgrade>();

        /// <summary>
        /// Whether a stat belongs to one weapon (so a change to it must name the weapon).
        ///
        /// Example:  if (UpgradeTree.IsWeaponStat(change.stat)) { ... change.weapon ... }
        /// </summary>
        /// <param name="stat">The stat to check.</param>
        /// <returns>true for the Weapon... stats, false for the sub's own stats.</returns>
        public static bool IsWeaponStat(UpgradeStat stat)
        {
            return stat == UpgradeStat.WeaponFireCooldown
                || stat == UpgradeStat.WeaponStun
                || stat == UpgradeStat.WeaponClawRange
                || stat == UpgradeStat.WeaponRecoveryBoost;
        }

        /// <summary>
        /// What a change is about, in words for the upgrade page, e.g. "Hull", "Gun fire cooldown". For HasDash,
        /// the thing it unlocks: "Dash (Space)" (see IsUnlockStat).
        /// Next to the UpgradeStat list on purpose: a new stat needs a case here too (CHANGE CHECKLIST).
        ///
        /// Example:  nameLabel.text = UpgradeTree.GetStatName(change);
        /// </summary>
        /// <param name="change">The change to name.</param>
        /// <returns>A few words, starting with a capital.</returns>
        public static string GetStatName(UpgradeChange change)
        {
            string weaponName = change.weapon != null ? change.weapon.displayName + " " : "";
            switch (change.stat)
            {
                case UpgradeStat.MaxHull:             return "Hull";
                case UpgradeStat.MaxOxygen:           return "Air";
                case UpgradeStat.DashCooldown:        return "Dash cooldown";
                case UpgradeStat.DashSpeed:           return "Dash speed";
                case UpgradeStat.DashWindowBonus:     return "Time to dash out of a move";
                case UpgradeStat.HasDash:             return "Dash (Space)";
                case UpgradeStat.WeaponFireCooldown:  return weaponName + "fire cooldown";
                case UpgradeStat.WeaponStun:          return weaponName + "stun";
                case UpgradeStat.WeaponClawRange:     return weaponName + "range";
                case UpgradeStat.WeaponRecoveryBoost: return weaponName + "acceleration when recovering";
                default:                              return weaponName + change.stat;
            }
        }

        /// <summary>
        /// One value of a stat as the upgrade page shows it, with its unit, e.g. "230 s", "+0.1 s", "150".
        /// Next to the UpgradeStat list on purpose: a stat with a unit needs a case here (CHANGE CHECKLIST).
        ///
        /// Example:  newLabel.text = UpgradeTree.FormatValue(change.stat, change.value);
        /// </summary>
        /// <param name="stat">Which stat the value belongs to (it decides the unit).</param>
        /// <param name="value">The value to show.</param>
        /// <returns>The value as text, e.g. "0.15 s".</returns>
        public static string FormatValue(UpgradeStat stat, float value)
        {
            switch (stat)
            {
                case UpgradeStat.MaxOxygen:
                case UpgradeStat.DashCooldown:
                case UpgradeStat.WeaponFireCooldown:
                    return value + " s";
                case UpgradeStat.DashWindowBonus:
                    return "+" + value + " s";
                case UpgradeStat.WeaponRecoveryBoost:
                    return "x" + value;   // a multiplier on the sub's acceleration, e.g. "x4.5"
                default:
                    return value.ToString();
            }
        }

        /// <summary>
        /// Whether a stat is an on/off switch (HasDash) rather than a number. The upgrade page shows such a change
        /// as "Unlocks Dash (Space)" instead of "old -> new".
        ///
        /// Example:  if (UpgradeTree.IsUnlockStat(change.stat)) { /* show "Unlocks" + GetStatName(change) */ }
        /// </summary>
        /// <param name="stat">The stat to check.</param>
        /// <returns>true for HasDash.</returns>
        public static bool IsUnlockStat(UpgradeStat stat)
        {
            return stat == UpgradeStat.HasDash;
        }

        /// <summary>
        /// The value a change's stat has just before this upgrade: the value the last upgrade higher up in the list
        /// sets for the same stat (and the same weapon), or the starting value if none does. So "Hull level 2"
        /// gets Hull level 1's value, and "Hull level 1" gets the Sub prefab's.
        ///
        /// Example:  float before = upgradeTree.GetValueBefore(upgrade, change, Submarine.Current.GetStartingValue(change));
        /// </summary>
        /// <param name="upgrade">The upgrade the change belongs to.</param>
        /// <param name="change">One of its changes.</param>
        /// <param name="startingValue">The value without any upgrade (the Sub prefab's or the weapon asset's).</param>
        /// <returns>The value before this upgrade.</returns>
        public float GetValueBefore(Upgrade upgrade, UpgradeChange change, float startingValue)
        {
            float value = startingValue;
            foreach (Upgrade earlier in upgrades)
            {
                if (earlier == upgrade)
                {
                    break;
                }
                foreach (UpgradeChange earlierChange in earlier.changes)
                {
                    if (earlierChange.stat == change.stat && earlierChange.weapon == change.weapon)
                    {
                        value = earlierChange.value;
                    }
                }
            }
            return value;
        }

        /// <summary>
        /// Finds an upgrade by its Id.
        ///
        /// Example:  Upgrade hook = upgradeTree.FindUpgrade("hook");
        /// </summary>
        /// <param name="upgradeId">The Id to look for.</param>
        /// <returns>The upgrade, or null if no upgrade has that Id.</returns>
        public Upgrade FindUpgrade(string upgradeId)
        {
            if (string.IsNullOrEmpty(upgradeId))
            {
                return null;
            }
            foreach (Upgrade upgrade in upgrades)
            {
                if (upgrade.id == upgradeId)
                {
                    return upgrade;
                }
            }
            return null;
        }

        /// <summary>
        /// The upgrades shown in one column, in list order (top of the column first).
        /// For the upgrade screens.
        ///
        /// Example:  foreach (Upgrade upgrade in upgradeTree.GetColumn(UpgradeColumn.Dash)) { ... }
        /// </summary>
        /// <param name="column">The column: a skill tree branch, or Hull / Oxygen.</param>
        /// <returns>A new list; empty if the column has no upgrades.</returns>
        public List<Upgrade> GetColumn(UpgradeColumn column)
        {
            List<Upgrade> result = new List<Upgrade>();
            foreach (Upgrade upgrade in upgrades)
            {
                if (upgrade.column == column)
                {
                    result.Add(upgrade);
                }
            }
            return result;
        }

        /// <summary>
        /// Every change of every owned upgrade, in list order. GameFlow hands these to the sub when a dive starts.
        ///
        /// Example:  sub.StartRun(upgradeTree.GetOwnedChanges(profile));
        /// </summary>
        /// <param name="profile">The saved progress: which upgrades are owned.</param>
        /// <returns>A new list; empty for a new player.</returns>
        public List<UpgradeChange> GetOwnedChanges(Profile profile)
        {
            List<UpgradeChange> result = new List<UpgradeChange>();
            foreach (Upgrade upgrade in upgrades)
            {
                if (profile.HasUpgrade(upgrade.id))
                {
                    result.AddRange(upgrade.changes);
                }
            }
            return result;
        }

        /// <summary>
        /// Whether a weapon is still locked: some upgrade unlocks it, and that upgrade isn't owned.
        /// A weapon no upgrade unlocks is never locked (e.g. the starting Gun and Harpoon).
        ///
        /// Example:  bool locked = upgradeTree.IsWeaponLocked(torpedo, profile);
        /// </summary>
        /// <param name="weapon">The weapon to check.</param>
        /// <param name="profile">The saved progress: which upgrades are owned.</param>
        /// <returns>true if the player can't use it yet.</returns>
        public bool IsWeaponLocked(WeaponData weapon, Profile profile)
        {
            if (weapon == null)
            {
                return false;
            }
            foreach (Upgrade upgrade in upgrades)
            {
                if (upgrade.unlocksWeapon == weapon && !profile.HasUpgrade(upgrade.id))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Whether the player can buy this upgrade right now.
        ///
        /// Example:  buyButton.SetEnabled(upgradeTree.CanBuy(upgrade, profile));
        /// </summary>
        /// <param name="upgrade">The upgrade to buy.</param>
        /// <param name="profile">The saved progress: owned upgrades, deepest depth, banked salvage.</param>
        /// <returns>true if nothing stops it (see GetBlockReason).</returns>
        public bool CanBuy(Upgrade upgrade, Profile profile)
        {
            return GetBlockReason(upgrade, profile) == "";
        }

        /// <summary>
        /// What stops the player from buying this upgrade, in words for the upgrade screen. Checked in this order:
        /// already owned, the required upgrade, the depth, the salvage.
        ///
        /// Example:  string reason = upgradeTree.GetBlockReason(upgrade, profile);   // e.g. "Reach 100 m"
        /// </summary>
        /// <param name="upgrade">The upgrade to buy.</param>
        /// <param name="profile">The saved progress: owned upgrades, deepest depth, banked salvage.</param>
        /// <returns>"" if it can be bought; otherwise a short reason, e.g. "Owned", "Needs Torpedo",
        /// "Needs level 1" (hull/oxygen), "Reach 100 m", "Not enough salvage".</returns>
        public string GetBlockReason(Upgrade upgrade, Profile profile)
        {
            if (upgrade == null)
            {
                return "Unknown upgrade";
            }
            if (profile.HasUpgrade(upgrade.id))
            {
                return "Owned";
            }
            if (!string.IsNullOrEmpty(upgrade.requires) && !profile.HasUpgrade(upgrade.requires))
            {
                Upgrade required = FindUpgrade(upgrade.requires);
                if (required != null && IsLevelColumn(upgrade.column) && required.column == upgrade.column)
                {
                    // A hull/oxygen level needing the one before: "Needs level 1", since the full name
                    // ("Needs Oxygen Tank Upgrade 2") doesn't fit on the card or the BUY stamp.
                    return "Needs level " + GetLevelNumber(required);
                }
                string requiredName = required != null ? required.displayName : upgrade.requires;
                return "Needs " + requiredName;
            }
            if (profile.DeepestDepth < upgrade.depthNeeded)
            {
                return "Reach " + Mathf.CeilToInt(upgrade.depthNeeded) + " m";
            }
            if (profile.BankedSalvage < upgrade.cost)
            {
                return "Not enough salvage";
            }
            return "";
        }

        /// <summary>
        /// Whether a column holds levels of one stat (Hull, Oxygen) rather than skill tree nodes.
        ///
        /// Example:  if (UpgradeTree.IsLevelColumn(upgrade.column)) { /* say "level 2" */ }
        /// </summary>
        /// <param name="column">The column to check.</param>
        /// <returns>true for Hull and Oxygen.</returns>
        public static bool IsLevelColumn(UpgradeColumn column)
        {
            return column == UpgradeColumn.Hull || column == UpgradeColumn.Oxygen;
        }

        /// <summary>
        /// Which level an upgrade is in its column: 1 for the first one in the list, 2 for the next, and so on.
        ///
        /// Example:  string text = "Needs level " + upgradeTree.GetLevelNumber(required);
        /// </summary>
        /// <param name="upgrade">An upgrade in this tree.</param>
        /// <returns>Its level, counted from 1.</returns>
        public int GetLevelNumber(Upgrade upgrade)
        {
            int level = 0;
            foreach (Upgrade other in upgrades)
            {
                if (other.column == upgrade.column)
                {
                    level++;
                }
                if (other == upgrade)
                {
                    break;
                }
            }
            return level;
        }

        /// <summary>
        /// Everything wrong with the list, in plain words. An empty list means it's fine.
        /// Run it from the asset's ⋮ menu > Check For Problems.
        ///
        /// Example:  foreach (string problem in upgradeTree.FindProblems()) Debug.LogWarning(problem);
        /// </summary>
        /// <returns>A list of problem descriptions; empty if there are none.</returns>
        public List<string> FindProblems()
        {
            List<string> problems = new List<string>();
            List<string> idsAbove = new List<string>();   // the ids of the upgrades higher up in the list
            for (int i = 0; i < upgrades.Count; i++)
            {
                Upgrade upgrade = upgrades[i];
                string name = $"Upgrade {i} ({upgrade.displayName})";

                if (string.IsNullOrEmpty(upgrade.id))
                {
                    problems.Add($"{name} has no Id, so it can't be saved.");
                }
                else if (idsAbove.Contains(upgrade.id))
                {
                    problems.Add($"{name} has the Id \"{upgrade.id}\", which an upgrade above already uses.");
                }

                if (!string.IsNullOrEmpty(upgrade.requires) && !idsAbove.Contains(upgrade.requires))
                {
                    problems.Add($"{name} requires \"{upgrade.requires}\", but no upgrade above it has that Id " +
                                 "(it must exist and be higher up in the list).");
                }

                if (upgrade.unlocksWeapon == null && upgrade.changes.Count == 0)
                {
                    problems.Add($"{name} does nothing: give it a weapon to unlock or a change.");
                }

                foreach (UpgradeChange change in upgrade.changes)
                {
                    if (IsWeaponStat(change.stat) && change.weapon == null)
                    {
                        problems.Add($"{name}: the change to {change.stat} needs a weapon.");
                    }
                    else if (!IsWeaponStat(change.stat) && change.weapon != null)
                    {
                        problems.Add($"{name}: {change.stat} belongs to the sub, so its weapon " +
                                     $"({change.weapon.name}) is ignored. Clear it.");
                    }
                }

                idsAbove.Add(upgrade.id);
            }
            return problems;
        }

        // For checking: shows up in the ⋮ menu at the top of the asset's Inspector.
        [ContextMenu("Check For Problems")]
        private void LogProblems()
        {
            List<string> problems = FindProblems();
            if (problems.Count == 0)
            {
                Debug.Log("UpgradeTree: no problems (" + upgrades.Count + " upgrades).");
                return;
            }
            foreach (string problem in problems)
            {
                Debug.LogWarning("UpgradeTree: " + problem, this);
            }
        }
    }
}
