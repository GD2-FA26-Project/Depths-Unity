using System.Collections.Generic;
using Depths.Combat;
using Depths.Core;
using Depths.Player;
using Depths.Progression;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE BASE SCREEN: the menus at the surface and the base's two camera views.
    ///   - Shore view:   the banked salvage, UPGRADES and CREATURE LOG (M6, disabled for now) and GO DIVING.
    ///   - Loadout view: the camera glides to the sub. Pick the weapons of both slots (stun and extraction);
    ///                   each dropdown only lists the weapons that fit its slot, and the sub shows a pick on its
    ///                   turret right away. START DIVING asks GameFlow to start the dive; BACK returns.
    ///
    /// Owns: the base menus, the ShoreView / LoadoutView cameras, and the weapon picks (put on the sub).
    ///       When the base opens, it puts the saved loadout back on the sub (the weapons of the last dive).
    /// Never does: decide phases or control the sub (that is GameFlow). It only ASKS GameFlow.StartDive().
    ///       It only reads the Profile (GameFlow loads and saves it, and saves the loadout when the dive starts).
    ///
    /// Visibility rule: shown only while GameFlow's phase is AtBase. When the phase changes (the launch),
    /// it closes itself: the menu hides and both base cameras switch off, so Cinemachine blends to the
    /// DiveCamera (the zoom-out that follows the sub). It never reopens in the same scene: every return
    /// to the base reloads the scene.
    ///
    /// The layout is in _Depth/UI/Base.uxml and its looks in Base.uss (same pattern as the Hud).
    ///
    /// Setup: a GameObject "BaseScreen" with a UIDocument (Source Asset = Base.uxml, Panel Settings assigned)
    /// and this component. Put the ShoreView and LoadoutView cameras under it as children and assign them,
    /// fill Weapon Choices with the weapon assets the player may pick (each with its own Id), and assign the Profile asset.
    /// The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class BaseScreen : MonoBehaviour
    {
        [Header("Cameras (children of this object)")]
        [Tooltip("Looks at the shore and the big sub. Shown with the main menu.")]
        [SerializeField] private CinemachineCamera shoreView;

        [Tooltip("Close-up of the sub. Shown with the loadout screen.")]
        [SerializeField] private CinemachineCamera loadoutView;

        [Header("Loadout")]
        [Tooltip("The weapons the player can pick, in the order the dropdowns list them. " +
                 "Also the list the saved loadout is looked up in: a saved weapon that isn't here is forgotten.")]
        [SerializeField] private WeaponData[] weaponChoices;

        [Header("Saved progress")]
        [Tooltip("The Profile asset (in _Depth/Settings). The menu shows its banked salvage; the sub gets its saved loadout.")]
        [SerializeField] private Profile profile;

        // Element names in Base.uxml. If you rename an element there, change it here too.
        private const string ScreenName = "base-screen";
        private const string BankedSalvageLabelName = "banked-salvage-label";
        private const string MenuPanelName = "menu-panel";
        private const string LoadoutPanelName = "loadout-panel";
        private const string UpgradesButtonName = "upgrades-button";
        private const string CreatureLogButtonName = "creature-log-button";
        private const string GoDivingButtonName = "go-diving-button";
        private const string StartDivingButtonName = "start-diving-button";
        private const string BackButtonName = "back-button";
        private const string StunDropdownName = "stun-";               // + index + suffix: "stun-0-dropdown"
        private const string ExtractionDropdownName = "extraction-";   // + index + suffix: "extraction-0-dropdown"
        private const string DropdownSuffix = "-dropdown";             // one of each per Submarine.WeaponsPerSlot

        // Camera priorities: the higher one is shown. CHANGE CHECKLIST: both must stay ABOVE the DiveCamera's
        // Priority (unchecked = 0), so a base camera is in charge until the base closes and switches them off.
        private const int ShownPriority = 10;
        private const int HiddenPriority = 5;

        private Submarine sub;
        private VisualElement screen;
        private VisualElement menuPanel;
        private VisualElement loadoutPanel;
        private List<WeaponPick> weaponPicks = new List<WeaponPick>();   // one per weapon dropdown

        // One weapon dropdown of the loadout: which place on the sub it fills, and the weapons it offers.
        private class WeaponPick
        {
            public WeaponKind slot;
            public int index;                                           // which weapon in the slot: 0 to WeaponsPerSlot - 1
            public DropdownField dropdown;
            public List<WeaponData> choices = new List<WeaponData>();   // the Weapon Choices that fit this slot, in order
            public int chosenIndex = -1;                                // which entry of choices the sub has; -1 = none
        }

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the screen from Base.uxml,
        // the sub has registered itself as Submarine.Current (in its OnEnable),
        // and GameFlow has loaded the Profile (in its Awake).
        private void Start()
        {
            sub = Submarine.Current;
            if (sub == null || GameFlow.Current == null || profile == null)
            {
                Debug.LogError("BaseScreen: the scene needs a Submarine and a GameFlow, and the Profile asset must be assigned.");
                enabled = false;
                return;
            }

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            screen = root.Q<VisualElement>(ScreenName);
            menuPanel = root.Q<VisualElement>(MenuPanelName);
            loadoutPanel = root.Q<VisualElement>(LoadoutPanelName);

            // Read once: the bank only changes at the end of a dive, and every return to the base reloads the scene.
            root.Q<Label>(BankedSalvageLabelName).text = "SALVAGE: " + profile.BankedSalvage;

            // Buttons can't be polled like the dropdowns, so each one gets the method to run when it is
            // clicked. "+=" adds our method to the button's "clicked" list; the button calls it on a click.
            root.Q<Button>(GoDivingButtonName).clicked += OpenLoadout;
            root.Q<Button>(BackButtonName).clicked += OpenMenu;
            root.Q<Button>(StartDivingButtonName).clicked += StartDiving;

            // Upgrades and the creature log come in M6.
            root.Q<Button>(UpgradesButtonName).SetEnabled(false);
            root.Q<Button>(CreatureLogButtonName).SetEnabled(false);

            // The saved weapons go on the sub BEFORE the dropdowns are filled: the dropdowns start on
            // whatever the sub has, so they then show the saved picks.
            CheckWeaponIds();
            PutSavedLoadoutOnSub();
            FillWeaponDropdowns(root);
            OpenMenu();
        }

        private void Update()
        {
            // Visibility rule: the base is only open while the game is at the base.
            if (GameFlow.Current.GetPhase() != GamePhase.AtBase)
            {
                Close();
                return;
            }

            PutChosenWeaponsOnSub();
        }

        // ---------------------------------------------------------------- Views

        // The shore view with the main menu.
        private void OpenMenu()
        {
            menuPanel.style.display = DisplayStyle.Flex;
            loadoutPanel.style.display = DisplayStyle.None;
            shoreView.Priority = ShownPriority;
            loadoutView.Priority = HiddenPriority;
        }

        // The camera glides to the sub, and the weapon picks are shown.
        private void OpenLoadout()
        {
            menuPanel.style.display = DisplayStyle.None;
            loadoutPanel.style.display = DisplayStyle.Flex;
            shoreView.Priority = HiddenPriority;
            loadoutView.Priority = ShownPriority;
        }

        // START DIVING: only a request. GameFlow starts the dive and changes the phase,
        // and Update then sees the new phase and closes the base.
        private void StartDiving()
        {
            GameFlow.Current.StartDive();
        }

        // Hides the menu and switches both base cameras off. The DiveCamera is then the only camera left,
        // so Cinemachine blends to it, using the Default Blend on the Main Camera's CinemachineBrain.
        private void Close()
        {
            screen.style.display = DisplayStyle.None;
            shoreView.gameObject.SetActive(false);
            loadoutView.gameObject.SetActive(false);

            enabled = false;   // Closed for good in this scene: stop Update.
        }

        // ---------------------------------------------------------------- Weapon picks

        // Puts the weapons of the last dive back on the sub. The Profile only has their ids (a save file can't
        // hold an asset), so each id is looked up in weaponChoices. Each saved weapon goes into the next place of
        // the slot that fits its kind, so the order of the save only matters within a slot (and a save from before
        // the two slots still works). A place with nothing saved (a new player), or with an id that isn't in
        // weaponChoices, keeps the weapon set on the Sub prefab.
        private void PutSavedLoadoutOnSub()
        {
            int nextStun = 0;
            int nextExtraction = 0;
            int savedCount = 2 * Submarine.WeaponsPerSlot;   // every weapon of both slots

            for (int i = 0; i < savedCount; i++)
            {
                WeaponData saved = FindWeaponChoice(profile.GetLoadoutWeaponId(i));
                if (saved == null)
                {
                    continue;
                }

                if (saved.kind == WeaponKind.Stun)
                {
                    sub.SetWeapon(WeaponKind.Stun, nextStun, saved);
                    nextStun++;
                }
                else
                {
                    sub.SetWeapon(WeaponKind.Extraction, nextExtraction, saved);
                    nextExtraction++;
                }
            }
        }

        // The weapon in weaponChoices with this id, or null if there is none (or the id is "").
        private WeaponData FindWeaponChoice(string weaponId)
        {
            if (weaponId == "")
            {
                return null;
            }

            foreach (WeaponData weapon in weaponChoices)
            {
                if (weapon != null && weapon.id == weaponId)
                {
                    return weapon;
                }
            }
            return null;
        }

        // An empty or repeated id would make the saved loadout forget or mix up weapons, without any error.
        // So this says it in the Console as soon as the base opens.
        private void CheckWeaponIds()
        {
            List<string> seenIds = new List<string>();
            foreach (WeaponData weapon in weaponChoices)
            {
                if (weapon == null)
                {
                    continue;
                }

                if (weapon.id == "")
                {
                    Debug.LogError("BaseScreen: the weapon " + weapon.name + " has no Id, so the saved loadout " +
                                   "can't remember it. Type one in its Inspector (e.g. \"torpedo\").");
                }
                else if (seenIds.Contains(weapon.id))
                {
                    Debug.LogError("BaseScreen: two weapons have the Id \"" + weapon.id + "\". Every weapon needs " +
                                   "a different one, or the saved loadout mixes them up.");
                }
                else
                {
                    seenIds.Add(weapon.id);
                }
            }
        }

        // Makes one pick per dropdown, for every weapon of both slots.
        private void FillWeaponDropdowns(VisualElement root)
        {
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                AddWeaponPick(root, WeaponKind.Stun, i, StunDropdownName);
                AddWeaponPick(root, WeaponKind.Extraction, i, ExtractionDropdownName);
            }
        }

        // One dropdown lists only the weapon choices that fit its slot, and starts on the weapon the sub already
        // has in that place (the saved loadout, or else the one set on the Sub prefab).
        private void AddWeaponPick(VisualElement root, WeaponKind slot, int index, string dropdownName)
        {
            WeaponPick pick = new WeaponPick();
            pick.slot = slot;
            pick.index = index;
            pick.dropdown = root.Q<DropdownField>(dropdownName + index + DropdownSuffix);

            List<string> weaponNames = new List<string>();
            foreach (WeaponData weapon in weaponChoices)
            {
                if (weapon != null && weapon.kind == slot)
                {
                    pick.choices.Add(weapon);
                    weaponNames.Add(weapon.displayName);
                }
            }
            pick.dropdown.choices = weaponNames;

            // Where the sub's weapon is in this pick's choices (-1 if it isn't in the list: nothing is shown).
            pick.chosenIndex = pick.choices.IndexOf(sub.GetWeapon(slot, index));
            if (pick.chosenIndex >= 0)
            {
                pick.dropdown.index = pick.chosenIndex;
            }

            weaponPicks.Add(pick);
        }

        // Polls the dropdowns (like the Hud polls the RunState): when the player picks a different weapon,
        // it goes into that place on the sub, and the sub shows it on the turret at once.
        private void PutChosenWeaponsOnSub()
        {
            foreach (WeaponPick pick in weaponPicks)
            {
                int index = pick.dropdown.index;
                if (index >= 0 && index != pick.chosenIndex)
                {
                    pick.chosenIndex = index;
                    sub.SetWeapon(pick.slot, pick.index, pick.choices[index]);
                }
            }
        }
    }
}
