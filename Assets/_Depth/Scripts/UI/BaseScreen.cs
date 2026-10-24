using System.Collections.Generic;
using Depths.Combat;
using Depths.Core;
using Depths.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// The base at the surface: the main menu, the loadout screen, and the launch into the sea.
    ///   - Shore view:   UPGRADES and CREATURE LOG (M6, disabled for now) and GO DIVING.
    ///   - Loadout view: the camera glides to the sub. Pick a weapon per slot; the sub shows it on its
    ///                   turret right away. START DIVING launches, BACK returns to the shore view.
    ///   - Launch:       the menu hides, the base cameras switch off (so Cinemachine blends to the
    ///                   zoomed-out DiveCamera that follows the sub), and the sub's autopilot drives it
    ///                   into the sea, then hands it to the player.
    /// While the base screen is up, the sub is parked (controls off, no air used).
    ///
    /// The layout is in _Depth/UI/Base.uxml and its looks in Base.uss (same pattern as the Hud).
    ///
    /// Setup: a GameObject "BaseScreen" with a UIDocument (Source Asset = Base.uxml, Panel Settings assigned)
    /// and this component. Put the ShoreView and LoadoutView cameras under it as children and assign them,
    /// and fill Weapon Choices with the weapon assets the player may pick.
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
        [Tooltip("The weapons the player can pick, in the order the dropdowns list them.")]
        [SerializeField] private WeaponData[] weaponChoices;

        [Header("Launch")]
        [Tooltip("The keys the autopilot holds during the launch, like WASD: (1, -1) = right + down.")]
        [SerializeField] private Vector2 launchSteering = new Vector2(1f, -1f);

        [Tooltip("Seconds the autopilot drives before the player takes over.")]
        [SerializeField] private float launchSeconds = 2f;

        // Element names in Base.uxml. If you rename an element there, change it here too.
        private const string ScreenName = "base-screen";
        private const string MenuPanelName = "menu-panel";
        private const string LoadoutPanelName = "loadout-panel";
        private const string UpgradesButtonName = "upgrades-button";
        private const string CreatureLogButtonName = "creature-log-button";
        private const string GoDivingButtonName = "go-diving-button";
        private const string StartDivingButtonName = "start-diving-button";
        private const string BackButtonName = "back-button";
        private const string SlotDropdownName = "slot-";              // + slot number + suffix
        private const string SlotDropdownSuffix = "-dropdown";        // "slot-0-dropdown"

        // How many slot dropdowns Base.uxml has.
        private const int SlotCount = 2;

        // Camera priorities: the higher one is shown. Both are above the DiveCamera (Priority off = 0),
        // so a base camera stays in charge until the launch switches them off.
        private const int ShownPriority = 10;
        private const int HiddenPriority = 5;

        private Submarine sub;
        private VisualElement screen;
        private VisualElement menuPanel;
        private VisualElement loadoutPanel;
        private DropdownField[] slotDropdowns = new DropdownField[SlotCount];
        private int[] chosenIndex = new int[SlotCount];   // which weaponChoices entry each slot has; -1 = none

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the screen from Base.uxml,
        // and the sub has registered itself as Submarine.Current (in its OnEnable).
        private void Start()
        {
            sub = Submarine.Current;
            if (sub == null)
            {
                Debug.LogError("BaseScreen: there is no Submarine in the scene.");
                enabled = false;
                return;
            }
            sub.Park();
            GameFlow.Current.EnterBase();   // The HUD hides while we're at the base.

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            screen = root.Q<VisualElement>(ScreenName);
            menuPanel = root.Q<VisualElement>(MenuPanelName);
            loadoutPanel = root.Q<VisualElement>(LoadoutPanelName);

            // Buttons can't be polled like the dropdowns, so each one gets the method to run when it is
            // clicked. "+=" adds our method to the button's "clicked" list; the button calls it on a click.
            root.Q<Button>(GoDivingButtonName).clicked += OpenLoadout;
            root.Q<Button>(BackButtonName).clicked += OpenMenu;
            root.Q<Button>(StartDivingButtonName).clicked += Launch;

            // Upgrades and the creature log come in M6.
            root.Q<Button>(UpgradesButtonName).SetEnabled(false);
            root.Q<Button>(CreatureLogButtonName).SetEnabled(false);

            FillWeaponDropdowns(root);
            OpenMenu();
        }

        private void Update()
        {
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

        // Leaves the base: one smooth move from the loadout view into the dive.
        private void Launch()
        {
            screen.style.display = DisplayStyle.None;

            // With both base cameras off, the DiveCamera is the only one left. Cinemachine blends to it
            // (it follows the sub and is zoomed out), using the Default Blend on the Main Camera's CinemachineBrain.
            shoreView.gameObject.SetActive(false);
            loadoutView.gameObject.SetActive(false);

            sub.StartAutopilot(launchSteering, launchSeconds);
            GameFlow.Current.StartDive();   // The HUD appears.

            enabled = false;   // The base's job is done: stop Update (polling the dropdowns).
        }

        // ---------------------------------------------------------------- Weapon picks

        // Lists the weapon choices in both dropdowns, each starting on the weapon the sub already has
        // in that slot (set on the Sub prefab).
        private void FillWeaponDropdowns(VisualElement root)
        {
            List<string> weaponNames = new List<string>();
            foreach (WeaponData weapon in weaponChoices)
            {
                weaponNames.Add(weapon.displayName);
            }

            for (int i = 0; i < SlotCount; i++)
            {
                slotDropdowns[i] = root.Q<DropdownField>(SlotDropdownName + i + SlotDropdownSuffix);
                slotDropdowns[i].choices = weaponNames;

                // Where the sub's weapon is in weaponChoices (-1 if it isn't in the list: nothing is shown).
                chosenIndex[i] = System.Array.IndexOf(weaponChoices, sub.GetWeapon(i));
                if (chosenIndex[i] >= 0)
                {
                    slotDropdowns[i].index = chosenIndex[i];
                }
            }
        }

        // Polls the dropdowns (like the Hud polls the RunState): when the player picks a different weapon,
        // it goes into the sub's slot, and the sub shows it on the turret at once.
        private void PutChosenWeaponsOnSub()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                int index = slotDropdowns[i].index;
                if (index >= 0 && index != chosenIndex[i])
                {
                    chosenIndex[i] = index;
                    sub.SetWeapon(i, weaponChoices[index]);
                }
            }
        }
    }
}
