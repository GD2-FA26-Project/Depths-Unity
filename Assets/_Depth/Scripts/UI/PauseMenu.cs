using System.Collections.Generic;
using Depths.Core;
using Depths.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE PAUSE MENU: the popup while the game is paused (Escape during the dive), the tutorial page and tutorial
    /// cards.
    ///   Pause menu page:
    ///     - RESUME:    back to the dive, everything exactly where it was (Escape does the same).
    ///     - TUTORIAL:  opens the tutorial page.
    ///     - MAP:       opens the map (a screen of its own: the MapScreen).
    ///     - END DIVE:  ends the dive here and opens the results popup; the salvage is kept.
    ///   Tutorial page: a list of small tutorials on the left (from the Tutorials asset), the picked one on the right:
    ///     its animation (a TutorialStage prefab, filmed by a camera of this menu) over a caption with a few big words.
    ///     A tutorial whose upgrade isn't owned yet is locked: listed in faded pencil with the upgrade's name, and
    ///     picking it shows its first frame under a lock and "Unlock HOOK". X (or Escape) goes back to the menu.
    ///   Tutorial cards: the same page without the list and the X, showing the cards GameFlow was asked for
    ///     (GetTutorialCards: the TutorialGuide asks, in a dive or at the base) one after the other, with "1 / 3" in
    ///     the heading. BACK (left) goes to the card before, NEXT (right) to the next one; the last card has GOT IT
    ///     in the middle instead of NEXT (so a double click on NEXT can't close it unread), which goes back to the
    ///     dive or the base.
    ///     Escape resumes at once. New cards fade in (CardFadeSeconds).
    ///
    /// Owns: showing these pages and their buttons; which tutorial is picked, and which card is showing; whether a
    ///       tutorial is locked (its upgrade owned in the Profile); the camera that films the tutorial animations,
    ///       and the animation on show.
    /// Never does: pause, resume, switch pages or end anything itself. GameFlow handles the keys, the freeze and
    ///       which page shows; the buttons only ASK GameFlow (Resume, OpenPausePage, ClosePausePage, EndDiveEarly).
    ///       It never changes the Profile, and never decides which cards show or when (the TutorialGuide).
    ///
    /// Visibility rule: each pause page while GameFlow.Current.GetPausePage() is its page (Menu; Tutorial or
    /// TutorialCard for the tutorial page; pausing is not a phase: the phase stays Diving).
    ///
    /// How the animation gets on the page: while the tutorial page is open, a camera of this menu films the picked
    /// tutorial's stage, made far above the level (StagePosition) where nothing else is, into a picture (a
    /// RenderTexture), and the page's picture box shows that picture. The game is paused, so the stage plays in real
    /// time (TutorialStage switches its Animators to Unscaled Time). Closing the page removes the stage and switches
    /// the camera off.
    ///
    /// To change...
    ///   - a tutorial (text, lock, animation), or add one:  _Depth/Data/Tutorials/Tutorials.asset.
    ///   - how to make an animation:       TutorialStage.cs.
    ///   - the buttons, the page layout:   _Depth/UI/Pause.uxml. A new button also needs a line in Start.
    ///   - how it looks:                   Popup.uss (shared with the results popup).
    ///
    /// Setup: the PauseMenu prefab (_Depth/Prefabs/UI) in every scene with a sub: a UIDocument
    /// (Source Asset = Pause.uxml, Panel Settings assigned, Sort Order 5: above the Hud, below GameFlow's fade),
    /// and this component with the Tutorials, Profile and UpgradeTree assets assigned. The scene also needs a GameFlow,
    /// and the MapScreen prefab for the MAP button.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PauseMenu : MonoBehaviour
    {
        [Tooltip("The Tutorials asset (_Depth/Data/Tutorials): every tutorial of the tutorial page, in list order.")]
        [SerializeField] private TutorialList tutorials;

        [Tooltip("The Profile asset (_Depth/Settings): which upgrades the player owns, to know which tutorials are " +
                 "locked. Only read.")]
        [SerializeField] private Profile profile;

        [Tooltip("The UpgradeTree asset (_Depth/Data/Upgrades): the name of the upgrade a locked tutorial needs.")]
        [SerializeField] private UpgradeTree upgradeTree;

        // Element names in Pause.uxml. If you rename an element there, change it here too.
        private const string MenuName = "pause-menu";
        private const string ResumeButtonName = "resume-button";
        private const string TutorialButtonName = "tutorial-button";
        private const string MapButtonName = "map-button";
        private const string EndDiveButtonName = "end-dive-button";
        private const string TutorialPageName = "tutorial-page";
        private const string TutorialCloseButtonName = "tutorial-close-button";
        private const string TutorialHeadingName = "tutorial-heading";
        private const string CardButtonsName = "tutorial-card-buttons";
        private const string CardBackButtonName = "tutorial-card-back-button";
        private const string CardDoneButtonName = "tutorial-card-done-button";
        private const string CardNextButtonName = "tutorial-card-next-button";
        private const string TutorialListName = "tutorial-list";
        private const string TutorialStageName = "tutorial-stage";
        private const string TutorialStageEmptyName = "tutorial-stage-empty";
        private const string TutorialStageLockName = "tutorial-stage-lock";
        private const string TutorialTitleName = "tutorial-title";
        private const string TutorialLinesName = "tutorial-lines";
        private const string TutorialNoteName = "tutorial-note";

        // Classes in Popup.uss for the elements made here.
        private const string SectionClass = "tutorial-section";
        private const string ItemClass = "tutorial-item";
        private const string ItemNameClass = "tutorial-item-name";
        private const string ItemNeedsClass = "tutorial-item-needs";
        private const string ItemNeedsLabelClass = "tutorial-item-needs-label";
        private const string ItemSelectedClass = "tutorial-item--selected";
        private const string ItemLockedClass = "tutorial-item--locked";
        private const string LockIconClass = "tutorial-lock-icon";
        private const string StageLockedClass = "tutorial-stage--locked";
        private const string LineClass = "tutorial-line";
        private const string LineLabelClass = "tutorial-line-label";
        private const string LineKeyClass = "tutorial-line-key";
        private const string SmudgedWordClass = "tutorial-smudged-word";
        private const string SmudgeClass = "tutorial-smudge";
        private const string SmudgeMark = "[smudge]";   // at the end of a line's key (TutorialLine.key)
        private const string SmudgedText = "???";       // what shows faintly under the blot

        // Where the tutorial stages are made: far above the level and the base, where no other camera looks and the
        // stage camera sees nothing but the stage.
        private static readonly Vector3 StagePosition = new Vector3(0f, 3000f, 0f);

        // The size of the filmed picture, in pixels. CHANGE CHECKLIST: 16:9, like TutorialStage.Aspect and the
        // picture box (.tutorial-stage in Popup.uss); see "Change the shape of the tutorial picture" in ARCHITECTURE.md.
        private const int StagePictureWidth = 1280;
        private const int StagePictureHeight = 720;

        // Real seconds new tutorial cards take to fade in, while GameFlow slows the world to a stop (keep it close to
        // GameFlow's Card Slow Down Seconds).
        private const float CardFadeSeconds = 0.4f;

        // The pages.
        private VisualElement menu;
        private VisualElement tutorialPage;

        // The tutorial page's parts.
        private Button tutorialCloseButton;
        private Label headingLabel;
        private VisualElement cardButtons;      // the row of the three card buttons
        private Button cardBackButton;
        private Button cardDoneButton;
        private Button cardNextButton;
        private ScrollView tutorialList;
        private VisualElement stageView;
        private Label stageEmptyLabel;
        private VisualElement stageLock;
        private Label titleLabel;
        private VisualElement linesElement;
        private Label noteLabel;

        // The list's buttons, one per tutorial, in the asset's order (same index as tutorials.tutorials).
        private List<Button> tutorialButtons = new List<Button>();
        private int selectedIndex = -1;           // the picked tutorial; -1 = none yet (the first open one is picked)
        private PausePage tutorialPageShowing;    // the page's mode last frame: Tutorial, TutorialCard, or None (closed)

        // Tutorial cards: the ones asked for (GameFlow's array, so a new request is noticed), the tutorials they are
        // (indexes into tutorials.tutorials; titles the asset doesn't have are left out) and which one is showing.
        private string[] cardsOnShow;
        private List<int> cardTutorials = new List<int>();
        private int cardIndex;
        private float cardsFadeStart;             // when the cards on show started fading in (a Time.unscaledTime value)

        // Filming the animation: made the first time the page opens, kept until the menu is destroyed.
        private GameObject stageHolder;           // at StagePosition: the camera and the stage on show are its children
        private Camera stageCamera;               // switched on only while the page is open
        private RenderTexture stagePicture;       // what the camera films; the picture box shows it
        private TutorialStage stageOnShow;        // the picked tutorial's stage, or null

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the pages from Pause.uxml,
        // and GameFlow has registered itself as GameFlow.Current (in its OnEnable) and loaded the Profile (in its Awake).
        private void Start()
        {
            if (GameFlow.Current == null)
            {
                Debug.LogError("PauseMenu: the scene needs a GameFlow.");
                enabled = false;
                return;
            }

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            UiClickSound.Watch(root);   // every button on this screen clicks (UiClickSound.cs)
            menu = root.Q<VisualElement>(MenuName);
            tutorialPage = root.Q<VisualElement>(TutorialPageName);

            tutorialCloseButton = root.Q<Button>(TutorialCloseButtonName);
            headingLabel = root.Q<Label>(TutorialHeadingName);
            cardButtons = root.Q<VisualElement>(CardButtonsName);
            cardBackButton = root.Q<Button>(CardBackButtonName);
            cardDoneButton = root.Q<Button>(CardDoneButtonName);
            cardNextButton = root.Q<Button>(CardNextButtonName);
            tutorialList = root.Q<ScrollView>(TutorialListName);
            stageView = root.Q<VisualElement>(TutorialStageName);
            stageEmptyLabel = root.Q<Label>(TutorialStageEmptyName);
            stageLock = root.Q<VisualElement>(TutorialStageLockName);
            titleLabel = root.Q<Label>(TutorialTitleName);
            linesElement = root.Q<VisualElement>(TutorialLinesName);
            noteLabel = root.Q<Label>(TutorialNoteName);

            // A click can't be polled, so each button gets the method to run when it is clicked.
            root.Q<Button>(ResumeButtonName).clicked += Resume;
            root.Q<Button>(TutorialButtonName).clicked += OpenTutorial;
            root.Q<Button>(MapButtonName).clicked += OpenMap;
            root.Q<Button>(EndDiveButtonName).clicked += EndDive;
            tutorialCloseButton.clicked += ClosePage;
            cardBackButton.clicked += PreviousCard;
            cardNextButton.clicked += NextCard;
            cardDoneButton.clicked += ClosePage;

            ShowOnlyWhen(menu, false);
            ShowOnlyWhen(tutorialPage, false);

            CheckTutorialAssets();
        }

        // Visibility rule: each pause page only while it is GameFlow's pause page.
        // (Update still runs while the world is frozen.)
        private void Update()
        {
            PausePage page = GameFlow.Current.GetPausePage();
            ShowOnlyWhen(menu, page == PausePage.Menu);
            bool tutorialShowing = page == PausePage.Tutorial || page == PausePage.TutorialCard;
            ShowOnlyWhen(tutorialPage, tutorialShowing);

            // The tutorial page fills itself when it opens (as the list or as cards) and stops filming when it closes.
            PausePage nowShowing = tutorialShowing ? page : PausePage.None;
            if (nowShowing != tutorialPageShowing)
            {
                if (tutorialPageShowing != PausePage.None)
                {
                    OnTutorialPageClosed();
                }
                tutorialPageShowing = nowShowing;
                if (nowShowing == PausePage.Tutorial)
                {
                    OnTutorialPageOpened();
                }
                else if (nowShowing == PausePage.TutorialCard)
                {
                    OnCardsOpened();
                }
            }

            // New cards fade in; the tutorial list (and cards coming back from the map) show at once.
            float opacity = 1f;
            if (nowShowing == PausePage.TutorialCard)
            {
                opacity = Mathf.Clamp01((Time.unscaledTime - cardsFadeStart) / CardFadeSeconds);
            }
            tutorialPage.style.opacity = opacity;
        }

        // The camera and its picture aren't part of the scene file, so they are cleaned up by hand.
        private void OnDestroy()
        {
            if (stageHolder != null)
            {
                Destroy(stageHolder);
            }
            if (stagePicture != null)
            {
                stagePicture.Release();
                Destroy(stagePicture);
            }
        }

        // Shows the element if 'shown' is true, hides it otherwise.
        private static void ShowOnlyWhen(VisualElement element, bool shown)
        {
            if (shown)
            {
                element.style.display = DisplayStyle.Flex;
            }
            else
            {
                element.style.display = DisplayStyle.None;
            }
        }

        // ---------------------------------------------------------------- Buttons
        // Every button is only a request: GameFlow changes the page (or ends the pause), and Update then shows
        // the right page.

        // RESUME: GameFlow unfreezes the world and gives the sub back.
        private void Resume()
        {
            GameFlow.Current.Resume();
        }

        // TUTORIAL: the tutorial page. Its X comes back here.
        private void OpenTutorial()
        {
            GameFlow.Current.OpenPausePage(PausePage.Tutorial);
        }

        // MAP: the map (the MapScreen shows itself). Its CLOSE comes back here.
        private void OpenMap()
        {
            GameFlow.Current.OpenPausePage(PausePage.Map);
        }

        // END DIVE: GameFlow ends the dive and opens the results.
        private void EndDive()
        {
            GameFlow.Current.EndDiveEarly();
        }

        // X on the tutorial page: back to the menu (or to the dive, if the pause started on this page).
        private void ClosePage()
        {
            GameFlow.Current.ClosePausePage();
        }

        // BACK under a tutorial card: the card before (the button is hidden on the first one).
        private void PreviousCard()
        {
            if (cardIndex > 0)
            {
                cardIndex--;
                ShowCard();
            }
        }

        // NEXT under a tutorial card: the next card (the button is hidden on the last one, where GOT IT shows instead
        // and asks GameFlow to go back to the dive, like the list's X).
        private void NextCard()
        {
            if (cardIndex < cardTutorials.Count - 1)
            {
                cardIndex++;
                ShowCard();
            }
        }

        // ---------------------------------------------------------------- Tutorial page: list and caption

        // The list is made again each time the page opens, so the locks are always up to date. The picked tutorial
        // is kept between openings; the first time, the first open tutorial is picked.
        private void OnTutorialPageOpened()
        {
            SetCardMode(false);
            BuildTutorialList();

            if (selectedIndex < 0 || selectedIndex >= tutorialButtons.Count)
            {
                selectedIndex = FindFirstOpenTutorial();
            }
            if (selectedIndex >= 0)
            {
                SelectTutorial(selectedIndex);
            }
        }

        // The page closed: the stage goes, and the camera stops filming.
        private void OnTutorialPageClosed()
        {
            RemoveStage();
            if (stageCamera != null)
            {
                stageCamera.enabled = false;
            }
        }

        // One button per tutorial, with a group heading each time the group changes.
        private void BuildTutorialList()
        {
            tutorialList.Clear();
            tutorialButtons.Clear();
            if (tutorials == null)
            {
                return;
            }

            for (int i = 0; i < tutorials.tutorials.Count; i++)
            {
                Tutorial tutorial = tutorials.tutorials[i];
                bool newGroup = i == 0 || tutorial.section != tutorials.tutorials[i - 1].section;
                if (newGroup)
                {
                    Label heading = new Label(tutorial.section.ToString().ToUpper());
                    heading.AddToClassList(SectionClass);
                    tutorialList.Add(heading);
                }

                Button button = MakeTutorialButton(i);
                tutorialList.Add(button);
                tutorialButtons.Add(button);
            }
        }

        // A tutorial in the list: its name, and if it's locked, a lock and the name of the upgrade it needs.
        private Button MakeTutorialButton(int index)
        {
            Tutorial tutorial = tutorials.tutorials[index];

            Button button = new Button();
            button.AddToClassList(ItemClass);

            Label nameLabel = new Label(tutorial.title);
            nameLabel.AddToClassList(ItemNameClass);
            button.Add(nameLabel);

            if (IsLocked(tutorial))
            {
                button.AddToClassList(ItemLockedClass);

                VisualElement needs = new VisualElement();
                needs.AddToClassList(ItemNeedsClass);
                button.Add(needs);

                VisualElement lockIcon = new VisualElement();
                lockIcon.AddToClassList(LockIconClass);
                needs.Add(lockIcon);

                Label needsLabel = new Label(GetUnlockName(tutorial));
                needsLabel.AddToClassList(ItemNeedsLabelClass);
                needs.Add(needsLabel);
            }

            // "() => SelectTutorial(index)" is a tiny method made on the spot: a click picks this tutorial.
            button.clicked += () => SelectTutorial(index);
            return button;
        }

        // Picks a tutorial: outlines it in the list, and shows its caption and its animation.
        private void SelectTutorial(int index)
        {
            selectedIndex = index;
            for (int i = 0; i < tutorialButtons.Count; i++)
            {
                tutorialButtons[i].EnableInClassList(ItemSelectedClass, i == index);
            }

            Tutorial tutorial = tutorials.tutorials[index];
            bool locked = IsLocked(tutorial);
            ShowCaption(tutorial, locked);
            ShowStage(tutorial, locked);
        }

        // The caption: the name (small), the big lines, the quiet sentence. A locked tutorial says what unlocks it
        // instead, in the same big-line style ("Unlock  HOOK").
        private void ShowCaption(Tutorial tutorial, bool locked)
        {
            titleLabel.text = tutorial.title;
            linesElement.Clear();

            if (locked)
            {
                linesElement.Add(MakeLine("Unlock", GetUnlockName(tutorial).ToUpper()));
                noteLabel.text = "Buy it in Upgrades at the base.";
                return;
            }

            foreach (TutorialLine line in tutorial.lines)
            {
                linesElement.Add(MakeLine(line.label, line.key));
            }
            noteLabel.text = tutorial.note;
        }

        // One big line: the plain part in ink, then the part to remember in the stamp colour. A key ending in
        // [smudge] ends with "???" under an ink blot instead of those letters, like the smudged name on the main menu.
        private VisualElement MakeLine(string label, string key)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList(LineClass);

            Label labelPart = new Label(label);
            labelPart.AddToClassList(LineLabelClass);
            row.Add(labelPart);

            bool smudged = key.EndsWith(SmudgeMark);
            if (smudged)
            {
                key = key.Substring(0, key.Length - SmudgeMark.Length).TrimEnd();
            }

            Label keyPart = new Label(key);
            keyPart.AddToClassList(LineKeyClass);
            row.Add(keyPart);

            if (smudged)
            {
                // The word, then the blot on top of it (added later = drawn later).
                VisualElement smudgedWord = new VisualElement();
                smudgedWord.AddToClassList(SmudgedWordClass);

                Label hidden = new Label(SmudgedText);
                hidden.AddToClassList(LineKeyClass);
                smudgedWord.Add(hidden);

                VisualElement smudge = new VisualElement();
                smudge.AddToClassList(SmudgeClass);
                smudgedWord.Add(smudge);

                row.Add(smudgedWord);
            }
            return row;
        }

        // Whether the tutorial waits for an upgrade the player doesn't own yet.
        private bool IsLocked(Tutorial tutorial)
        {
            if (string.IsNullOrEmpty(tutorial.needsUpgrade) || profile == null)
            {
                return false;
            }
            return !profile.HasUpgrade(tutorial.needsUpgrade);
        }

        // The player-facing name of the upgrade a tutorial needs (e.g. "Hook"), or its id if the tree doesn't have it.
        private string GetUnlockName(Tutorial tutorial)
        {
            if (upgradeTree != null)
            {
                Upgrade upgrade = upgradeTree.FindUpgrade(tutorial.needsUpgrade);
                if (upgrade != null)
                {
                    return upgrade.displayName;
                }
            }
            return tutorial.needsUpgrade;
        }

        // The index of the first tutorial that isn't locked, or -1 if the list is empty.
        private int FindFirstOpenTutorial()
        {
            if (tutorials == null || tutorials.tutorials.Count == 0)
            {
                return -1;
            }
            for (int i = 0; i < tutorials.tutorials.Count; i++)
            {
                if (!IsLocked(tutorials.tutorials[i]))
                {
                    return i;
                }
            }
            return 0;
        }

        // Missing assets, or an upgrade id the tree doesn't know (that tutorial would stay locked forever).
        private void CheckTutorialAssets()
        {
            if (tutorials == null || profile == null || upgradeTree == null)
            {
                Debug.LogError("PauseMenu: assign the Tutorials, Profile and UpgradeTree assets on the PauseMenu prefab.", this);
                return;
            }

            foreach (Tutorial tutorial in tutorials.tutorials)
            {
                bool needsUpgrade = !string.IsNullOrEmpty(tutorial.needsUpgrade);
                if (needsUpgrade && upgradeTree.FindUpgrade(tutorial.needsUpgrade) == null)
                {
                    Debug.LogError("PauseMenu: the tutorial \"" + tutorial.title + "\" needs the upgrade \"" +
                                   tutorial.needsUpgrade + "\", which isn't in the UpgradeTree asset. Check its id.", tutorials);
                }
            }
        }

        // ---------------------------------------------------------------- Tutorial cards

        // The page opened as cards. New cards start at the first one; the same cards (back from the map, opened
        // with M over a card) carry on where they were.
        private void OnCardsOpened()
        {
            SetCardMode(true);
            string[] cards = GameFlow.Current.GetTutorialCards();
            if (cards != cardsOnShow)
            {
                cardsOnShow = cards;
                cardIndex = 0;
                cardsFadeStart = Time.unscaledTime;
                FindCardTutorials();
            }

            if (cardTutorials.Count == 0)
            {
                GameFlow.Current.ClosePausePage();   // none of the titles exist: nothing to show
                return;
            }
            ShowCard();
        }

        // Turns the asked-for titles into tutorials. A title the Tutorials asset doesn't have is left out, with an error.
        private void FindCardTutorials()
        {
            cardTutorials.Clear();
            foreach (string title in cardsOnShow)
            {
                int index = FindTutorial(title);
                if (index >= 0)
                {
                    cardTutorials.Add(index);
                }
                else
                {
                    Debug.LogError("PauseMenu: there is no tutorial called \"" + title + "\" in the Tutorials asset. " +
                                   "Check the title in TutorialGuide.cs.", tutorials);
                }
            }
        }

        // Cards hide the list and the X and show the card buttons; the list shows them the other way round.
        private void SetCardMode(bool cards)
        {
            ShowOnlyWhen(tutorialList, !cards);
            ShowOnlyWhen(tutorialCloseButton, !cards);
            ShowOnlyWhen(cardButtons, cards);
            if (!cards)
            {
                headingLabel.text = "Tutorial";
            }
        }

        // Shows the card at cardIndex: its caption and its animation (never locked), "2 / 3" in the heading, and the
        // buttons that fit: BACK unless it's the first card, NEXT unless it's the last, GOT IT only on the last.
        private void ShowCard()
        {
            Tutorial tutorial = tutorials.tutorials[cardTutorials[cardIndex]];
            ShowCaption(tutorial, false);
            ShowStage(tutorial, false);

            int count = cardTutorials.Count;
            headingLabel.text = count > 1 ? "Tutorial   " + (cardIndex + 1) + " / " + count : "Tutorial";

            bool isFirst = cardIndex == 0;
            bool isLast = cardIndex == count - 1;
            KeepSlotWhen(cardBackButton, !isFirst);
            KeepSlotWhen(cardDoneButton, isLast);
            KeepSlotWhen(cardNextButton, !isLast);
        }

        // Shows the button if 'shown' is true, otherwise hides it but keeps its space, so the other buttons stay put.
        private static void KeepSlotWhen(VisualElement element, bool shown)
        {
            element.style.visibility = shown ? Visibility.Visible : Visibility.Hidden;
        }

        // The index of the tutorial with this title (exactly as in the asset), or -1 if there is none.
        private int FindTutorial(string title)
        {
            if (tutorials == null)
            {
                return -1;
            }
            for (int i = 0; i < tutorials.tutorials.Count; i++)
            {
                if (tutorials.tutorials[i].title == title)
                {
                    return i;
                }
            }
            return -1;
        }

        // ---------------------------------------------------------------- Tutorial page: the animation

        // Shows the tutorial's stage in the picture box: playing, or held on its first frame under a lock when the
        // tutorial is locked. Without a stage, the box says the animation is coming (or shows only the lock).
        private void ShowStage(Tutorial tutorial, bool locked)
        {
            RemoveStage();

            ShowOnlyWhen(stageLock, locked);
            stageView.EnableInClassList(StageLockedClass, locked);

            if (tutorial.stage == null)
            {
                ShowOnlyWhen(stageEmptyLabel, !locked);
                stageView.style.backgroundImage = StyleKeyword.Null;   // back to the plain box from Popup.uss
                if (stageCamera != null)
                {
                    stageCamera.enabled = false;
                }
                return;
            }

            ShowOnlyWhen(stageEmptyLabel, false);
            MakeStageCamera();

            stageOnShow = Instantiate(tutorial.stage, stageHolder.transform);
            stageOnShow.transform.localPosition = Vector3.zero;
            stageOnShow.SetPlaying(!locked);

            stageCamera.orthographicSize = stageOnShow.GetFrameHeight() / 2f;
            stageCamera.backgroundColor = stageOnShow.GetWaterColor();
            stageCamera.enabled = true;
            stageView.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(stagePicture));
        }

        // The stage on show goes away (another tutorial was picked, or the page closed).
        private void RemoveStage()
        {
            if (stageOnShow != null)
            {
                Destroy(stageOnShow.gameObject);
                stageOnShow = null;
            }
        }

        // Makes the stage holder, its camera and the picture the camera films into, the first time they are needed.
        // The camera looks straight at the holder; a stage made under the holder is centered in the picture.
        private void MakeStageCamera()
        {
            if (stageHolder != null)
            {
                return;
            }

            stageHolder = new GameObject("Tutorial Stage (made by the PauseMenu)");
            stageHolder.transform.position = StagePosition;

            stagePicture = new RenderTexture(StagePictureWidth, StagePictureHeight, 16);
            stagePicture.Create();

            GameObject cameraObject = new GameObject("Tutorial Stage Camera");
            cameraObject.transform.SetParent(stageHolder.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 0f, -10f);

            stageCamera = cameraObject.AddComponent<Camera>();
            stageCamera.orthographic = true;
            stageCamera.clearFlags = CameraClearFlags.SolidColor;
            stageCamera.nearClipPlane = 0.1f;
            stageCamera.farClipPlane = 20f;
            stageCamera.targetTexture = stagePicture;
            stageCamera.enabled = false;
        }
    }
}
