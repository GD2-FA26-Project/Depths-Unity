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
    ///   - Loadout view: the camera glides to the sub. Two blocks show the weapons of both slots (stun and
    ///                   extraction), each weapon as its picture and name. Clicking one opens the weapon picker,
    ///                   which lists only the weapons that fit that slot; the sub shows a pick on its turret
    ///                   right away. GO DIVING (start-diving-button) asks GameFlow to start the dive; BACK returns.
    ///
    /// Owns: the base menus, the weapon picker, the ShoreView / LoadoutView cameras, and the weapon picks (put on the sub).
    ///       When the base opens, it puts the saved loadout back on the sub (the weapons of the last dive).
    /// Never does: decide phases or control the sub (that is GameFlow). It only ASKS GameFlow.StartDive().
    ///       It only reads the Profile (GameFlow loads and saves it, and saves the loadout when the dive starts).
    ///
    /// Visibility rule: shown only while GameFlow's phase is AtBase (hidden during the Intro before it, with the
    /// shore camera already on). When the phase moves past the base (the launch),
    /// it closes itself: the menu hides and both base cameras switch off, so Cinemachine blends to the
    /// DiveCamera (the zoom-out that follows the sub). It never reopens in the same scene: every return
    /// to the base reloads the scene.
    ///
    /// The layout is in _Depth/UI/Base.uxml and its looks in Base.uss (same pattern as the Hud).
    /// The weapon pictures are the weapons' Turret Sprites (see WeaponData).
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
        [Tooltip("The weapons the player can pick, in the order the weapon picker shows them. " +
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
        private const string StunSlotName = "stun-";               // + index + suffix: "stun-0-slot"
        private const string ExtractionSlotName = "extraction-";   // + index + suffix: "extraction-0-slot"
        private const string SlotSuffix = "-slot";                 // one of each per Submarine.WeaponsPerSlot
        private const string PickerName = "weapon-picker";
        private const string PickerTitleName = "picker-title";
        private const string PickerChoicesName = "picker-choices";
        private const string PickerCloseButtonName = "picker-close-button";

        // Class names in Base.uss, for the parts this script makes or finds by class instead of by name.
        private const string WeaponPictureClass = "weapon-picture";
        private const string WeaponNameClass = "weapon-name";
        private const string PickerChoiceClass = "picker-choice";
        private const string PickerChoiceEquippedClass = "picker-choice--equipped";
        private const string PickerEquippedLabelClass = "picker-equipped-label";

        // Camera priorities: the higher one is shown. CHANGE CHECKLIST: both must stay ABOVE the DiveCamera's
        // Priority (unchecked = 0), so a base camera is in charge until the base closes and switches them off.
        private const int ShownPriority = 10;
        private const int HiddenPriority = 5;

        private Submarine sub;
        private VisualElement screen;
        private VisualElement menuPanel;
        private VisualElement loadoutPanel;

        private VisualElement picker;
        private Label pickerTitle;
        private VisualElement pickerChoices;
        private WeaponSlot pickerSlot;   // the slot the open picker fills; null while the picker is closed

        // One slot button of the loadout: which place on the sub it shows, and the parts that show it.
        private class WeaponSlot
        {
            public WeaponKind kind;
            public int index;                // which weapon in the slot: 0 to WeaponsPerSlot - 1
            public Button button;
            public VisualElement picture;
            public Label nameLabel;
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
            picker = root.Q<VisualElement>(PickerName);
            pickerTitle = root.Q<Label>(PickerTitleName);
            pickerChoices = root.Q<VisualElement>(PickerChoicesName);

            // Read once: the bank only changes at the end of a dive, and every return to the base reloads the scene.
            root.Q<Label>(BankedSalvageLabelName).text = profile.BankedSalvage.ToString();

            // Each button gets the method to run when it is clicked. "+=" adds our method to the button's
            // "clicked" list; the button calls it on a click.
            root.Q<Button>(GoDivingButtonName).clicked += OpenLoadout;
            root.Q<Button>(BackButtonName).clicked += OpenMenu;
            root.Q<Button>(StartDivingButtonName).clicked += StartDiving;
            root.Q<Button>(PickerCloseButtonName).clicked += ClosePicker;

            // Upgrades and the creature log come in M6.
            root.Q<Button>(UpgradesButtonName).SetEnabled(false);
            root.Q<Button>(CreatureLogButtonName).SetEnabled(false);

            // The saved weapons go on the sub BEFORE the slots are found: each slot shows whatever the sub has,
            // so they then show the saved picks.
            CheckWeaponIds();
            PutSavedLoadoutOnSub();
            FindWeaponSlots(root);
            ClosePicker();
            OpenMenu();
        }

        private void Update()
        {
            // Visibility rule: the base is only open while the game is at the base. During the intro (before the
            // base) the menus wait hidden, with the shore camera already on behind the intro popup.
            GamePhase phase = GameFlow.Current.GetPhase();
            if (phase == GamePhase.Intro)
            {
                screen.style.display = DisplayStyle.None;
            }
            else if (phase == GamePhase.AtBase)
            {
                screen.style.display = DisplayStyle.Flex;
            }
            else
            {
                Close();
            }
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

        // The camera glides to the sub, and the weapon slots are shown.
        private void OpenLoadout()
        {
            menuPanel.style.display = DisplayStyle.None;
            loadoutPanel.style.display = DisplayStyle.Flex;
            shoreView.Priority = HiddenPriority;
            loadoutView.Priority = ShownPriority;
        }

        // GO DIVING on the loadout view: only a request. GameFlow starts the dive and changes the phase,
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

        // ---------------------------------------------------------------- Saved loadout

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

        // ---------------------------------------------------------------- Weapon slots

        // Finds one slot button per weapon of both slots, and shows the weapon the sub has there.
        private void FindWeaponSlots(VisualElement root)
        {
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                AddWeaponSlot(root, WeaponKind.Stun, i, StunSlotName);
                AddWeaponSlot(root, WeaponKind.Extraction, i, ExtractionSlotName);
            }
        }

        private void AddWeaponSlot(VisualElement root, WeaponKind kind, int index, string slotName)
        {
            WeaponSlot slot = new WeaponSlot();
            slot.kind = kind;
            slot.index = index;
            slot.button = root.Q<Button>(slotName + index + SlotSuffix);
            slot.picture = slot.button.Q<VisualElement>(className: WeaponPictureClass);
            slot.nameLabel = slot.button.Q<Label>(className: WeaponNameClass);

            // "() => OpenPicker(slot)" is a tiny method made on the spot: a click on this button opens the
            // picker for THIS slot (each slot button gets its own).
            slot.button.clicked += () => OpenPicker(slot);

            ShowWeapon(slot.picture, slot.nameLabel, sub.GetWeapon(kind, index));
        }

        // Puts a weapon's picture and name on a slot button or picker choice. A null weapon shows an empty place.
        private void ShowWeapon(VisualElement picture, Label nameLabel, WeaponData weapon)
        {
            if (weapon == null)
            {
                picture.style.backgroundImage = StyleKeyword.Null;   // back to Base.uss (no picture)
                nameLabel.text = "Empty";
                return;
            }

            picture.style.backgroundImage = new StyleBackground(weapon.turretSprite);
            nameLabel.text = weapon.displayName;
        }

        // ---------------------------------------------------------------- Weapon picker

        // Opens the picker for one slot: one choice per weapon in weaponChoices that fits the slot,
        // with the weapon the sub has there marked as equipped.
        private void OpenPicker(WeaponSlot slot)
        {
            pickerSlot = slot;
            WeaponData equipped = sub.GetWeapon(slot.kind, slot.index);

            if (slot.kind == WeaponKind.Stun)
            {
                pickerTitle.text = "Choose a stun weapon";
            }
            else
            {
                pickerTitle.text = "Choose an extraction weapon";
            }

            pickerChoices.Clear();   // the choices of the last slot that was opened
            foreach (WeaponData weapon in weaponChoices)
            {
                if (weapon != null && weapon.kind == slot.kind)
                {
                    pickerChoices.Add(MakePickerChoice(weapon, weapon == equipped));
                }
            }

            picker.style.display = DisplayStyle.Flex;
        }

        // One button of the picker: the weapon's picture and name (same classes as the slot buttons),
        // plus "Equipped" if the sub already has it in the open slot.
        private Button MakePickerChoice(WeaponData weapon, bool isEquipped)
        {
            Button choice = new Button();
            choice.AddToClassList(PickerChoiceClass);

            VisualElement picture = new VisualElement();
            picture.AddToClassList(WeaponPictureClass);
            choice.Add(picture);

            Label nameLabel = new Label();
            nameLabel.AddToClassList(WeaponNameClass);
            choice.Add(nameLabel);

            ShowWeapon(picture, nameLabel, weapon);

            if (isEquipped)
            {
                choice.AddToClassList(PickerChoiceEquippedClass);
                Label equippedLabel = new Label("Equipped");
                equippedLabel.AddToClassList(PickerEquippedLabelClass);
                choice.Add(equippedLabel);
            }

            choice.clicked += () => PickWeapon(weapon);
            return choice;
        }

        // Puts the picked weapon into the open slot: the sub shows it on its turret at once, and the slot
        // button shows its picture and name.
        private void PickWeapon(WeaponData weapon)
        {
            sub.SetWeapon(pickerSlot.kind, pickerSlot.index, weapon);
            ShowWeapon(pickerSlot.picture, pickerSlot.nameLabel, weapon);
            ClosePicker();
        }

        private void ClosePicker()
        {
            picker.style.display = DisplayStyle.None;
            pickerSlot = null;
        }
    }
}
