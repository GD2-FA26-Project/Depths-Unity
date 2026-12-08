using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Depths.Progression
{
    /// <summary>
    /// PROFILE: the player's saved progress. It lives in a save file, so it survives the scene reloading
    /// and the game being closed. It holds the banked salvage, the loadout, the owned upgrades (by id),
    /// the deepest depth ever reached, whether the tutorial is beaten, and which creature log pages are unlocked
    /// (and which of those haven't been looked at yet).
    ///
    /// Upgrades are saved only as ids, the facts "this was bought". What an upgrade costs and does is always
    /// read from the UpgradeTree asset, so retuning an upgrade changes it for old saves too.
    ///
    /// A save file can only hold text and numbers, never a reference to an asset. So weapons are saved by
    /// their WeaponData.id, and whoever reads the loadout turns the id back into the weapon asset.
    ///
    /// Owns: the saved values and the save file (reading and writing it).
    /// Never does: decide WHEN to load or save, or what anything costs. GameFlow loads it when a scene starts
    ///       and saves it at the moments that matter; screens only read it.
    ///
    /// Like the RunState, it is one shared asset (dragged into Inspector fields), and its values are NOT kept
    /// in the asset file. The save file is the truth: Load() reads it fresh every time a scene starts
    /// (GameFlow.Awake), so the values are ready before any Start runs.
    ///
    /// The save file: profile.json in Application.persistentDataPath
    ///   (on Windows: C:\Users\you\AppData\LocalLow\(Company Name)\(Product Name)\, set in Project Settings > Player).
    /// To start over while testing: select the Profile asset, click the ⋮ menu at the top of its Inspector
    /// and choose "Delete Save File".
    ///
    /// CHANGE CHECKLIST (see ARCHITECTURE.md, "Change what's saved"): a new saved value needs a field in
    /// SaveData and a way to read/change it below. Renaming a SaveData field loses that value from every
    /// existing save file (adding one is safe: old files simply don't have it, so it starts at its default).
    ///
    /// Create it once: right-click in _Depth/Settings > Create > Depths > Profile.
    /// Use it:  [SerializeField] private Profile profile;  then e.g.  label.text = "Salvage: " + profile.BankedSalvage;
    /// </summary>
    [CreateAssetMenu(fileName = "Profile", menuName = "Depths/Profile")]
    public class Profile : ScriptableObject
    {
        private const string FileName = "profile.json";

        // Bump this when the save file's layout changes in a way old files need converting for.
        private const int CurrentVersion = 1;

        // Exactly what goes into the save file. JsonUtility writes every public field of a [Serializable] class
        // as text, e.g.  { "version": 1, "bankedSalvage": 42, "loadout": ["gun", "harpoon"] }
        // (Fields added later, like loadout, ownedUpgrades and deepestDepth: a file saved before simply doesn't have
        // them, so they start at their defaults.)
        [System.Serializable]
        private class SaveData
        {
            public int version = CurrentVersion;
            public int bankedSalvage;
            public List<string> loadout = new List<string>();         // one WeaponData.id per weapon on the sub; "" = nothing saved
            public List<string> ownedUpgrades = new List<string>();   // the id of every upgrade bought, each once
            public float deepestDepth;                                // the deepest point of any dive, in meters
            public bool tutorialDone;                                 // the sub has reached Zone 1 through the tutorial rooms
            public List<string> seenTutorialSteps = new List<string>(); // ids of the once-ever tutorial cards shown (TutorialGuide)
            public bool storyIntroSeen;                               // the story intro was read to the end (a new journal shows it)
            public List<string> unlockedCreatures = new List<string>(); // creature log ids whose core was extracted, each once
            public List<string> newCreatures = new List<string>();      // unlocked creature log ids whose page wasn't looked at yet (NEW stamps)
        }

        private SaveData data = new SaveData();

        /// <summary>
        /// Salvage brought home from all dives so far (M6: spent on upgrades).
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  label.text = "Salvage: " + profile.BankedSalvage;
        /// </summary>
        public int BankedSalvage
        {
            get { return data.bankedSalvage; }
        }

        /// <summary>
        /// Adds salvage to the bank. Doesn't save by itself: call Save() afterwards.
        /// GameFlow calls it when the results of a dive open.
        ///
        /// Example:  profile.BankSalvage(run.Salvage);  profile.Save();
        /// </summary>
        /// <param name="amount">How much salvage to add.</param>
        public void BankSalvage(int amount)
        {
            data.bankedSalvage += amount;
        }

        /// <summary>
        /// Takes salvage out of the bank, if there is enough. Doesn't save by itself: call Save() afterwards.
        /// GameFlow calls it when the player buys an upgrade.
        ///
        /// Example:  if (profile.SpendSalvage(upgrade.cost)) { profile.AddUpgrade(upgrade.id); profile.Save(); }
        /// </summary>
        /// <param name="amount">How much salvage to take.</param>
        /// <returns>true if it was taken; false (and nothing taken) if the bank has less than that.</returns>
        public bool SpendSalvage(int amount)
        {
            if (amount > data.bankedSalvage)
            {
                return false;
            }
            data.bankedSalvage -= amount;
            return true;
        }

        /// <summary>
        /// One weapon the player had on the sub last time, as its WeaponData.id.
        /// The BaseScreen uses it to put the same weapons back on the sub.
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  string weaponId = profile.GetLoadoutWeaponId(0);   // e.g. "torpedo"
        /// </summary>
        /// <param name="slot">Its place in the saved list, from 0. GameFlow saves the stun weapons first, then the extraction weapons.</param>
        /// <returns>The weapon's id, or "" if nothing is saved there (e.g. a new player).</returns>
        public string GetLoadoutWeaponId(int slot)
        {
            if (slot < 0 || slot >= data.loadout.Count || data.loadout[slot] == null)
            {
                return "";
            }
            return data.loadout[slot];
        }

        /// <summary>
        /// Remembers one weapon on the sub, by its WeaponData.id. Doesn't save by itself: call Save() afterwards.
        /// GameFlow calls it for every weapon of both slots when a dive starts.
        ///
        /// Example:  profile.SetLoadoutWeaponId(0, weapon.id);  profile.Save();
        /// </summary>
        /// <param name="slot">Its place in the saved list, from 0. Ignored if negative.</param>
        /// <param name="weaponId">The weapon's id, or "" for an empty slot.</param>
        public void SetLoadoutWeaponId(int slot, string weaponId)
        {
            if (slot < 0)
            {
                return;
            }

            // The list may be shorter than the slot number (an older save file, or more slots than before).
            while (data.loadout.Count <= slot)
            {
                data.loadout.Add("");
            }
            data.loadout[slot] = weaponId;
        }

        /// <summary>
        /// The deepest point the sub has reached in any dive, however that dive ended. Upgrades that need a depth
        /// (a skill tree row, an oxygen level) compare against it.
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  bool rowOpen = profile.DeepestDepth >= 100f;
        /// </summary>
        public float DeepestDepth
        {
            get { return data.deepestDepth; }
        }

        /// <summary>
        /// Remembers a dive's deepest point, if it beats the record. A shallower dive changes nothing.
        /// Doesn't save by itself: call Save() afterwards. GameFlow calls it when the results of a dive open.
        ///
        /// Example:  profile.RecordDepth(run.DeepestDepth);  profile.Save();
        /// </summary>
        /// <param name="depth">The dive's deepest point, in meters.</param>
        public void RecordDepth(float depth)
        {
            data.deepestDepth = Mathf.Max(data.deepestDepth, depth);
        }

        /// <summary>
        /// Whether the player has beaten the tutorial: reached Zone 1's entrance through the tutorial rooms in some
        /// dive. Until then every dive launches into the tutorial; after it, straight to Zone 1.
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  if (!profile.TutorialDone) { /* launch into the tutorial */ }
        /// </summary>
        public bool TutorialDone
        {
            get { return data.tutorialDone; }
        }

        /// <summary>
        /// Remembers that the tutorial is beaten. Doesn't save by itself: call Save() afterwards.
        /// GameFlow calls it when the sub reaches Zone 1's entrance during the tutorial.
        ///
        /// Example:  profile.MarkTutorialDone();  profile.Save();
        /// </summary>
        public void MarkTutorialDone()
        {
            data.tutorialDone = true;
        }

        /// <summary>
        /// Whether the story intro (the journal page before the main menu) has been read to the end in this journal.
        /// A new journal (no save file, or after "Start a new journal") hasn't, so it shows the story first.
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  if (!profile.StoryIntroSeen) { /* show the story intro */ }
        /// </summary>
        public bool StoryIntroSeen
        {
            get { return data.storyIntroSeen; }
        }

        /// <summary>
        /// Remembers that the story intro was read. Doesn't save by itself: call Save() afterwards.
        /// GameFlow calls it when the player turns the story page (FinishStory).
        ///
        /// Example:  profile.MarkStoryIntroSeen();  profile.Save();
        /// </summary>
        public void MarkStoryIntroSeen()
        {
            data.storyIntroSeen = true;
        }

        /// <summary>
        /// TESTING ONLY: forgets that the tutorial is beaten, so the next dive plays it again. Doesn't save by itself:
        /// call Save() afterwards. Only the DevCheats panel calls it.
        ///
        /// Example:  profile.ClearTutorialDone();  profile.Save();
        /// </summary>
        public void ClearTutorialDone()
        {
            data.tutorialDone = false;
        }

        /// <summary>
        /// Whether the once-ever tutorial cards with this id (a step of the TutorialGuide, e.g. "dash") have been
        /// shown on any dive or base visit before.
        ///
        /// Example:  if (!profile.HasSeenTutorialStep("dash")) { /* show the Dash card */ }
        /// </summary>
        /// <param name="stepId">The step's id, as in the TutorialGuide's list.</param>
        /// <returns>true if they were shown before; false if never.</returns>
        public bool HasSeenTutorialStep(string stepId)
        {
            return data.seenTutorialSteps.Contains(stepId);
        }

        /// <summary>
        /// Remembers that the once-ever tutorial cards with this id were shown. Doesn't save by itself: call Save()
        /// afterwards. GameFlow calls it (MarkTutorialStepSeen) when the TutorialGuide shows them.
        ///
        /// Example:  profile.MarkTutorialStepSeen("dash");  profile.Save();
        /// </summary>
        /// <param name="stepId">The step's id, as in the TutorialGuide's list.</param>
        public void MarkTutorialStepSeen(string stepId)
        {
            if (string.IsNullOrEmpty(stepId) || data.seenTutorialSteps.Contains(stepId))
            {
                return;
            }
            data.seenTutorialSteps.Add(stepId);
        }

        /// <summary>
        /// Whether this creature's page in the creature log is unlocked: its core was extracted in some dive.
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  if (profile.HasCreature("crab")) { /* show its name, notes and animations */ }
        /// </summary>
        /// <param name="creatureId">The creature's id from the CreatureLog asset (the EnemyData's Creature Log Id).</param>
        /// <returns>true if its core was ever extracted.</returns>
        public bool HasCreature(string creatureId)
        {
            return data.unlockedCreatures.Contains(creatureId);
        }

        /// <summary>
        /// Unlocks a creature's page in the creature log. Unlocking one that is already unlocked changes nothing.
        /// A page unlocked here is also new (IsCreatureNew) until MarkCreatureSeen.
        /// Doesn't save by itself: call Save() afterwards. GameFlow calls it for every creature extracted in a dive,
        /// when the results of the dive are saved.
        ///
        /// Example:  profile.UnlockCreature("crab");  profile.Save();
        /// </summary>
        /// <param name="creatureId">The creature's id (the EnemyData's Creature Log Id). Ignored if empty.</param>
        public void UnlockCreature(string creatureId)
        {
            if (string.IsNullOrEmpty(creatureId) || data.unlockedCreatures.Contains(creatureId))
            {
                return;
            }
            data.unlockedCreatures.Add(creatureId);
            data.newCreatures.Add(creatureId);
        }

        /// <summary>
        /// Whether this creature's page is unlocked but hasn't been looked at yet: the base shows a NEW stamp on it
        /// and on the CREATURE LOG button.
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  stamp.style.display = profile.IsCreatureNew("crab") ? DisplayStyle.Flex : DisplayStyle.None;
        /// </summary>
        /// <param name="creatureId">The creature's id from the CreatureLog asset.</param>
        /// <returns>true from its unlock until its page is looked at.</returns>
        public bool IsCreatureNew(string creatureId)
        {
            return data.newCreatures.Contains(creatureId);
        }

        /// <summary>
        /// Remembers that this creature's page has been looked at, so it isn't new anymore (no NEW stamp).
        /// Doesn't save by itself: call Save() afterwards. GameFlow calls it when the BaseScreen asks
        /// (GameFlow.MarkCreaturePageSeen).
        ///
        /// Example:  profile.MarkCreatureSeen("crab");  profile.Save();
        /// </summary>
        /// <param name="creatureId">The creature's id. Nothing happens if it isn't new.</param>
        public void MarkCreatureSeen(string creatureId)
        {
            data.newCreatures.Remove(creatureId);
        }

        /// <summary>
        /// Whether the player has bought this upgrade.
        /// Only correct after Load() (GameFlow does that in Awake, so it is ready in every Start).
        ///
        /// Example:  if (profile.HasUpgrade("hook")) { ... }
        /// </summary>
        /// <param name="upgradeId">The upgrade's Id from the UpgradeTree asset.</param>
        /// <returns>true if it was bought.</returns>
        public bool HasUpgrade(string upgradeId)
        {
            return data.ownedUpgrades.Contains(upgradeId);
        }

        /// <summary>
        /// Marks an upgrade as bought. Adding one that is already owned changes nothing.
        /// It doesn't check the price or take any salvage (buying does that), and doesn't save by itself:
        /// call Save() afterwards.
        ///
        /// Example:  profile.AddUpgrade("hook");  profile.Save();
        /// </summary>
        /// <param name="upgradeId">The upgrade's Id from the UpgradeTree asset. Ignored if empty.</param>
        public void AddUpgrade(string upgradeId)
        {
            if (string.IsNullOrEmpty(upgradeId) || data.ownedUpgrades.Contains(upgradeId))
            {
                return;
            }
            data.ownedUpgrades.Add(upgradeId);
        }

        /// <summary>
        /// Reads the save file. If there is none yet (a new player), everything starts at its default.
        /// If the file can't be read, it also starts fresh and says so in the Console.
        /// GameFlow calls it in Awake, every time a scene starts.
        ///
        /// Example:  profile.Load();
        /// </summary>
        public void Load()
        {
            data = new SaveData();   // The defaults: what a new player has.

            string path = GetSavePath();
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                // Overwrite only the fields that are in the file. A field the file doesn't have
                // (added after the file was saved) keeps its default.
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), data);
            }
            catch (System.Exception error)
            {
                Debug.LogError("Profile: couldn't read the save file " + path + ", starting fresh. " + error.Message);
                data = new SaveData();
            }
        }

        /// <summary>
        /// Writes the current values to the save file (replacing the old one).
        /// GameFlow calls it right after changing something that must be kept.
        ///
        /// Example:  profile.Save();
        /// </summary>
        public void Save()
        {
            data.version = CurrentVersion;
            File.WriteAllText(GetSavePath(), JsonUtility.ToJson(data, true));   // true = readable, one value per line
        }

        /// <summary>
        /// For testing: deletes the save file and starts this Profile as a new player. Also in the ⋮ menu at the top
        /// of the Profile asset's Inspector, in the DevCheats panel (which then reloads the scene), and behind the main
        /// menu's "Start a new journal" (GameFlow.StartNewJournal).
        ///
        /// Example:  profile.DeleteSaveFile();
        /// </summary>
        [ContextMenu("Delete Save File")]
        public void DeleteSaveFile()
        {
            string path = GetSavePath();
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            data = new SaveData();
            Debug.Log("Profile: deleted " + path + ". The next scene start begins as a new player.");
        }

        // For testing: shows up in the ⋮ menu at the top of the Profile asset's Inspector.
        // Prints where the save file is and what is in it.
        [ContextMenu("Show Save File")]
        private void ShowSaveFile()
        {
            string path = GetSavePath();
            if (!File.Exists(path))
            {
                Debug.Log("Profile: no save file yet at " + path + " (a new player).");
                return;
            }
            Debug.Log("Profile: " + path + "\n" + File.ReadAllText(path));
        }

        // Where the save file is. persistentDataPath is a folder Unity gives every game for its own files.
        private static string GetSavePath()
        {
            return Path.Combine(Application.persistentDataPath, FileName);
        }
    }
}
