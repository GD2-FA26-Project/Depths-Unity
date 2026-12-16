using System.Globalization;
using Depths.Core;
using Depths.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE MAIN MENU: a page torn from a former researcher's field journal, sinking slowly through the deep sea.
    /// The sea behind it is the real game sea (SeaBackdrop, with its bubbles) at the deepest depth the player has
    /// reached, so the menu looks deeper and darker as the journal goes on (just below the surface in a new one).
    /// Its contents are the menu: I. Continue the dive, II. Start a new journal, III. Settings, IV. Credits, V. Quit.
    /// The page also shows the researcher's washed-out last entry (story text, in MainMenu.uxml) and the player's
    /// own notes: the deepest depth and the banked salvage, from the Profile.
    ///
    /// Owns: the menu's motion (the page sways), how deep the sea behind it is while it shows (it asks SeaBackdrop),
    ///       changing what the page says (settings, the credits, the "Tear out every page?" check before a new
    ///       journal) and the leaving animation (the page floats up off the screen while the view moves back to the
    ///       base). Also the OPENING CREDITS: the same names on a black screen at game start (see below).
    /// Never does: decide phases, delete the save or quit by itself. It only ASKS GameFlow.ContinueFromMainMenu(),
    ///       GameFlow.StartNewJournal() and GameFlow.QuitGame(). It only reads the Profile.
    ///
    /// Visibility rule: shown while GameFlow's phase is MainMenu. When the phase moves on (Continue), it plays its
    /// leaving animation: dark water covers the screen, the view jumps back to the base behind it, then the water
    /// clears while the page floats up off the screen, at the same pace (BACK from the base does the same the
    /// other way). Then it hides. After the story intro, the sea
    /// glides quickly from the story's depth to the menu's. If the scene starts without the main menu (a return from a
    /// dive, a new journal, Show Main Menu At Game Start unticked), it stays hidden. When the phase comes back to
    /// MainMenu later (BACK on the base's shore view), the page sinks back in from above, showing its front side
    /// and the player's notes as they are now.
    ///
    /// Opening credits: shown while GameFlow's phase is OpeningCredits (once per game start, before the story intro
    /// or the main menu). The names fade in on black, stay, fade out (a click anywhere skips ahead to the fade out),
    /// then it ASKS GameFlow.FinishOpeningCredits(). When the phase moves on, the black fades away over the story
    /// page or the main menu. The names are written once, on the credits page in MainMenu.uxml ("credits-list");
    /// Start copies them onto the black screen ("opening-credits-list").
    ///
    /// The layout is in _Depth/UI/MainMenu.uxml and its looks in MainMenu.uss. The art is in _Depth/Art/UI
    /// (menu_page, ink_smudge).
    ///
    /// Setup: the MainMenu prefab (_Depth/Prefabs/UI): a UIDocument (Source Asset = MainMenu.uxml, Panel Settings
    /// assigned, Sort Order 6: above the popups, below GameFlow's fade) and this component with the Profile asset
    /// assigned, and a SeaBackdrop (nothing to assign). The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MainMenu : MonoBehaviour
    {
        [Tooltip("The Profile asset (in _Depth/Settings): read for the deepest depth and the banked salvage.")]
        [SerializeField] private Profile profile;

        [Header("Sinking page")]
        [Tooltip("How far the page drifts up and down, in pixels (at 1920x1080).")]
        [SerializeField] private float swayHeight = 12f;

        [Tooltip("How far the page drifts sideways, in pixels (at 1920x1080).")]
        [SerializeField] private float swayWidth = 8f;

        [Tooltip("How far the page rocks either way, in degrees, around its -5 degree tilt.")]
        [SerializeField] private float swayDegrees = 1.5f;

        [Tooltip("Seconds for one slow up-and-down drift.")]
        [Min(0.1f)]
        [SerializeField] private float swaySeconds = 10f;

        [Header("Changing the page and leaving")]
        [Tooltip("Seconds for the text to wash out and the new text to soak in (to settings, to the new-journal " +
                 "check, and back). Half for each.")]
        [Min(0.05f)]
        [SerializeField] private float washSeconds = 0.8f;

        [Tooltip("How far the old text runs down while it washes out, in pixels.")]
        [SerializeField] private float inkRunDistance = 10f;

        [Tooltip("Seconds for the page to float up off the screen after Continue (and the dark water to clear " +
                 "at the same pace). Also the seconds it takes to sink back in after BACK on the base.")]
        [Min(0.05f)]
        [SerializeField] private float leaveSeconds = 1.2f;

        [Tooltip("How far above its place the page starts when it sinks back in (after BACK on the base), in " +
                 "pixels. (Leaving, it always floats up until it is off the screen.)")]
        [SerializeField] private float leaveRise = 900f;

        [Tooltip("Seconds the dark water takes to cover the screen before the view jumps between the sea and the " +
                 "base (Continue, BACK on the base). Then it clears over Leave Seconds, at the same pace as the " +
                 "page moves.")]
        [Min(0.05f)]
        [SerializeField] private float coverSeconds = 0.4f;

        [Header("Opening credits (the names on black at game start)")]
        [Tooltip("Seconds the names take to fade in, and again to fade out.")]
        [Min(0.05f)]
        [SerializeField] private float creditsFadeSeconds = 1f;

        [Tooltip("Seconds the names stay fully shown between fading in and out.")]
        [Min(0f)]
        [SerializeField] private float creditsHoldSeconds = 4f;

        [Tooltip("Seconds the black takes to fade away once the names are gone, showing the story page or the menu.")]
        [Min(0.05f)]
        [SerializeField] private float creditsBlackFadeSeconds = 1f;

        // Element names in MainMenu.uxml. If you rename an element there, change it here too.
        private const string ScreenName = "main-menu";
        private const string PageName = "page";
        private const string WaterCoverName = "water-cover";
        private const string FrontName = "page-front";
        private const string BackName = "page-back";
        private const string ConfirmName = "page-confirm";
        private const string CreditsName = "page-credits";
        private const string CreditsListName = "credits-list";
        private const string OpeningCreditsName = "opening-credits";
        private const string OpeningCreditsListName = "opening-credits-list";
        private const string DeepestLabelName = "deepest-label";
        private const string BankedLabelName = "banked-label";
        private const string ContinueButtonName = "continue-button";
        private const string NewJournalButtonName = "new-journal-button";
        private const string SettingsButtonName = "settings-button";
        private const string CreditsButtonName = "credits-button";
        private const string CreditsBackButtonName = "credits-back-button";
        private const string QuitButtonName = "quit-button";
        private const string SettingsBackButtonName = "settings-back-button";
        private const string ConfirmNewButtonName = "confirm-new-button";
        private const string CancelNewButtonName = "cancel-new-button";

        // The page's tilt in MainMenu.uss (.page rotate). The sway rocks around it.
        private const float PageTilt = -5f;

        // Leaving: how far above the top of the screen the page's bottom edge ends up, in pixels (room for its tilt
        // and sway, so no corner stays in view).
        private const float LeaveClearance = 80f;

        private VisualElement screen;
        private VisualElement page;
        private VisualElement waterCover;  // dark water over the whole screen, hiding the jump between sea and base
        private VisualElement front;
        private VisualElement back;
        private VisualElement confirm;
        private VisualElement credits;
        private SeaBackdrop sea;

        private bool hasShown;            // the menu was open this scene (so it leaves with an animation)
        private bool leaving;             // playing the leaving animation
        private bool hidden;              // done: hidden until the phase is MainMenu again (BACK on the base)
        private float leaveStartTime;     // a Time.unscaledTime value
        private bool dipping;             // this leave / arrive goes through the water cover (the view jumps)
        private bool viewJumped;          // the view has jumped behind the cover (sea → base, or base → sea)
        private float dipStartTime;       // a Time.unscaledTime value
        private bool arriving;            // sinking back in from above after BACK on the base (Reopen)
        private float arriveStartTime;    // a Time.unscaledTime value

        private VisualElement shownSide;  // the side the page shows now (front, back, credits or confirm)
        private bool washing;             // changing what the page says (StartWash)
        private VisualElement washFrom;   // the side washing out
        private VisualElement washTo;     // the side soaking in
        private bool washSwapped;         // the old side is gone, the new one is showing (the second half)
        private float washStartTime;      // a Time.unscaledTime value

        private VisualElement openingCredits;      // the black screen
        private VisualElement openingCreditsList;  // the names on it (faded in and out on their own)
        private bool openingShowing;               // the black screen is up (from the OpeningCredits phase until it has faded away)
        private float openingStartTime;            // a Time.unscaledTime value: when the names started fading in
        private bool openingAsked;                 // FinishOpeningCredits() was asked for
        private float openingBlackFadeStartTime;   // a Time.unscaledTime value: when the black started fading away

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the screen from MainMenu.uxml,
        // and GameFlow has registered itself as GameFlow.Current (in its OnEnable) and loaded the Profile (Awake).
        private void Start()
        {
            if (GameFlow.Current == null || profile == null)
            {
                Debug.LogError("MainMenu: the scene needs a GameFlow, and the Profile asset must be assigned.");
                enabled = false;
                return;
            }

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            UiClickSound.Watch(root);   // every button on this screen clicks (UiClickSound.cs)
            screen = root.Q<VisualElement>(ScreenName);
            page = root.Q<VisualElement>(PageName);
            waterCover = root.Q<VisualElement>(WaterCoverName);
            waterCover.style.opacity = 0f;
            front = root.Q<VisualElement>(FrontName);
            back = root.Q<VisualElement>(BackName);
            confirm = root.Q<VisualElement>(ConfirmName);
            credits = root.Q<VisualElement>(CreditsName);

            // A click can't be polled, so each button gets the method to run when it is clicked.
            root.Q<Button>(ContinueButtonName).clicked += Continue;
            root.Q<Button>(NewJournalButtonName).clicked += AskNewJournal;
            root.Q<Button>(SettingsButtonName).clicked += OpenSettings;
            root.Q<Button>(CreditsButtonName).clicked += OpenCredits;
            root.Q<Button>(QuitButtonName).clicked += Quit;
            root.Q<Button>(SettingsBackButtonName).clicked += BackToFront;
            root.Q<Button>(CreditsBackButtonName).clicked += BackToFront;
            root.Q<Button>(ConfirmNewButtonName).clicked += ConfirmNewJournal;
            root.Q<Button>(CancelNewButtonName).clicked += BackToFront;

            sea = GetComponent<SeaBackdrop>();
            if (sea == null)
            {
                Debug.LogError("MainMenu: no SeaBackdrop next to it on the MainMenu prefab, so no sea shows behind the menu.", this);
            }

            ShowNotes(root);
            ShowSide(front);

            // The opening credits: the names from the credits page, copied onto the black screen. Hidden until
            // Update sees the OpeningCredits phase.
            openingCredits = root.Q<VisualElement>(OpeningCreditsName);
            openingCreditsList = root.Q<VisualElement>(OpeningCreditsListName);
            CopyCredits(root.Q<VisualElement>(CreditsListName), openingCreditsList);
            openingCredits.RegisterCallback<PointerDownEvent>(SkipOpeningCredits);
            openingCredits.style.display = DisplayStyle.None;

            // Hidden until Update sees the phase (GameFlow decides it in its Start, which may run after this one).
            screen.style.display = DisplayStyle.None;
        }

        // Real time (unscaledTime), so the motion never depends on whether the world is frozen.
        private void Update()
        {
            UpdateOpeningCredits();   // On its own: it doesn't depend on the menu's state below.

            // Visibility rule: open during MainMenu; when the phase moves on, leave with an animation.
            if (GameFlow.Current.GetPhase() == GamePhase.MainMenu)
            {
                if (hidden || leaving)
                {
                    Reopen();   // After the story, or back from the base (shown and left before).
                }
                else if (!hasShown)
                {
                    ShowSea();   // Game start, straight to the menu: the sea is just there.
                }
                hasShown = true;
                screen.style.display = DisplayStyle.Flex;
            }
            else if (hidden)
            {
                return;
            }
            else if (!hasShown)
            {
                Hide();   // The scene started without the main menu.
                return;
            }
            else if (!leaving)
            {
                leaving = true;
                arriving = false;
                leaveStartTime = Time.unscaledTime;
                screen.style.opacity = 1f;   // The page leaves by floating off the screen, not by fading.
                // The sea is far from the base: the view jumps there behind the water cover.
                dipping = sea != null && sea.IsShowing();
                viewJumped = false;
                dipStartTime = Time.unscaledTime;
            }

            SwayPage();
            UpdateWash();
            UpdateArriving();
            UpdateLeaving();
        }

        // ---------------------------------------------------------------- The sea behind

        // The sea at the deepest depth reached (just below the surface in a new journal). If it is already showing
        // (the story was on), a quick camera move there; else the view jumps there.
        private void ShowSea()
        {
            if (sea == null)
            {
                return;
            }
            float y = sea.GetYForDepth(profile.DeepestDepth);
            if (sea.IsShowing())
            {
                sea.GlideTo(y);
            }
            else
            {
                sea.Show(y);
            }
        }

        // ---------------------------------------------------------------- What the page shows

        // The player's notes at the bottom of the page. A new journal (nothing found yet) has none.
        private void ShowNotes(VisualElement root)
        {
            Label deepestLabel = root.Q<Label>(DeepestLabelName);
            Label bankedLabel = root.Q<Label>(BankedLabelName);
            bool hasNotes = profile.DeepestDepth > 0f || profile.BankedSalvage > 0;
            deepestLabel.style.display = hasNotes ? DisplayStyle.Flex : DisplayStyle.None;
            bankedLabel.style.display = hasNotes ? DisplayStyle.Flex : DisplayStyle.None;

            deepestLabel.text = "deepest yet: " + Mathf.RoundToInt(profile.DeepestDepth) + " m";
            bankedLabel.text = "banked: " + profile.BankedSalvage.ToString("N0", CultureInfo.InvariantCulture);
        }

        // Shows one side of the page (front, back, credits or confirm) at once and hides the others.
        // A new side? Add it here, or it shows on top of the others.
        private void ShowSide(VisualElement side)
        {
            shownSide = side;
            front.style.display = side == front ? DisplayStyle.Flex : DisplayStyle.None;
            back.style.display = side == back ? DisplayStyle.Flex : DisplayStyle.None;
            credits.style.display = side == credits ? DisplayStyle.Flex : DisplayStyle.None;
            confirm.style.display = side == confirm ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ---------------------------------------------------------------- Buttons

        // Whether a click should be ignored: the page is changing, or the menu is still sinking in or already leaving.
        private bool IsBusy()
        {
            return washing || arriving || leaving;
        }

        private void Continue()
        {
            if (IsBusy())
            {
                return;
            }
            GameFlow.Current.ContinueFromMainMenu();   // Update sees the new phase and plays the leaving animation.
        }

        private void AskNewJournal()
        {
            if (IsBusy())
            {
                return;
            }
            StartWash(confirm);
        }

        private void ConfirmNewJournal()
        {
            if (IsBusy())
            {
                return;
            }
            GameFlow.Current.StartNewJournal();   // Deletes the save and reloads the scene.
        }

        private void OpenSettings()
        {
            if (IsBusy())
            {
                return;
            }
            StartWash(back);
        }

        private void OpenCredits()
        {
            if (IsBusy())
            {
                return;
            }
            StartWash(credits);
        }

        private void BackToFront()
        {
            if (IsBusy())
            {
                return;
            }
            StartWash(front);
        }

        private void Quit()
        {
            if (IsBusy())
            {
                return;
            }
            GameFlow.Current.QuitGame();
        }

        // ---------------------------------------------------------------- Motion

        // The page drifts and rocks slowly, like paper sinking through still water. While leaving it also rises.
        private void SwayPage()
        {
            float t = Time.unscaledTime * Mathf.PI * 2f / swaySeconds;
            float x = Mathf.Sin(t * 0.7f) * swayWidth;
            float y = Mathf.Sin(t) * swayHeight;
            float angle = PageTilt + Mathf.Sin(t * 0.8f + 1f) * swayDegrees;

            if (leaving)
            {
                y -= GetLeaveAmount() * GetLeaveRise();   // Slow at first, then faster, until it's off the screen.
            }
            else if (arriving)
            {
                float stillToGo = 1f - GetArriveProgress();
                y -= stillToGo * stillToGo * leaveRise;   // Fast at first, then settles into place.
            }

            page.style.translate = new Translate(x, y);
            page.style.rotate = new Rotate(angle);
        }

        // ---------------------------------------------------------------- Changing what the page says

        // Changes what the page says (to settings, to the credits, to the new-journal check, and back), like ink in water:
        // the old text runs down and washes out, then the new text soaks in. The page itself doesn't move.
        private void StartWash(VisualElement side)
        {
            washing = true;
            washFrom = shownSide;
            washTo = side;
            washSwapped = false;
            washStartTime = Time.unscaledTime;
        }

        private void UpdateWash()
        {
            if (!washing)
            {
                return;
            }

            float progress = Mathf.Clamp01((Time.unscaledTime - washStartTime) / washSeconds);

            if (progress < 0.5f)
            {
                // First half: the old text fades and runs a little downward.
                float washedOut = Mathf.SmoothStep(0f, 1f, progress * 2f);
                washFrom.style.opacity = 1f - washedOut;
                washFrom.style.translate = new Translate(0f, washedOut * inkRunDistance);
                return;
            }

            if (!washSwapped)
            {
                washSwapped = true;
                washFrom.style.opacity = 1f;
                washFrom.style.translate = new Translate(0f, 0f);
                ShowSide(washTo);
            }

            // Second half: the new text soaks in, settling the last few pixels into place.
            float soakedIn = Mathf.SmoothStep(0f, 1f, progress * 2f - 1f);
            washTo.style.opacity = soakedIn;
            washTo.style.translate = new Translate(0f, (1f - soakedIn) * -inkRunDistance * 0.5f);

            if (progress >= 1f)
            {
                washing = false;
                washTo.style.opacity = 1f;
                washTo.style.translate = new Translate(0f, 0f);
            }
        }

        // ---------------------------------------------------------------- Opening credits (black screen)

        // Copies the credits page's list (each person's line and its labels, with their USS classes) into the black screen's list,
        // so the names are written only once, in MainMenu.uxml. MainMenu.uss restyles the copy for the black screen.
        private void CopyCredits(VisualElement from, VisualElement to)
        {
            foreach (VisualElement child in from.Children())
            {
                VisualElement copy;
                Label label = child as Label;
                if (label != null)
                {
                    copy = new Label(label.text);
                }
                else
                {
                    copy = new VisualElement();
                }
                foreach (string className in child.GetClasses())
                {
                    copy.AddToClassList(className);
                }
                to.Add(copy);
                CopyCredits(child, copy);   // a line's labels
            }
        }

        // During OpeningCredits: the names fade in, stay, fade out, then GameFlow is asked to move on.
        // After it (the phase moved on): the black fades away over the story page or the menu, then hides for good.
        private void UpdateOpeningCredits()
        {
            bool isCreditsPhase = GameFlow.Current.GetPhase() == GamePhase.OpeningCredits;
            if (!openingShowing)
            {
                if (!isCreditsPhase)
                {
                    return;   // Not this game start, or already done.
                }
                openingShowing = true;
                openingAsked = false;
                openingStartTime = Time.unscaledTime;
                openingBlackFadeStartTime = -1f;
                openingCredits.style.opacity = 1f;
                openingCreditsList.style.opacity = 0f;
                openingCreditsList.style.display = DisplayStyle.Flex;
                openingCredits.pickingMode = PickingMode.Position;
                openingCredits.style.display = DisplayStyle.Flex;
            }

            if (isCreditsPhase)
            {
                float elapsed = Time.unscaledTime - openingStartTime;
                openingCreditsList.style.opacity = GetCreditsNamesOpacity(elapsed);
                if (!openingAsked && elapsed >= creditsFadeSeconds * 2f + creditsHoldSeconds)
                {
                    openingAsked = true;
                    GameFlow.Current.FinishOpeningCredits();   // Next frame the phase has moved on.
                }
                return;
            }

            if (openingBlackFadeStartTime < 0f)
            {
                // The names are gone; the fading black lets clicks through to the page below it.
                openingBlackFadeStartTime = Time.unscaledTime;
                openingCreditsList.style.display = DisplayStyle.None;
                openingCredits.pickingMode = PickingMode.Ignore;
            }
            float cleared = Mathf.Clamp01((Time.unscaledTime - openingBlackFadeStartTime) / creditsBlackFadeSeconds);
            openingCredits.style.opacity = 1f - cleared;
            if (cleared >= 1f)
            {
                openingShowing = false;
                openingCredits.style.display = DisplayStyle.None;
            }
        }

        // How visible the names are this many seconds after they started: fading in, fully shown, fading out.
        private float GetCreditsNamesOpacity(float elapsed)
        {
            if (elapsed < creditsFadeSeconds)
            {
                return elapsed / creditsFadeSeconds;
            }
            if (elapsed < creditsFadeSeconds + creditsHoldSeconds)
            {
                return 1f;
            }
            return Mathf.Clamp01(1f - (elapsed - creditsFadeSeconds - creditsHoldSeconds) / creditsFadeSeconds);
        }

        // A click anywhere on the black screen: the names start fading out now, from how visible they are (no jump).
        // Ignored once they are already fading out.
        private void SkipOpeningCredits(PointerDownEvent click)
        {
            if (GameFlow.Current.GetPhase() != GamePhase.OpeningCredits)
            {
                return;
            }
            float elapsed = Time.unscaledTime - openingStartTime;
            if (elapsed >= creditsFadeSeconds + creditsHoldSeconds)
            {
                return;
            }
            float opacity = GetCreditsNamesOpacity(elapsed);
            float skippedTo = creditsFadeSeconds + creditsHoldSeconds + (1f - opacity) * creditsFadeSeconds;
            openingStartTime = Time.unscaledTime - skippedTo;
        }

        // ---------------------------------------------------------------- Leaving

        // How far the page has floated away, 0 to 1: slow at first, then faster (the time's share squared), over
        // Leave Seconds. 1 = it has left the screen. Through the water cover it starts once the water has covered the
        // screen (after Cover Seconds); until then it is 0.
        // The water clears at this same pace (UpdateLeaving), so the page and the view behind it move together.
        private float GetLeaveAmount()
        {
            float floatStartTime = dipping ? leaveStartTime + coverSeconds : leaveStartTime;
            float progress = Mathf.Clamp01((Time.unscaledTime - floatStartTime) / leaveSeconds);
            return progress * progress;
        }

        // How far up the page floats while leaving, in pixels: from its place to just above the top of the screen
        // (its bottom edge, plus room for its tilt and sway). So it leaves the screen by floating, without fading.
        private float GetLeaveRise()
        {
            return page.layout.yMax + LeaveClearance;
        }

        // The page floats up off the screen (SwayPage), at the pace of GetLeaveAmount; then the menu hides for good.
        // Through the water cover (the sea was showing): first the water covers the screen (Cover Seconds) while the
        // page waits, and the view jumps to the base behind it. Then the page floats up and the water clears at
        // the same pace, both over Leave Seconds.
        private void UpdateLeaving()
        {
            if (!leaving)
            {
                return;
            }

            if (dipping && !viewJumped)
            {
                float covered = Mathf.Clamp01((Time.unscaledTime - leaveStartTime) / coverSeconds);
                waterCover.style.opacity = covered;
                if (covered >= 1f)
                {
                    viewJumped = true;
                    sea.Hide();
                }
                return;
            }

            float amount = GetLeaveAmount();
            if (dipping)
            {
                waterCover.style.opacity = 1f - amount;
            }

            if (amount >= 1f)
            {
                dipping = false;
                Hide();
            }
        }

        // Hidden until the phase is MainMenu again (only BACK on the base does that; at game start it opens once).
        private void Hide()
        {
            hidden = true;
            screen.style.display = DisplayStyle.None;
        }

        // ---------------------------------------------------------------- Coming in (after the story, BACK on the base)

        // The phase is MainMenu again (or for the first time, after the story): the page sinks back in from above
        // (UpdateArriving), on its front side, with the player's notes as they are now (salvage may have been spent
        // on upgrades since), and the sea moves to the deepest depth reached.
        private void Reopen()
        {
            hidden = false;
            leaving = false;
            washing = false;
            arriving = true;
            screen.style.opacity = 0f;
            ShowNotes(GetComponent<UIDocument>().rootVisualElement);
            ShowSide(front);

            // After the story the sea is already showing: a quick camera move to the menu's depth. From the base the
            // view has to jump: through the water cover, and the page only starts sinking in once the sea shows.
            dipping = sea != null && !sea.IsShowing();
            viewJumped = false;
            dipStartTime = Time.unscaledTime;
            arriveStartTime = Time.unscaledTime + (dipping ? coverSeconds : 0f);
            waterCover.style.opacity = dipping ? 1f : 0f;
            if (!dipping)
            {
                ShowSea();
            }
        }

        // 0 when the page starts sinking back in, 1 when it's in place.
        private float GetArriveProgress()
        {
            return Mathf.Clamp01((Time.unscaledTime - arriveStartTime) / leaveSeconds);
        }

        // The whole menu fades in while the page comes down into place (SwayPage).
        // Through the water cover (from the base): the water darkens over the base, the view jumps to the sea behind
        // it, then the water clears while the page comes down.
        private void UpdateArriving()
        {
            if (!arriving)
            {
                return;
            }

            if (dipping)
            {
                float elapsed = Time.unscaledTime - dipStartTime;
                screen.style.opacity = Mathf.Clamp01(elapsed / coverSeconds);
                if (elapsed >= coverSeconds && !viewJumped)
                {
                    viewJumped = true;
                    ShowSea();
                }
                float clearing = Mathf.Clamp01((elapsed - coverSeconds) / leaveSeconds);
                waterCover.style.opacity = 1f - clearing;
                if (clearing >= 1f)
                {
                    dipping = false;
                    arriving = false;
                }
                return;
            }

            float progress = GetArriveProgress();
            screen.style.opacity = progress;
            if (progress >= 1f)
            {
                arriving = false;
            }
        }
    }
}
