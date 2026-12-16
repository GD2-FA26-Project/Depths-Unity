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
    ///   - Scenery view: the FIRST view when the game starts (behind the main menu too): the shore to
    ///                   the left of the sub (the SceneryView camera), with no menus, only a paper arrow (middle of
    ///                   the right edge, "To the Sub") to the shore view. After a dive the base opens on the shore
    ///                   view instead (the sub has just come back there).
    ///   - Shore view:   the banked salvage, UPGRADES, CREATURE LOG, GO DIVING, BACK
    ///                   (top left), which asks GameFlow.ReturnToMainMenu(), and a paper arrow (middle of the left
    ///                   edge, "Back to Shore") to the scenery view.
    ///                   Without a SceneryView camera assigned, there is no scenery view: the game starts on the
    ///                   shore view and its arrow is hidden.
    ///   - Upgrades page (UPGRADES): two tabs, the skill tree and the hull and oxygen levels, one card per upgrade
    ///                   of the UpgradeTree asset. Upgrades ticked Priority in the asset have their name
    ///                   in stamp colour until owned (Base.uss). Clicking a card shows it in the details bar; BUY asks
    ///                   GameFlow.BuyUpgrade(), then every card shows its new state. Which upgrade can be bought,
    ///                   and why not, comes from the UpgradeTree (GetBlockReason), never from this screen.
    ///   - Creature log page (CREATURE LOG): one big card per creature of the CreatureLog asset on the left, the
    ///                   picked one on the right: its animation in a small window (its pictures flipped in the UI, no
    ///                   camera), a small paper arrow inside it to its next animation (e.g. the Crawler's attack), its
    ///                   stats beside it (read from its EnemyData), and its journal notes. A creature whose core was never extracted (not unlocked in the Profile) is
    ///                   listed as ??? with a black shape, and its page shows only that shape under a lock.
    ///                   Its code is in BaseScreen.CreatureLog.cs (the same class, in a second file).
    ///   - Loadout view: the camera glides to the sub. Two blocks show the weapons of both slots (stun and
    ///                   extraction), each weapon as its picture and name. Clicking one opens the weapon picker,
    ///                   which lists only the weapons that fit that slot (the Torpedo and the Hook greyed out
    ///                   until their upgrade is bought); the sub shows a pick on its turret right away. GO DIVING (start-diving-button) asks GameFlow to start the dive; BACK returns.
    ///
    /// Owns: the base menus, the weapon picker, the creature log page and its animations, the ShoreView / LoadoutView /
    ///       SceneryView cameras, and the weapon picks (put on the sub).
    ///       When the base opens, it puts the saved loadout back on the sub (the weapons of the last dive).
    ///       An unlocked weapon the sub doesn't carry goes into its slot's empty place by itself (when the base
    ///       opens and right after buying it), since each slot has only two weapons to choose from.
    /// Never does: decide phases or control the sub (that is GameFlow). It only ASKS GameFlow.StartDive(),
    ///       GameFlow.BuyUpgrade() and GameFlow.ReturnToMainMenu(); it never takes salvage or marks an upgrade owned itself.
    ///       It only reads the Profile (GameFlow loads and saves it, and saves the loadout when the dive starts).
    ///
    /// Starting view: chosen on the first frame (by then GameFlow has picked its first phase). The scene starting in
    /// the StoryIntro or the MainMenu means the game has just started: the scenery view. Starting
    /// straight AtBase means the scene was reloaded after a dive: the shore view.
    ///
    /// Visibility rule: shown only while GameFlow's phase is AtBase (hidden during the StoryIntro and MainMenu before it,
    /// with the starting view's camera already on, and during the MainMenu again after BACK on the shore view). Going
    /// to and from the main menu, the menus fade (Fade In Seconds / Fade Out Seconds) behind the main menu's dark water,
    /// so they never flash over its sea. When the phase moves past the base (the launch),
    /// it closes itself: the menu hides and both base cameras switch off, so Cinemachine blends to the
    /// DiveCamera (the zoom-out that follows the sub). It never reopens in the same scene: every return
    /// to the base reloads the scene.
    ///
    /// The layout is in _Depth/UI/Base.uxml and its looks in Base.uss (same pattern as the Hud).
    /// The weapon pictures are the weapons' Turret Sprites (see WeaponData).
    ///
    /// Setup: a GameObject "BaseScreen" with a UIDocument (Source Asset = Base.uxml, Panel Settings assigned)
    /// and this component. Put the ShoreView, LoadoutView and SceneryView cameras under it as children and assign them,
    /// fill Weapon Choices with the weapon assets the player may pick (each with its own Id), and assign the Profile,
    /// UpgradeTree and CreatureLog assets (without an UpgradeTree, UPGRADES stays disabled; without a CreatureLog,
    /// CREATURE LOG does).
    /// The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public partial class BaseScreen : MonoBehaviour
    {
        [Header("Cameras (children of this object)")]
        [Tooltip("Looks at the shore and the big sub. Shown with the main menu.")]
        [SerializeField] private CinemachineCamera shoreView;

        [Tooltip("Close-up of the sub. Shown with the loadout screen.")]
        [SerializeField] private CinemachineCamera loadoutView;

        [Tooltip("The scenery of the shore, to the left of the sub. The first view when the game starts, and shown " +
                 "again by the paper arrow on the shore view. Empty = no scenery view (the game starts on the shore view).")]
        [SerializeField] private CinemachineCamera sceneryView;

        [Header("Loadout")]
        [Tooltip("The weapons the player can pick, in the order the weapon picker shows them. " +
                 "Also the list the saved loadout is looked up in: a saved weapon that isn't here is forgotten.")]
        [SerializeField] private WeaponData[] weaponChoices;

        [Header("Saved progress")]
        [Tooltip("The Profile asset (in _Depth/Settings). The menu shows its banked salvage; the sub gets its saved loadout.")]
        [SerializeField] private Profile profile;

        [Tooltip("The UpgradeTree asset (in _Depth/Data/Upgrades): the upgrade page shows one card per upgrade in it. " +
                 "Empty = the UPGRADES button stays disabled.")]
        [SerializeField] private UpgradeTree upgradeTree;

        [Tooltip("The CreatureLog asset (in _Depth/Data/CreatureLog): one page per creature on the creature log page. " +
                 "Empty = the CREATURE LOG button stays disabled.")]
        [SerializeField] private CreatureLog creatureLog;

        [Header("Fading in and out")]
        [Tooltip("Seconds the menus take to fade in after CONTINUE on the main menu. They stay almost invisible at " +
                 "first, while the main menu's dark water covers the screen, so they never flash over the sea.")]
        [Min(0.01f)]
        [SerializeField] private float fadeInSeconds = 1.2f;

        [Tooltip("Seconds the menus take to fade out after BACK on the shore view, while the main menu's dark water " +
                 "covers the screen.")]
        [Min(0.01f)]
        [SerializeField] private float fadeOutSeconds = 0.4f;

        // Element names in Base.uxml. If you rename an element there, change it here too.
        private const string ScreenName = "base-screen";
        private const string BankedSalvageLabelName = "banked-salvage-label";
        private const string MenuPanelName = "menu-panel";
        private const string LoadoutPanelName = "loadout-panel";
        private const string SceneryPanelName = "scenery-panel";
        private const string SceneryButtonName = "scenery-button";            // shore view: "Back to Shore", to the scenery view
        private const string SceneryBackButtonName = "scenery-back-button";   // scenery view: "To the Sub", to the shore view
        private const string UpgradesButtonName = "upgrades-button";
        private const string CreatureLogButtonName = "creature-log-button";
        private const string CreatureLogNewStampName = "creature-log-new-stamp";   // NEW on the button
        private const string GoDivingButtonName = "go-diving-button";
        private const string StartDivingButtonName = "start-diving-button";
        private const string BackButtonName = "back-button";              // loadout view: back to the shore view
        private const string MainMenuButtonName = "main-menu-button";     // shore view: back to the main menu
        private const string StunSlotName = "stun-";               // + index + suffix: "stun-0-slot"
        private const string ExtractionSlotName = "extraction-";   // + index + suffix: "extraction-0-slot"
        private const string SlotSuffix = "-slot";                 // one of each per Submarine.WeaponsPerSlot
        private const string PickerName = "weapon-picker";
        private const string PickerTitleName = "picker-title";
        private const string PickerChoicesName = "picker-choices";
        private const string PickerCloseButtonName = "picker-close-button";
        private const string UpgradesPageName = "upgrades-page";
        private const string UpgradesCloseButtonName = "upgrades-close-button";
        private const string SkillTreeTabName = "skill-tree-tab";
        private const string HullOxygenTabName = "hull-oxygen-tab";
        private const string SkillTreePageName = "skill-tree-page";
        private const string HullOxygenPageName = "hull-oxygen-page";
        private const string UpgradesSalvageLabelName = "upgrades-salvage-label";
        private const string UpgradesDepthLabelName = "upgrades-depth-label";
        private const string ColumnName = "column-";               // + the UpgradeColumn in lower case: "column-stun"
        private const string DetailsNameLabelName = "upgrade-details-name";
        private const string DetailsDescriptionLabelName = "upgrade-details-description";
        private const string DetailsChangesName = "upgrade-details-changes";
        private const string BuyButtonName = "upgrade-buy-button";
        private const string BuyLabelName = "upgrade-buy-label";
        private const string BuyIconName = "upgrade-buy-icon";
        private const string BuyAmountName = "upgrade-buy-amount";
        private const string CreatureLogPageName = "creature-log-page";
        private const string CreatureLogCloseButtonName = "creature-log-close-button";
        private const string CreatureLogCountName = "creature-log-count";
        private const string CreatureListName = "creature-list";
        private const string CreatureStageName = "creature-stage";
        private const string CreatureStageLockName = "creature-stage-lock";
        private const string CreatureAnimationNameName = "creature-animation-name";
        private const string CreatureNextAnimationButtonName = "creature-next-animation-button";
        private const string CreatureNumberName = "creature-number";
        private const string CreatureNameName = "creature-name";
        private const string CreatureDescriptionScrollName = "creature-description-scroll";
        private const string CreatureDescriptionName = "creature-description";
        private const string CreatureStatsRowsName = "creature-stats-rows";

        // Class names in Base.uss, for the parts this script makes or finds by class instead of by name.
        private const string WeaponPictureClass = "weapon-picture";
        private const string WeaponNameClass = "weapon-name";
        private const string PickerChoiceClass = "picker-choice";
        private const string PickerChoiceEquippedClass = "picker-choice--equipped";
        private const string PickerEquippedLabelClass = "picker-equipped-label";
        private const string PickerChoiceLockedClass = "picker-choice--locked";
        private const string PickerChoiceSwapClass = "picker-choice--swap";      // in the slot's other place
        private const string PickerSwapLabelClass = "picker-swap-label";
        private const string PickerLockedLabelClass = "picker-locked-label";
        private const string TabSelectedClass = "upgrades-tab--selected";
        private const string UpgradeCardClass = "upgrade-card";
        private const string UpgradeCardNameClass = "upgrade-card-name";
        private const string UpgradeCardStatusClass = "upgrade-card-status";
        private const string CardOwnedClass = "upgrade-card--owned";
        private const string CardBuyableClass = "upgrade-card--buyable";
        private const string CardLockedClass = "upgrade-card--locked";
        private const string CardTooExpensiveClass = "upgrade-card--too-expensive";
        private const string CardSelectedClass = "upgrade-card--selected";
        private const string CardPriorityClass = "upgrade-card--priority";   // ticked Priority in the UpgradeTree
        private const string CardStatusRowClass = "upgrade-card-status-row";
        private const string IconClass = "upgrade-icon";              // a small icon; one of the two below says which
        private const string CoinIconClass = "upgrade-icon--coin";    // salvage (a price)
        private const string LockIconClass = "upgrade-icon--lock";    // not open yet (the reason follows it)
        private const string ChangeRowClass = "upgrade-change";       // one line of the details note's big text
        private const string ChangeStatClass = "upgrade-change-stat";   // "Hull", "Unlocks"
        private const string ChangeOldClass = "upgrade-change-old";     // the value now, faded
        private const string ChangeArrowClass = "upgrade-change-arrow";
        private const string ChangeNewClass = "upgrade-change-new";     // the value after buying, in stamp colour
        private const string BuyOwnedClass = "upgrade-buy-button--owned";
        private const string CreatureItemClass = "creature-item";
        private const string CreatureItemLockedClass = "creature-item--locked";
        private const string CreatureItemSelectedClass = "creature-item--selected";
        private const string CreatureThumbClass = "creature-thumb";
        private const string CreatureItemTextClass = "creature-item-text";
        private const string CreatureItemNumberClass = "creature-item-number";
        private const string CreatureItemNameClass = "creature-item-name";
        private const string CreaturePartClass = "creature-part";
        private const string CreaturePartHiddenClass = "creature-part--hidden";   // a locked creature's black shape
        private const string NewStampClass = "new-stamp";             // the rust NEW stamp on a card not looked at yet
        private const string CreatureNameLockedClass = "creature-name--locked";
        private const string CreatureStatRowClass = "creature-stat-row";
        private const string CreatureStatLabelClass = "creature-stat-label";
        private const string CreatureStatValueRowClass = "creature-stat-value-row";
        private const string CreatureStatValueClass = "creature-stat-value";

        // The block reason UpgradeTree.GetBlockReason gives when only the salvage is missing. Such a card still
        // shows its price (in red), not this text.
        private const string NotEnoughSalvageReason = "Not enough salvage";

        // Camera priorities: the higher one is shown. CHANGE CHECKLIST: both must stay ABOVE the DiveCamera's
        // Priority (unchecked = 0), so a base camera is in charge until the base closes and switches them off.
        private const int ShownPriority = 10;
        private const int HiddenPriority = 5;

        private Submarine sub;
        private VisualElement screen;
        private VisualElement menuPanel;
        private VisualElement loadoutPanel;
        private VisualElement sceneryPanel;
        private bool startingViewChosen;   // false until the first Update has picked the first view
        private float shownAmount;         // 0 = the menus are hidden, 1 = fully shown; fades between (UpdateFade)

        private VisualElement picker;
        private Label pickerTitle;
        private VisualElement pickerChoices;
        private WeaponSlot pickerSlot;   // the slot the open picker fills; null while the picker is closed
        private List<WeaponSlot> weaponSlots = new List<WeaponSlot>();   // every slot button of the loadout

        private Label bankedSalvageLabel;           // the shore view's salvage chip
        private VisualElement upgradesPage;
        private Button skillTreeTab;
        private Button hullOxygenTab;
        private VisualElement skillTreePage;
        private VisualElement hullOxygenPage;
        private Label upgradesSalvageLabel;
        private Label upgradesDepthLabel;
        private Label detailsNameLabel;
        private Label detailsDescriptionLabel;
        private VisualElement detailsChanges;       // one row per change, made by ShowUpgradeDetails
        private Button buyButton;
        private Label buyLabel;                     // "Buy", "Need", "Owned"
        private VisualElement buyIcon;              // coin or lock
        private Label buyAmount;                    // "45", "12 more", "Reach 100 m"
        private List<UpgradeCard> upgradeCards = new List<UpgradeCard>();
        private Upgrade selectedUpgrade;            // the upgrade in the details bar; null until a card is clicked

        // The creature log page (BaseScreen.CreatureLog.cs).
        private VisualElement creatureLogPage;
        private bool creatureLogOpen;
        private Label creatureCountLabel;           // "3 / 6"
        private VisualElement creatureList;
        private VisualElement creatureStage;        // the window: one element per drawn part is made in it
        private VisualElement creatureStageLock;
        private Label creatureAnimationNameLabel;   // "IDLE", under the window
        private Button creatureNextAnimationButton; // the small paper arrow inside the window's right edge
        private VisualElement creatureStatsRows;    // the Field Notes beside the window: one row per stat
        private Label creatureNumberLabel;
        private Label creatureNameLabel;
        private ScrollView creatureDescriptionScroll;
        private Label creatureDescriptionLabel;
        private List<Button> creatureButtons = new List<Button>();   // one per creature, same index as creatureLog.creatures
        private List<Label> creatureNewStamps = new List<Label>();   // each card's NEW stamp, same index; null = none
        private Label creatureLogNewStamp;          // NEW on the CREATURE LOG button
        private int selectedCreature = -1;          // the creature on show; -1 = none yet (the first unlocked one is picked)
        private int creatureAnimationIndex;         // its animation on show: an index into its animations
        private float creatureAnimationStart;       // when that animation started (a Time.unscaledTime value)
        private int creatureFrameShown;             // the picture number on show, counted from the start (not wrapped)
        private List<VisualElement> creatureStageParts = new List<VisualElement>();   // same index as the animation's parts
        private List<FlyingCreatureShot> creatureShots = new List<FlyingCreatureShot>();   // shots flying in the window now

        // One slot button of the loadout: which place on the sub it shows, and the parts that show it.
        private class WeaponSlot
        {
            public WeaponKind kind;
            public int index;                // which weapon in the slot: 0 to WeaponsPerSlot - 1
            public Button button;
            public VisualElement picture;
            public Label nameLabel;
        }

        // One card of the upgrade page: which upgrade it shows, and the parts that change with its state.
        private class UpgradeCard
        {
            public Upgrade upgrade;
            public Button button;
            public VisualElement statusIcon;   // coin (price) or lock (reason); hidden when owned
            public Label statusLabel;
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
            UiClickSound.Watch(root);   // every button on this screen clicks (UiClickSound.cs)
            screen = root.Q<VisualElement>(ScreenName);
            menuPanel = root.Q<VisualElement>(MenuPanelName);
            loadoutPanel = root.Q<VisualElement>(LoadoutPanelName);
            sceneryPanel = root.Q<VisualElement>(SceneryPanelName);
            picker = root.Q<VisualElement>(PickerName);
            pickerTitle = root.Q<Label>(PickerTitleName);
            pickerChoices = root.Q<VisualElement>(PickerChoicesName);

            bankedSalvageLabel = root.Q<Label>(BankedSalvageLabelName);
            ShowBankedSalvage();

            // Each button gets the method to run when it is clicked. "+=" adds our method to the button's
            // "clicked" list; the button calls it on a click.
            root.Q<Button>(GoDivingButtonName).clicked += OpenLoadout;
            root.Q<Button>(BackButtonName).clicked += OpenMenu;
            root.Q<Button>(MainMenuButtonName).clicked += ReturnToMainMenu;
            root.Q<Button>(StartDivingButtonName).clicked += StartDiving;
            root.Q<Button>(PickerCloseButtonName).clicked += ClosePicker;
            root.Q<Button>(SceneryButtonName).clicked += OpenScenery;
            root.Q<Button>(SceneryBackButtonName).clicked += OpenMenu;

            // No scenery camera assigned: no arrow to it, and the game starts on the shore view.
            if (sceneryView == null)
            {
                Debug.LogWarning("BaseScreen: Scenery View is empty, so the game starts on the shore view and the " +
                                 "scenery arrows are hidden. Drag the SceneryView camera into it.", this);
                root.Q<Button>(SceneryButtonName).style.display = DisplayStyle.None;
            }

            SetUpUpgradesPage(root);
            SetUpCreatureLogPage(root);   // BaseScreen.CreatureLog.cs

            // The saved weapons go on the sub BEFORE the slots are found: each slot shows whatever the sub has,
            // so they then show the saved picks.
            CheckWeaponIds();
            PutSavedLoadoutOnSub();
            RemoveLockedWeaponsFromSub();
            FillEmptyPlaces();
            FindWeaponSlots(root);
            ClosePicker();
            // The first view is chosen in the first Update (ChooseStartingView), once GameFlow has its first phase.
        }

        private void Update()
        {
            if (!startingViewChosen)
            {
                startingViewChosen = true;
                ChooseStartingView();
            }

            // Visibility rule: the base is only open while the game is at the base. During the opening credits, the
            // story intro and the main menu (before the base) the menus wait hidden, with the starting view's camera already on behind them.
            // Between the main menu and the base they fade (UpdateFade), behind the main menu's dark water.
            GamePhase phase = GameFlow.Current.GetPhase();
            if (phase == GamePhase.OpeningCredits || phase == GamePhase.StoryIntro || phase == GamePhase.MainMenu)
            {
                UpdateFade(false);
            }
            else if (phase == GamePhase.AtBase)
            {
                UpdateFade(true);
                UpdateCreatureAnimation();   // BaseScreen.CreatureLog.cs: only while its page is open
            }
            else
            {
                Close();
            }
        }

        // Fades the menus toward shown or hidden. The fade in starts very slowly (opacity = amount³), so the menus
        // stay almost invisible while the main menu's water is still covering the screen; the fade out is quick.
        private void UpdateFade(bool show)
        {
            float step = Time.unscaledDeltaTime / (show ? fadeInSeconds : fadeOutSeconds);
            shownAmount = Mathf.MoveTowards(shownAmount, show ? 1f : 0f, step);
            screen.style.opacity = shownAmount * shownAmount * shownAmount;
            screen.style.display = shownAmount > 0f ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ---------------------------------------------------------------- Views

        // The first view of this scene (see "Starting view" at the top). Runs in the first Update, before the first
        // frame is drawn. The Cinemachine brain has already picked a camera in its own Start (the one with the
        // highest Priority in the scene), so it is reset afterwards: it then cuts straight to the starting view
        // instead of gliding there from that camera.
        private void ChooseStartingView()
        {
            GamePhase phase = GameFlow.Current.GetPhase();
            bool gameJustStarted = phase == GamePhase.OpeningCredits || phase == GamePhase.StoryIntro ||
                                   phase == GamePhase.MainMenu;
            if (gameJustStarted && sceneryView != null)
            {
                OpenScenery();
            }
            else
            {
                OpenMenu();
            }

            // Straight AtBase (the scene reloaded after a dive): the menus are there from the first frame, no fade.
            if (phase == GamePhase.AtBase)
            {
                shownAmount = 1f;
            }

            for (int i = 0; i < CinemachineBrain.ActiveBrainCount; i++)
            {
                CinemachineBrain.GetActiveBrain(i).ResetState();
            }
        }

        // The shore view with the main menu.
        private void OpenMenu()
        {
            ShowView(menuPanel, shoreView);
        }

        // The camera glides to the sub, and the weapon slots are shown.
        private void OpenLoadout()
        {
            ShowView(loadoutPanel, loadoutView);
        }

        // The camera glides to the scenery, and only the arrow back is shown.
        private void OpenScenery()
        {
            ShowView(sceneryPanel, sceneryView);
        }

        // Shows one view: its panel (the others hide) and its camera (the others go below it, so Cinemachine blends
        // to it, using the Main Camera's CinemachineBrain). The scenery camera is optional (may be null).
        private void ShowView(VisualElement panel, CinemachineCamera view)
        {
            menuPanel.style.display = panel == menuPanel ? DisplayStyle.Flex : DisplayStyle.None;
            loadoutPanel.style.display = panel == loadoutPanel ? DisplayStyle.Flex : DisplayStyle.None;
            sceneryPanel.style.display = panel == sceneryPanel ? DisplayStyle.Flex : DisplayStyle.None;

            shoreView.Priority = view == shoreView ? ShownPriority : HiddenPriority;
            loadoutView.Priority = view == loadoutView ? ShownPriority : HiddenPriority;
            if (sceneryView != null)
            {
                sceneryView.Priority = view == sceneryView ? ShownPriority : HiddenPriority;
            }
        }

        // BACK on the shore view: only a request. GameFlow changes the phase to MainMenu, Update then hides the base
        // menus and the main menu sinks back in. CONTINUE there brings the phase back to AtBase, and Update shows the
        // shore view again (the shore camera stays on all along).
        private void ReturnToMainMenu()
        {
            GameFlow.Current.ReturnToMainMenu();
        }

        // GO DIVING on the loadout view: only a request. GameFlow starts the dive and changes the phase,
        // and Update then sees the new phase and closes the base.
        private void StartDiving()
        {
            GameFlow.Current.StartDive();
        }

        // Hides the menu and switches every base camera off. The DiveCamera is then the only camera left,
        // so Cinemachine blends to it, using the Default Blend on the Main Camera's CinemachineBrain.
        private void Close()
        {
            screen.style.display = DisplayStyle.None;
            shoreView.gameObject.SetActive(false);
            loadoutView.gameObject.SetActive(false);
            if (sceneryView != null)
            {
                sceneryView.gameObject.SetActive(false);
            }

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

        // A weapon the player hasn't unlocked yet (the Torpedo or the Hook before their upgrade) can't go on the sub,
        // whether it came from the save file (e.g. a save from before upgrades existed) or from the Sub prefab.
        // Its place is left empty.
        private void RemoveLockedWeaponsFromSub()
        {
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                if (IsWeaponLocked(sub.GetWeapon(WeaponKind.Stun, i)))
                {
                    sub.SetWeapon(WeaponKind.Stun, i, null);
                }
                if (IsWeaponLocked(sub.GetWeapon(WeaponKind.Extraction, i)))
                {
                    sub.SetWeapon(WeaponKind.Extraction, i, null);
                }
            }
        }

        // Every empty place on the sub gets an unlocked weapon of its slot's kind that the sub doesn't carry yet
        // (the first one in weaponChoices). Each slot has only two weapons, so this is simply "the Torpedo / the
        // Hook goes on as soon as it's unlocked": the player never has to add it in the loadout by hand. Runs when
        // the base opens (also fixes a save where the place was left empty) and right after a purchase. A place
        // can only be empty when no such weapon is left, so it never overrides a pick the player made.
        private void FillEmptyPlaces()
        {
            FillEmptyPlaces(WeaponKind.Stun);
            FillEmptyPlaces(WeaponKind.Extraction);
        }

        private void FillEmptyPlaces(WeaponKind kind)
        {
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                if (sub.GetWeapon(kind, i) != null)
                {
                    continue;
                }
                foreach (WeaponData weapon in weaponChoices)
                {
                    if (weapon != null && weapon.kind == kind && !IsWeaponLocked(weapon) && !SlotCarries(kind, weapon))
                    {
                        sub.SetWeapon(kind, i, weapon);
                        break;
                    }
                }
            }
        }

        // Whether any place of this slot (Q or E) has this weapon.
        private bool SlotCarries(WeaponKind kind, WeaponData weapon)
        {
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                if (sub.GetWeapon(kind, i) == weapon)
                {
                    return true;
                }
            }
            return false;
        }

        // Whether the UpgradeTree still keeps this weapon locked. Without an UpgradeTree nothing is locked.
        private bool IsWeaponLocked(WeaponData weapon)
        {
            return upgradeTree != null && upgradeTree.IsWeaponLocked(weapon, profile);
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

            weaponSlots.Add(slot);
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

        // Opens the picker for one slot: one choice per weapon in weaponChoices that fits the slot. The weapon the
        // sub has in this place is marked as equipped and can't be picked again; one in the other place of the same
        // slot (Q or E) swaps places with it, so a weapon is never on the sub twice; the ones not unlocked yet are
        // greyed out. Checked every time it opens, so a weapon bought on the upgrade page is pickable right away.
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
                    bool isEquipped = weapon == equipped;
                    bool inOtherPlace = !isEquipped && FindOtherPlace(slot, weapon) >= 0;
                    pickerChoices.Add(MakePickerChoice(weapon, isEquipped, inOtherPlace, equipped == null,
                                                       IsWeaponLocked(weapon)));
                }
            }

            picker.style.display = DisplayStyle.Flex;
        }

        // Where else in the same slot (Q or E) the sub carries this weapon: the place's index, or -1 if nowhere.
        private int FindOtherPlace(WeaponSlot slot, WeaponData weapon)
        {
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                if (i != slot.index && sub.GetWeapon(slot.kind, i) == weapon)
                {
                    return i;
                }
            }
            return -1;
        }

        // One button of the picker: the weapon's picture and name (same classes as the slot buttons), plus a note:
        //   in this place → an "Equipped" stamp, can't be clicked (it's already there);
        //   in the slot's other place → "Swap places" ("Move here" if this place is empty), clicking swaps them;
        //   not unlocked yet → greyed out, can't be clicked, says where to unlock it.
        private Button MakePickerChoice(WeaponData weapon, bool isEquipped, bool inOtherPlace, bool placeIsEmpty,
                                        bool isLocked)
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
                choice.SetEnabled(false);
                return choice;
            }

            if (isLocked)
            {
                choice.AddToClassList(PickerChoiceLockedClass);
                Label lockedLabel = new Label("Unlock it in Upgrades");
                lockedLabel.AddToClassList(PickerLockedLabelClass);
                choice.Add(lockedLabel);
                choice.SetEnabled(false);
                return choice;
            }

            if (inOtherPlace)
            {
                choice.AddToClassList(PickerChoiceSwapClass);
                Label swapLabel = new Label(placeIsEmpty ? "Move here" : "Swap places");
                swapLabel.AddToClassList(PickerSwapLabelClass);
                choice.Add(swapLabel);
            }

            choice.clicked += () => PickWeapon(weapon);
            return choice;
        }

        // Puts the picked weapon into the open slot: the sub shows it on its turret at once, and the slot
        // button shows its picture and name. If the weapon was in the slot's other place, that place gets the
        // weapon this one had (or becomes empty), so the two swap and nothing is on the sub twice.
        private void PickWeapon(WeaponData weapon)
        {
            int otherPlace = FindOtherPlace(pickerSlot, weapon);
            if (otherPlace >= 0)
            {
                WeaponData replaced = sub.GetWeapon(pickerSlot.kind, pickerSlot.index);
                sub.SetWeapon(pickerSlot.kind, otherPlace, replaced);
            }
            sub.SetWeapon(pickerSlot.kind, pickerSlot.index, weapon);
            ShowAllWeaponSlots();
            ClosePicker();
        }

        // Every slot button shows the weapon the sub has there now.
        private void ShowAllWeaponSlots()
        {
            foreach (WeaponSlot slot in weaponSlots)
            {
                ShowWeapon(slot.picture, slot.nameLabel, sub.GetWeapon(slot.kind, slot.index));
            }
        }

        private void ClosePicker()
        {
            picker.style.display = DisplayStyle.None;
            pickerSlot = null;
        }

        // ---------------------------------------------------------------- Banked salvage

        // The shore view's salvage chip. Changes when an upgrade is bought (the bank only grows at the end of a dive,
        // and every return to the base reloads the scene).
        private void ShowBankedSalvage()
        {
            bankedSalvageLabel.text = profile.BankedSalvage.ToString();
        }

        // ---------------------------------------------------------------- Upgrades page

        // Finds the page's parts, makes one card per upgrade, and hooks up the buttons. Without an UpgradeTree,
        // the UPGRADES button stays disabled.
        private void SetUpUpgradesPage(VisualElement root)
        {
            upgradesPage = root.Q<VisualElement>(UpgradesPageName);
            upgradesPage.style.display = DisplayStyle.None;

            Button upgradesButton = root.Q<Button>(UpgradesButtonName);
            if (upgradeTree == null)
            {
                Debug.LogWarning("BaseScreen: no Upgrade Tree assigned, so UPGRADES is disabled.", this);
                upgradesButton.SetEnabled(false);
                return;
            }

            skillTreeTab = root.Q<Button>(SkillTreeTabName);
            hullOxygenTab = root.Q<Button>(HullOxygenTabName);
            skillTreePage = root.Q<VisualElement>(SkillTreePageName);
            hullOxygenPage = root.Q<VisualElement>(HullOxygenPageName);
            upgradesSalvageLabel = root.Q<Label>(UpgradesSalvageLabelName);
            upgradesDepthLabel = root.Q<Label>(UpgradesDepthLabelName);
            detailsNameLabel = root.Q<Label>(DetailsNameLabelName);
            detailsDescriptionLabel = root.Q<Label>(DetailsDescriptionLabelName);
            detailsChanges = root.Q<VisualElement>(DetailsChangesName);
            buyButton = root.Q<Button>(BuyButtonName);
            buyLabel = root.Q<Label>(BuyLabelName);
            buyIcon = root.Q<VisualElement>(BuyIconName);
            buyAmount = root.Q<Label>(BuyAmountName);

            upgradesButton.clicked += OpenUpgrades;
            root.Q<Button>(UpgradesCloseButtonName).clicked += CloseUpgrades;
            skillTreeTab.clicked += () => ShowUpgradeTab(true);
            hullOxygenTab.clicked += () => ShowUpgradeTab(false);
            buyButton.clicked += BuySelectedUpgrade;

            MakeUpgradeCards(root);
        }

        // One card per upgrade, in its column's element ("column-" + the column in lower case, e.g. "column-stun"),
        // in the UpgradeTree's order. "Enum.GetValues" goes through every UpgradeColumn, so a new column only needs
        // its element in Base.uxml.
        private void MakeUpgradeCards(VisualElement root)
        {
            foreach (UpgradeColumn column in System.Enum.GetValues(typeof(UpgradeColumn)))
            {
                string elementName = ColumnName + column.ToString().ToLowerInvariant();
                VisualElement columnElement = root.Q<VisualElement>(elementName);
                List<Upgrade> upgrades = upgradeTree.GetColumn(column);
                if (columnElement == null)
                {
                    if (upgrades.Count > 0)
                    {
                        Debug.LogWarning("BaseScreen: Base.uxml has no element \"" + elementName + "\", so the " +
                                         column + " upgrades aren't shown.", this);
                    }
                    continue;
                }

                foreach (Upgrade upgrade in upgrades)
                {
                    columnElement.Add(MakeUpgradeCard(upgrade));
                }
            }
        }

        // A card: the upgrade's name, and a status line under it, an icon and a text (coin + price, lock +
        // "Reach 100 m", or an "Owned" stamp) set by ShowUpgradeStates.
        // A Priority upgrade (ticked in the UpgradeTree) also gets the priority class: Base.uss writes its name in
        // stamp colour, a quiet hint to buy it early.
        private Button MakeUpgradeCard(Upgrade upgrade)
        {
            UpgradeCard card = new UpgradeCard();
            card.upgrade = upgrade;

            card.button = new Button();
            card.button.AddToClassList(UpgradeCardClass);

            Label nameLabel = new Label(upgrade.displayName);
            nameLabel.AddToClassList(UpgradeCardNameClass);
            card.button.Add(nameLabel);

            card.button.EnableInClassList(CardPriorityClass, upgrade.priority);

            VisualElement statusRow = new VisualElement();
            statusRow.AddToClassList(CardStatusRowClass);
            card.button.Add(statusRow);

            card.statusIcon = new VisualElement();
            card.statusIcon.AddToClassList(IconClass);
            statusRow.Add(card.statusIcon);

            card.statusLabel = new Label();
            card.statusLabel.AddToClassList(UpgradeCardStatusClass);
            statusRow.Add(card.statusLabel);

            card.button.clicked += () => SelectUpgrade(upgrade);
            upgradeCards.Add(card);
            return card.button;
        }

        // UPGRADES on the shore view: the page opens on the skill tree, with nothing picked yet.
        private void OpenUpgrades()
        {
            menuPanel.style.display = DisplayStyle.None;
            upgradesPage.style.display = DisplayStyle.Flex;
            ShowUpgradeTab(true);
        }

        private void CloseUpgrades()
        {
            upgradesPage.style.display = DisplayStyle.None;
            menuPanel.style.display = DisplayStyle.Flex;
        }

        // Shows one of the two tabs: the skill tree (true) or the hull and oxygen levels (false). Nothing is picked
        // on the new tab, so the details note goes back to "Pick an upgrade".
        private void ShowUpgradeTab(bool skillTree)
        {
            selectedUpgrade = null;
            skillTreePage.style.display = skillTree ? DisplayStyle.Flex : DisplayStyle.None;
            hullOxygenPage.style.display = skillTree ? DisplayStyle.None : DisplayStyle.Flex;
            skillTreeTab.EnableInClassList(TabSelectedClass, skillTree);
            hullOxygenTab.EnableInClassList(TabSelectedClass, !skillTree);
            ShowUpgradeStates();
        }

        private void SelectUpgrade(Upgrade upgrade)
        {
            selectedUpgrade = upgrade;
            ShowUpgradeStates();
        }

        // BUY: only a request. GameFlow checks the rules again, takes the salvage and saves; then every card shows
        // its new state (buying one can open another, e.g. Hull level 2 after level 1). An upgrade that unlocks a
        // weapon (Torpedo, Hook) also puts it on the sub, in its slot's empty place.
        private void BuySelectedUpgrade()
        {
            if (selectedUpgrade == null)
            {
                return;
            }
            if (GameFlow.Current.BuyUpgrade(selectedUpgrade) && selectedUpgrade.unlocksWeapon != null)
            {
                FillEmptyPlaces();
                ShowAllWeaponSlots();
            }
            ShowUpgradeStates();
        }

        // Shows the current state of everything on the page: the salvage and depth record, every card, the details
        // bar. Called whenever something may have changed (opening, picking, buying).
        private void ShowUpgradeStates()
        {
            ShowBankedSalvage();
            upgradesSalvageLabel.text = profile.BankedSalvage.ToString();
            upgradesDepthLabel.text = Mathf.FloorToInt(profile.DeepestDepth) + " m";

            foreach (UpgradeCard card in upgradeCards)
            {
                ShowCardState(card);
            }
            ShowUpgradeDetails();
        }

        // One card's look and status line, from the UpgradeTree's rules:
        //   owned → an "Owned" stamp; can be bought → coin + price; only the salvage is short → coin + price, in red;
        //   anything else (depth, required upgrade) → lock + the reason, e.g. "Reach 100 m", and the card is dimmed.
        private void ShowCardState(UpgradeCard card)
        {
            bool owned = profile.HasUpgrade(card.upgrade.id);
            string reason = upgradeTree.GetBlockReason(card.upgrade, profile);
            bool buyable = reason == "";
            bool tooExpensive = reason == NotEnoughSalvageReason;
            bool locked = !owned && !buyable && !tooExpensive;

            if (owned)
            {
                card.statusLabel.text = "Owned";
            }
            else if (locked)
            {
                card.statusLabel.text = reason;
            }
            else
            {
                card.statusLabel.text = card.upgrade.cost.ToString();
            }
            ShowIcon(card.statusIcon, !owned, locked);

            card.button.EnableInClassList(CardOwnedClass, owned);
            card.button.EnableInClassList(CardBuyableClass, buyable);
            card.button.EnableInClassList(CardTooExpensiveClass, tooExpensive);
            card.button.EnableInClassList(CardLockedClass, locked);
            card.button.EnableInClassList(CardSelectedClass, card.upgrade == selectedUpgrade);
        }

        // The details note, from the most to the least important: what the upgrade changes (big, "Hull 125 -> 150",
        // the numbers always from its Changes and Unlocks Weapon), its name (small, above), and its description
        // (quiet, below). BUY shows what is needed to buy it.
        private void ShowUpgradeDetails()
        {
            detailsChanges.Clear();
            if (selectedUpgrade == null)
            {
                detailsNameLabel.text = "Pick an upgrade";
                detailsDescriptionLabel.text = "";
                buyButton.style.visibility = Visibility.Hidden;
                return;
            }

            detailsNameLabel.text = selectedUpgrade.displayName;
            detailsDescriptionLabel.text = selectedUpgrade.description;

            if (selectedUpgrade.unlocksWeapon != null)
            {
                AddChangeRow("Unlocks", null, "the " + selectedUpgrade.unlocksWeapon.displayName);
            }
            foreach (UpgradeChange change in selectedUpgrade.changes)
            {
                if (UpgradeTree.IsUnlockStat(change.stat))
                {
                    AddChangeRow("Unlocks", null, UpgradeTree.GetStatName(change));
                    continue;
                }
                float before = upgradeTree.GetValueBefore(selectedUpgrade, change, sub.GetStartingValue(change));
                AddChangeRow(UpgradeTree.GetStatName(change),
                             UpgradeTree.FormatValue(change.stat, before),
                             UpgradeTree.FormatValue(change.stat, change.value));
            }

            ShowBuyButton();
        }

        // One row of the details note's big text: "Hull  125 -> 150", or "Unlocks  the Torpedo" (no old value).
        private void AddChangeRow(string statText, string oldText, string newText)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList(ChangeRowClass);

            Label statLabel = new Label(statText);
            statLabel.AddToClassList(ChangeStatClass);
            row.Add(statLabel);

            if (oldText != null)
            {
                Label oldLabel = new Label(oldText);
                oldLabel.AddToClassList(ChangeOldClass);
                row.Add(oldLabel);

                VisualElement arrow = new VisualElement();
                arrow.AddToClassList(ChangeArrowClass);
                row.Add(arrow);
            }

            Label newLabel = new Label(newText);
            newLabel.AddToClassList(ChangeNewClass);
            row.Add(newLabel);

            detailsChanges.Add(row);
        }

        // BUY for the picked upgrade:
        //   can be bought → "Buy" + coin + price; only the salvage is short → "Need" + coin + "12 more";
        //   not open yet → lock + the reason ("Reach 100 m"); owned → a tilted "Owned" stamp.
        private void ShowBuyButton()
        {
            bool owned = profile.HasUpgrade(selectedUpgrade.id);
            string reason = upgradeTree.GetBlockReason(selectedUpgrade, profile);

            buyButton.style.visibility = Visibility.Visible;
            buyButton.SetEnabled(reason == "");
            buyButton.EnableInClassList(BuyOwnedClass, owned);

            if (owned)
            {
                buyLabel.text = "Owned";
                buyAmount.text = "";
                ShowIcon(buyIcon, false, false);
            }
            else if (reason == "")
            {
                buyLabel.text = "Buy";
                buyAmount.text = selectedUpgrade.cost.ToString();
                ShowIcon(buyIcon, true, false);
            }
            else if (reason == NotEnoughSalvageReason)
            {
                buyLabel.text = "Need";
                buyAmount.text = (selectedUpgrade.cost - profile.BankedSalvage) + " more";
                ShowIcon(buyIcon, true, false);
            }
            else
            {
                buyLabel.text = "";
                buyAmount.text = reason;
                ShowIcon(buyIcon, true, true);
            }
            buyLabel.style.display = buyLabel.text == "" ? DisplayStyle.None : DisplayStyle.Flex;
            buyAmount.style.display = buyAmount.text == "" ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // Shows a small icon as a coin (a price) or a lock (not open yet), or hides it.
        private void ShowIcon(VisualElement icon, bool shown, bool locked)
        {
            icon.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            icon.EnableInClassList(CoinIconClass, !locked);
            icon.EnableInClassList(LockIconClass, locked);
        }
    }
}
