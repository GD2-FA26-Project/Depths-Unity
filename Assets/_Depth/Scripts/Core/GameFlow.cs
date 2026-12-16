using System.Collections.Generic;
using Depths.Combat;
using Depths.Enemies;
using Depths.Player;
using Depths.Progression;
using Depths.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Depths.Core
{
    /// <summary>
    /// Where the game is right now. Only GameFlow changes it; anyone may read it with GameFlow.Current.GetPhase().
    /// Adding a phase? See "Add a game phase" in ARCHITECTURE.md: every screen's visibility rule must be checked.
    /// (Pausing is not a phase: the game stays in Diving while paused. See GameFlow.IsPaused().)
    /// </summary>
    public enum GamePhase
    {
        OpeningCredits,   // the opening credits: the team's names on a black screen (MainMenu), before the story intro
                          // or the main menu. Only once per game start (Show Opening Credits). MainMenu asks
                          // FinishOpeningCredits() when the names have faded out (or a click skipped them).
        StoryIntro,       // the story intro (a journal page, StoryScreen) before the main menu; the sub waits at the
                          // base. Only in a new journal (the Profile hasn't seen it yet): the first game start, or
                          // after "Start a new journal". FinishStory() goes on to the main menu.
        MainMenu,         // the main menu (the sinking journal page) covers the screen; the sub waits at the base.
                          // Only once per game start (Show Main Menu At Game Start), and again after a new journal;
                          // a dive's return to the base doesn't show it again.
        AtBase,           // at the surface: the base menus are open, the sub waits (the player can't steer it)
        Launching,        // the sub drives itself from the base into the sea
        Diving,           // the player steers the sub (the only phase that can be paused)
        DiveEnding,       // the dive just ended (exit reached, or the sub destroyed): a short pause to see what happened.
                          // After the boss is beaten: a longer pause (Ending Delay), then a fade to black and Ending.
        Results,          // the results popup is open, waiting for its RETURN TO BASE button; the world is frozen
        ReturningToBase,  // the screen fades to black, then the scene reloads (back to the base); the world is frozen
        Ending,           // the game is beaten (the boss's core extracted): the story's ending (a journal page,
                          // StoryScreen). FinishStory() fades to black and reloads the scene into the main menu.
    }

    /// <summary>
    /// Which page the paused game shows. Only GameFlow changes it; anyone may read it with
    /// GameFlow.Current.GetPausePage(). Each page's screen shows itself while this is its page.
    /// Adding a page? Add its value here, a screen that shows itself while it's this page, and a way to open it
    /// (a button that asks GameFlow.OpenPausePage(), or a key in GameFlow.UpdatePauseKeys()).
    /// </summary>
    public enum PausePage
    {
        None,      // not paused: the dive runs
        Menu,      // the pause menu (PauseMenu): RESUME, TUTORIAL, MAP, END DIVE. Escape opens it.
        Tutorial,  // the list of small animated tutorials (PauseMenu). TUTORIAL in the pause menu opens it.
        Map,       // the map, revealed where the sub has been (MapScreen). M opens it.
        TutorialCard, // one or more tutorial cards with GOT IT (PauseMenu). The TutorialGuide asks for it
                      // (ShowTutorialCards). The one page that can also show at the base (after buying an upgrade).
    }

    /// <summary>
    /// Why the dive ended. GameFlow decides it when the dive ends; anyone may read it with
    /// GameFlow.Current.GetDiveEndReason().
    /// CHANGE CHECKLIST (see ARCHITECTURE.md, "Add a way for a dive to end"): a new reason also needs
    /// its check in GameFlow.UpdateDiving() (or a request method, like EndDiveEarly()) and its title
    /// in ResultsScreen.ShowWhyItEnded().
    /// </summary>
    public enum DiveEndReason
    {
        None,           // the dive hasn't ended yet
        ReachedExit,    // the sub came back to the level's entrance (a DiveExit)
        HullDestroyed,  // the hull broke
        OutOfOxygen,    // the air ran out
        EndedEarly,     // the player chose END DIVE in the pause menu
        BeatBoss,       // the boss's core was extracted: the game is beaten. No results: the story's ending follows.
    }

    /// <summary>
    /// GAME FLOW: the one place that decides WHAT HAPPENS WHEN. Start reading here.
    ///
    /// Owns:
    ///   - the phase ((OpeningCredits →) (StoryIntro →) (MainMenu →) AtBase → Launching → Diving → DiveEnding → Results → ReturningToBase → scene reload
    ///     → AtBase) and every move between phases. Beating the boss: Diving → DiveEnding → (fade) Ending → (fade)
    ///     scene reload → MainMenu
    ///   - the popups that open by themselves, once per game start (each has a tick box, to switch it off while
    ///     developing): the main menu before the base, the story intro before it in a new journal, and the
    ///     opening credits before both
    ///   - who controls the sub: GameFlow at the base, during the launch, while paused and after the dive;
    ///     the player during the dive, except while something holds the sub (HoldSub / ReleaseSub, e.g. a boss intro)
    ///   - when the run starts (full hull and air)
    ///   - the tutorial (see ARCHITECTURE.md, "The tutorial level"): whether a dive launches into the tutorial rooms
    ///     or (once beaten) fades straight to Zone 1's entrance, and beating it: reaching Zone 1's entrance room
    ///     saves it, refills the hull and air, and starts the exit rule over
    ///   - what ends a dive and why (back at an exit, hull broken, air gone, END DIVE in the pause menu, the boss's
    ///     core extracted)
    ///   - pausing (Escape, only during the dive) and freezing the world (Time.timeScale): the world is frozen
    ///     while paused and behind the results popup. Nothing else sets Time.timeScale.
    ///   - which page the pause shows (PausePage: the menu, the tutorial, the map, tutorial cards) and going back
    ///     between them, and which tutorial cards are asked for (ShowTutorialCards; the TutorialGuide asks):
    ///     M opens the map; closing a page (Escape, M on the map, a CLOSE button) goes back to the page the pause
    ///     started on, and closing that one resumes the dive.
    ///   - WHEN progress is saved: the Profile is loaded every time a scene starts (Awake), the loadout is saved
    ///     when a dive starts, the tutorial when it's beaten, once-ever tutorial cards when they're shown, and the
    ///     dive's salvage is banked and saved when the results open (or when the screen fades out to the ending)
    ///   - the screen fade (in when the scene starts, out when returning to the base, out and in again on the
    ///     launch to Zone 1 and into the ending, out when the ending is closed) and the scene reload
    ///   - starting a new journal (deleting the save) and quitting the game
    /// Never does: menus or popups (BaseScreen, ResultsScreen, PauseMenu), how the sub moves, fights or dies
    /// (Submarine), HUD values (Hud), how the save file is read or written (Profile).
    ///
    /// How the others relate to it (knowledge only points one way: screens → GameFlow → Submarine, DiveExit):
    ///   - MainMenu (opening credits): the black credits screen shows during OpeningCredits. When the names have
    ///                    faded out it asks for FinishOpeningCredits().
    ///   - StoryScreen:   shown during StoryIntro (then the page floats away) and Ending. Its TURN THE PAGE and
    ///                    CLOSE THE JOURNAL buttons ask for FinishStory().
    ///   - MainMenu:      shown during MainMenu (then plays its leaving animation). "Continue the dive" asks for
    ///                    ContinueFromMainMenu(), "Tear them out" for StartNewJournal(), Quit for QuitGame().
    ///   - BaseScreen:    shown only while AtBase (hidden behind the main menu, its starting view's camera already on: the scenery at game start).
    ///                    Its START DIVING button asks for StartDive(), its upgrade page's BUY for BuyUpgrade(),
    ///                    its shore view's BACK for ReturnToMainMenu().
    ///   - Hud:           hidden during OpeningCredits, StoryIntro, MainMenu, AtBase and Ending (shown while paused).
    ///   - ResultsScreen: shown during Results and ReturningToBase. Its RETURN TO BASE button asks for ReturnToBase().
    ///   - PauseMenu:     its pages show while GetPausePage() is Menu, Tutorial or TutorialCard. RESUME asks for
    ///                    Resume(), TUTORIAL and MAP for OpenPausePage(), END DIVE for EndDiveEarly(), the tutorial
    ///                    page's X and the last card's GOT IT for ClosePausePage(). It reads the cards to show with
    ///                    GetTutorialCards().
    ///   - TutorialGuide: watches the tutorial dive and asks for cards with ShowTutorialCards(). Reads
    ///                    GetPhase(), IsPaused() and IsTutorialDone().
    ///   - MapScreen:     shown while GetPausePage() is Map. Its CLOSE button asks for ClosePausePage().
    ///   - BossCamera:    the boss room's entrance trigger. Asks for HoldSub() during the boss intro and
    ///                    ReleaseSub() when the fight begins.
    ///   - Submarine:    doesn't know GameFlow exists. GameFlow controls it with SetPlayerControl /
    ///                    SetAutoSteering / SetAutoPath / PlaceAt / StartRun / RefillHullAndAir and checks
    ///                    IsDestroyed() every frame.
    ///   - DiveExit:      doesn't know GameFlow exists. GameFlow asks it whether the sub is at an exit.
    ///   - BossEnemy:     doesn't know GameFlow exists. GameFlow asks whether a boss's core was extracted
    ///                    (BossEnemy.AnyCoreExtracted).
    ///   - DiveDirector:  doesn't know GameFlow exists. GameFlow asks it where the launch goes (GetSeaDoor,
    ///                    GetEntranceDoor), whether there is a tutorial (HasTutorial) and which room the sub is in.
    ///
    /// To change...
    ///   - the launch (landing drop, bend, speed), the pause before the results, the fade time:  the Inspector fields
    ///   - the launch path:               BuildLaunchPath().   The launch to Zone 1 (fade):  UpdateLaunchToZone().
    ///   - what beating the tutorial does: BeatTutorial().
    ///   - what happens when a phase begins:                                               the "Phase changes" section
    ///   - what ends a dive:  UpdateDiving(). A new reason: see "Add a way for a dive to end" in ARCHITECTURE.md.
    ///   - when the game can be paused:   OpenPausePage().   When the world is frozen:   FreezeWorldWhenNeeded().
    ///   - what Escape and M do:          UpdatePauseKeys(). Which keys they are: the Menu map in DepthsControls.inputactions.
    ///   - where closing a page goes:     ClosePausePage().
    ///   - the popups that open by themselves:  the opening credits, the story intro and the main menu in Start()
    ///                                    and EnterFirstPage(). Their tick boxes:
    ///                                    the "Popups that open by themselves" header. The story's text and the credits'
    ///                                    names: MainMenu.uxml.
    ///   - when progress is saved:        the "Saved progress" section. What is saved: the Profile.
    ///
    /// Setup: exactly ONE per scene that has a sub (there is a GameFlow prefab). A GameObject with a UIDocument
    /// (Source Asset = Fade.uxml, Panel Settings assigned, Sort Order higher than the other screens so the fade
    /// covers them) and this component, with the InputReader, RunState and Profile assets assigned. In a test scene without a base,
    /// tick Skip Base. The scene also needs a DiveExit where the sub dives in, or a dive can only end by losing the sub,
    /// and a DiveDirector: the launch goes in through its sea door (DiveDirector.GetSeaDoor).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameFlow : MonoBehaviour
    {
        [Header("Testing")]
        [Tooltip("Start diving right away, without the base. Tick it in test scenes that have no base.")]
        [SerializeField] private bool skipBase;

        [Header("Popups that open by themselves (once per game start; untick them while developing)")]
        [Tooltip("Show the main menu (the sinking journal page) when the game starts, before the base. " +
                 "Not shown with Skip Base.")]
        [SerializeField] private bool showMainMenuAtGameStart = true;

        [Tooltip("Show the story intro (a journal page) before the main menu in a new journal: once per save, until " +
                 "it is read. Only with Show Main Menu At Game Start.")]
        [SerializeField] private bool showStoryIntro = true;

        [Tooltip("Show the opening credits (the team's names on a black screen) when the game starts, before the " +
                 "story intro and the main menu. Once per game start. Only with Show Main Menu At Game Start.")]
        [SerializeField] private bool showOpeningCredits = true;

        [Header("Shared assets (in _Depth/Settings)")]
        [Tooltip("The InputReader asset. GameFlow only reads the menu keys from it " +
                 "(Escape to pause, M for the map); the sub reads its own controls.")]
        [SerializeField] private InputReader input;

        [Tooltip("The RunState asset. GameFlow reads the dive's salvage from it, to bank it.")]
        [SerializeField] private RunState run;

        [Tooltip("The Profile asset: the saved progress (banked salvage, loadout). GameFlow loads it and decides when to save it.")]
        [SerializeField] private Profile profile;

        [Tooltip("The UpgradeTree asset (in _Depth/Data/Upgrades): every upgrade. When a dive starts, GameFlow hands " +
                 "the changes of the owned ones to the sub. Empty = dives start without upgrades (fine in a test scene).")]
        [SerializeField] private UpgradeTree upgradeTree;

        [Header("Launch (from the base into the zone)")]
        [Tooltip("How far below the sea door the sub stops, in units; the player takes over there. The sea door " +
                 "(where the sub curves in, heading straight down) comes from the DiveDirector: the top tutorial " +
                 "room's top door. Keep the landing outside the DiveExit's box, and more than 7 units down (the " +
                 "CameraDirector's Up Down Door Leave Distance), so the camera has already blended from the door " +
                 "view to the room view when the dive begins.")]
        [Min(0f)]
        [SerializeField] private float launchLandingDrop = 10f;

        [Tooltip("How round the curve from the base to the entrance is. 0 = a straight line; 1 = sideways first, " +
                 "then a tight turn straight down. Select GameFlow to see the path (cyan) in the Scene view.")]
        [Range(0f, 1f)]
        [SerializeField] private float launchBend = 0.6f;

        [Tooltip("The sub's cruising speed along the launch path, in units per second.")]
        [SerializeField] private float launchSpeed = 5f;

        [Tooltip("Seconds after which the player takes over anyway, if the sub got stuck on the way.")]
        [SerializeField] private float launchMaxSeconds = 10f;

        [Header("End of dive and fade")]
        [Tooltip("Seconds between the dive ending and the results popup opening (time to see what happened).")]
        [SerializeField] private float endDelay = 1f;

        [Tooltip("Seconds between the boss's core being extracted and the screen fading out to the ending (time to " +
                 "watch the boss sink).")]
        [SerializeField] private float endingDelay = 4f;

        [Tooltip("Seconds the screen takes to fade to black when returning to the base, and to fade in when the scene starts.")]
        [Min(0.01f)]
        [SerializeField] private float fadeSeconds = 1f;

        [Header("Tutorial cards")]
        [Tooltip("Real seconds the world takes to slow to a stop when tutorial cards pop up, so the pause doesn't come " +
                 "as a jolt (the cards fade in meanwhile). 0 = stops at once.")]
        [Min(0f)]
        [SerializeField] private float cardSlowDownSeconds = 0.4f;

        // Element name in Fade.uxml. If you rename it there, change it here too.
        private const string FadeName = "fade";

        // Launch: how many points the curve to the entrance is made of. More = smoother.
        private const int LaunchCurvePoints = 32;

        // Launch to Zone 1: the path ends this far above the sea door, so the camera never switches to the sea
        // door's view (it starts 5 units above the door: the CameraDirector's Up Down Door Enter Distance) and the
        // cut to Zone 1 happens from the free-following room view.
        private const float ZoneLaunchStopHeight = 8f;

        /// <summary>
        /// The scene's GameFlow, or null if the scene has none.
        ///
        /// Example:  if (GameFlow.Current.GetPhase() == GamePhase.AtBase) { /* show the base menu */ }
        /// </summary>
        public static GameFlow Current { get; private set; }

        // Two kinds of timers below:
        //   Time.time          = game time. It stops while the world is frozen, so these timers freeze too.
        //   Time.unscaledTime  = real time. It keeps running while frozen: used for the fade, which must
        //                        still play behind the frozen results.
        private GamePhase phase = GamePhase.AtBase;
        private PausePage pausePage = PausePage.None;  // not None only during Diving: the world is frozen and the player has no control
        private PausePage pauseStartPage;              // while paused: the page the pause opened on (closing it resumes the dive)
        private string[] tutorialCards = new string[0]; // the cards last asked for by ShowTutorialCards (titles in the Tutorials asset)
        private float cardsAskedTime;                   // when they were asked for (a Time.unscaledTime value): the slow-down starts
        private DiveEndReason diveEndReason = DiveEndReason.None;
        private Submarine sub;
        private VisualElement fade;
        private float launchGiveUpTime;   // Launching: when the player takes over even if the sub hasn't landed (a Time.time value)
        private bool launchToZone;        // Launching: the tutorial is beaten, so this launch fades to Zone 1's entrance
        private bool launchFadingOut;     // Launching to Zone 1: the screen is going black (since fadeOutStartTime)
        private Vector2 launchPathEnd;    // Launching: the last point of the launch path
        private bool subHasLeftExit;      // Diving: the sub has been outside every exit since the dive began
        private bool subHeld;             // Diving: something in the world holds the sub for a moment (HoldSub), e.g. a boss intro
        private float resultsTime;        // DiveEnding: when the results popup opens (a Time.time value)
        private float fadeInStartTime;    // when this scene started (a Time.unscaledTime value): the screen fades in from black
        private float fadeOutStartTime;   // ReturningToBase, the launch to Zone 1, into or out of the ending: when the screen starts going black (a Time.unscaledTime value)
        private bool endingFadingOut;     // DiveEnding after the boss: the screen is going black, then the ending opens
        private bool closingJournal;      // Ending: the ending was closed; the screen is going black, then the scene reloads

        // Whether the main menu has opened by itself since the game started. Static, so it survives the scene
        // reload after each dive: the main menu opens once per game start, not once per dive.
        private static bool mainMenuShownSinceGameStart;

        // Whether the opening credits have played since the game started. Static, like the one above, so a new
        // journal (which reloads the scene into the story intro) doesn't play them again.
        private static bool openingCreditsShownSinceGameStart;

        // Static fields also survive between Play sessions in the editor (domain reload is off), so Unity calls this
        // each time Play mode starts (and once when a built game starts) to reset them.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetWhenGameStarts()
        {
            mainMenuShownSinceGameStart = false;
            openingCreditsShownSinceGameStart = false;
        }

        // ---------------------------------------------------------------- Unity events

        // Load the saved progress first thing. Every Awake runs before any Start, so the screens can
        // read the Profile in their Start (e.g. the BaseScreen shows the banked salvage).
        private void Awake()
        {
            if (profile == null || run == null)
            {
                Debug.LogError("GameFlow: assign the RunState and Profile assets (in _Depth/Settings) on the GameFlow prefab.");
                return;
            }
            profile.Load();
        }

        private void OnEnable()
        {
            Current = this;
        }

        // Also runs when you exit Play mode, so Current never points to an old GameFlow (domain reload is off).
        private void OnDisable()
        {
            input.DisableMenuInput();
            if (Current == this)
            {
                Current = null;
            }
        }

        // Start runs after every object's Awake and OnEnable, so the sub has registered itself as Submarine.Current
        // and every DiveExit has registered itself too.
        private void Start()
        {
            // Time.timeScale survives scene loads, and the last scene was frozen when it reloaded
            // (behind the results). Start every scene with the world running.
            Time.timeScale = 1f;

            fade = GetComponent<UIDocument>().rootVisualElement.Q<VisualElement>(FadeName);
            fadeInStartTime = Time.unscaledTime;

            // The menu keys (Escape) stay on for the whole scene. The sub's own controls are switched on
            // and off separately, by SetPlayerControl.
            input.EnableMenuInput();

            sub = Submarine.Current;
            if (sub == null)
            {
                Debug.LogError("GameFlow: there is no Submarine in the scene.");
                fade.style.opacity = 0f;
                enabled = false;
                return;
            }

            // Test scenes (Skip Base) may leave the exit out; the real game scene needs one.
            if (!skipBase && !DiveExit.AnyInScene())
            {
                Debug.LogWarning("GameFlow: the scene has no DiveExit, so a dive can only end by losing the sub. " +
                                 "Add one where the sub dives in.");
            }

            if (skipBase)
            {
                sub.StartRun(GetOwnedUpgradeChanges());
                BeginDiving();
            }
            else if (showMainMenuAtGameStart && !mainMenuShownSinceGameStart)
            {
                if (showOpeningCredits && !openingCreditsShownSinceGameStart)
                {
                    EnterOpeningCredits();   // Then FinishOpeningCredits() goes on to EnterFirstPage().
                }
                else
                {
                    EnterFirstPage();
                }
            }
            else
            {
                EnterBase();
            }
        }

        private void Update()
        {
            UpdatePauseKeys();

            // While paused nothing in the world can change, so the phase waits too.
            if (!IsPaused())
            {
                UpdateCurrentPhase();
            }

            FreezeWorldWhenNeeded();
            ShowFade();
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Where the game is right now. Screens use it to decide whether to show themselves.
        ///
        /// Example:  if (GameFlow.Current.GetPhase() == GamePhase.AtBase) { /* hide the HUD */ }
        /// </summary>
        /// <returns>One of the GamePhase values, e.g. MainMenu, AtBase or Diving.</returns>
        public GamePhase GetPhase()
        {
            return phase;
        }

        /// <summary>
        /// Whether the game is paused, whichever page is showing. While paused, the phase stays Diving (or AtBase,
        /// while tutorial cards show over the base after a purchase).
        ///
        /// Example:  if (GameFlow.Current.IsPaused()) { /* don't react to clicks in the world */ }
        /// </summary>
        /// <returns>true while paused (only possible during the dive); false otherwise.</returns>
        public bool IsPaused()
        {
            return pausePage != PausePage.None;
        }

        /// <summary>
        /// Which page the paused game shows. Each pause screen uses it to decide whether to show itself.
        ///
        /// Example:  if (GameFlow.Current.GetPausePage() == PausePage.Map) { /* show the map */ }
        /// </summary>
        /// <returns>Menu, Tutorial or Map while paused; None while not paused.</returns>
        public PausePage GetPausePage()
        {
            return pausePage;
        }

        /// <summary>
        /// Why the dive ended. The results screen uses it for its title.
        ///
        /// Example:  if (GameFlow.Current.GetDiveEndReason() == DiveEndReason.ReachedExit) { /* "DIVE COMPLETE" */ }
        /// </summary>
        /// <returns>ReachedExit, HullDestroyed or OutOfOxygen once the dive has ended; None before that.</returns>
        public DiveEndReason GetDiveEndReason()
        {
            return diveEndReason;
        }

        /// <summary>
        /// Whether the player has beaten the tutorial (reached Zone 1's entrance through it, on this dive or before).
        /// The map uses it to show the tutorial rooms in full.
        ///
        /// Example:  if (GameFlow.Current.IsTutorialDone()) { /* reveal the tutorial rooms */ }
        /// </summary>
        /// <returns>true once beaten (saved in the Profile); false before that, or without a Profile.</returns>
        public bool IsTutorialDone()
        {
            return profile != null && profile.TutorialDone;
        }

        /// <summary>
        /// Asks to leave the main menu and open the base. The MainMenu calls it for "Continue the dive"; it sees the new phase and plays its
        /// leaving animation. Ignored unless the main menu is open.
        ///
        /// Example:  GameFlow.Current.ContinueFromMainMenu();
        /// </summary>
        public void ContinueFromMainMenu()
        {
            if (phase != GamePhase.MainMenu)
            {
                return;
            }
            EnterBase();
        }

        /// <summary>
        /// Asks to end the opening credits and move on to the story intro (in a new journal) or the main menu.
        /// The MainMenu calls it once the names have faded out. Ignored unless the opening credits are showing.
        ///
        /// Example:  GameFlow.Current.FinishOpeningCredits();
        /// </summary>
        public void FinishOpeningCredits()
        {
            if (phase != GamePhase.OpeningCredits)
            {
                return;
            }
            EnterFirstPage();
        }

        /// <summary>
        /// Asks to finish the story page and move on:
        ///   - the story intro: the main menu opens (and the Profile remembers the intro was read, so it shows only
        ///     once per journal). The StoryScreen sees the new phase and lets its page float away.
        ///   - the ending: the screen fades to black and the scene reloads into the main menu.
        /// The StoryScreen calls it for its TURN THE PAGE and CLOSE THE JOURNAL buttons. Ignored unless a story shows.
        ///
        /// Example:  GameFlow.Current.FinishStory();
        /// </summary>
        public void FinishStory()
        {
            if (phase == GamePhase.StoryIntro)
            {
                profile.MarkStoryIntroSeen();
                profile.Save();
                EnterMainMenu();
            }
            else if (phase == GamePhase.Ending && !closingJournal)
            {
                closingJournal = true;
                fadeOutStartTime = Time.unscaledTime;
            }
        }

        /// <summary>
        /// Asks to start over as a new player: the save file is deleted (banked salvage, upgrades, loadout, depth
        /// record, dive count) and the scene reloads as for a new player: the story intro, then the main menu.
        /// The MainMenu calls it after its "Tear out every page?" check. Ignored unless the main menu is open.
        ///
        /// Example:  GameFlow.Current.StartNewJournal();
        /// </summary>
        public void StartNewJournal()
        {
            if (phase != GamePhase.MainMenu)
            {
                return;
            }
            profile.DeleteSaveFile();
            mainMenuShownSinceGameStart = false;   // so the reloaded scene opens on the story intro and the main menu
            ReloadScene();
        }

        /// <summary>
        /// Asks to close the game. In the editor it stops Play mode instead. The MainMenu calls it for Quit.
        /// Ignored unless the main menu is open (progress is already saved at that point).
        ///
        /// Example:  GameFlow.Current.QuitGame();
        /// </summary>
        public void QuitGame()
        {
            if (phase != GamePhase.MainMenu)
            {
                return;
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// Asks to go back from the base to the main menu: the journal page sinks back in over the shore view, and
        /// the base menus hide behind it. CONTINUE then opens the base again.
        /// The BaseScreen calls it for the BACK button on its shore view. Ignored unless the game is at the base and
        /// not paused (tutorial cards can pause over the base).
        ///
        /// Example:  GameFlow.Current.ReturnToMainMenu();
        /// </summary>
        public void ReturnToMainMenu()
        {
            if (phase != GamePhase.AtBase || IsPaused())
            {
                return;
            }
            EnterMainMenu();
        }

        /// <summary>
        /// Asks to leave the base and start a dive: the run starts (full hull and air, with the weapons
        /// picked at the base), then the sub drives itself through the zone's entrance to the landing point
        /// and the player takes over.
        /// The BaseScreen calls it when START DIVING is clicked; the BaseScreen then sees the new phase and closes.
        /// Ignored unless the game is at the base.
        ///
        /// Example:  GameFlow.Current.StartDive();
        /// </summary>
        public void StartDive()
        {
            if (phase != GamePhase.AtBase)
            {
                return;
            }

            phase = GamePhase.Launching;
            launchGiveUpTime = Time.time + launchMaxSeconds;
            sub.StartRun(GetOwnedUpgradeChanges());
            DiveDirector level = DiveDirector.Current;
            if (level == null)
            {
                Debug.LogError("GameFlow: there is no DiveDirector in the scene, so the launch has nowhere to go: " +
                               "the sub only drops straight down.");
            }

            // Tutorial beaten: the launch heads into the sea as always, then fades to Zone 1 (UpdateLaunchToZone).
            launchToZone = level != null && level.HasTutorial() && profile.TutorialDone;
            launchFadingOut = false;
            Vector2[] path = BuildLaunchPath(sub.GetPhysicsPosition(), level, launchToZone);
            launchPathEnd = path[path.Length - 1];
            sub.SetAutoPath(path, launchSpeed);
            SaveLoadout();
        }

        /// <summary>
        /// Asks to buy an upgrade: if the tree's rules allow it (not owned, its required upgrade owned, deep enough,
        /// enough salvage), the salvage is taken, the upgrade is owned, and both are saved at once. What it changes
        /// only applies from the next dive (the sub gets it in StartRun).
        /// The BaseScreen's upgrade page calls it when BUY is clicked, then shows the new state.
        /// Ignored unless the game is at the base.
        ///
        /// Example:  bool bought = GameFlow.Current.BuyUpgrade(upgrade);
        /// </summary>
        /// <param name="upgrade">An upgrade from the UpgradeTree asset.</param>
        /// <returns>true if it was bought; false if something stopped it (UpgradeTree.GetBlockReason says what).</returns>
        public bool BuyUpgrade(Upgrade upgrade)
        {
            if (phase != GamePhase.AtBase || upgradeTree == null || !upgradeTree.CanBuy(upgrade, profile))
            {
                return false;
            }
            SavePurchase(upgrade);
            return true;
        }

        /// <summary>
        /// Asks to pause on tutorial cards: the world slows to a stop (Card Slow Down Seconds) and the PauseMenu shows
        /// the cards one after the other, the last with GOT IT, which goes back to the dive or the base (so does
        /// Escape, skipping the rest).
        /// Works while diving and at the base (over the base's menus; the sub's controls aren't touched there).
        /// The TutorialGuide calls it. Ignored in any other phase, or if the game is paused already.
        ///
        /// Example:  GameFlow.Current.ShowTutorialCards("Shoot", "Stun");
        /// </summary>
        /// <param name="titles">The cards, in order: tutorial titles exactly as in the Tutorials asset.</param>
        /// <returns>true if the cards are showing now; false if they were ignored (ask again later).</returns>
        public bool ShowTutorialCards(params string[] titles)
        {
            bool canShow = phase == GamePhase.Diving || phase == GamePhase.AtBase;
            if (!canShow || IsPaused() || titles.Length == 0)
            {
                return false;
            }

            tutorialCards = titles;
            cardsAskedTime = Time.unscaledTime;
            if (phase == GamePhase.Diving)
            {
                OpenPausePage(PausePage.TutorialCard);
            }
            else
            {
                // At the base: the same pause page, but no sub to take control from (OpenPausePage is dive-only).
                pausePage = PausePage.TutorialCard;
                pauseStartPage = PausePage.TutorialCard;
            }
            return true;
        }

        /// <summary>
        /// Whether the once-ever tutorial cards with this id (a TutorialGuide step, e.g. "dash") were shown before,
        /// on any dive or base visit. Saved in the Profile.
        ///
        /// Example:  if (!GameFlow.Current.HasSeenTutorialStep("dash")) { /* show the Dash card */ }
        /// </summary>
        /// <returns>true if shown before; false if never (or without a Profile).</returns>
        public bool HasSeenTutorialStep(string stepId)
        {
            return profile != null && profile.HasSeenTutorialStep(stepId);
        }

        /// <summary>
        /// Remembers and saves at once that the once-ever tutorial cards with this id have been shown, so they never
        /// show again. The TutorialGuide calls it right after ShowTutorialCards.
        ///
        /// Example:  if (GameFlow.Current.ShowTutorialCards("Dash")) GameFlow.Current.MarkTutorialStepSeen("dash");
        /// </summary>
        public void MarkTutorialStepSeen(string stepId)
        {
            SaveTutorialStepSeen(stepId);
        }

        /// <summary>
        /// Whether this creature's page in the creature log was unlocked before this dive (its core was extracted
        /// in an earlier one). The Hud uses it to show its "new page" tag only the first time.
        ///
        /// Example:  if (!GameFlow.Current.HasCreaturePage("crab")) { /* first crab ever: show the tag */ }
        /// </summary>
        /// <param name="creatureId">The creature's id from the CreatureLog asset.</param>
        /// <returns>true if unlocked before (or without a Profile, so nothing claims to be new).</returns>
        public bool HasCreaturePage(string creatureId)
        {
            return profile == null || profile.HasCreature(creatureId);
        }

        /// <summary>
        /// Remembers and saves at once that the player has looked at this creature's page, so its NEW stamp at the
        /// base goes for good. The BaseScreen calls it when the creature is picked in the creature log.
        ///
        /// Example:  GameFlow.Current.MarkCreaturePageSeen("crab");
        /// </summary>
        /// <param name="creatureId">The creature's id. Nothing is saved if its page wasn't new.</param>
        public void MarkCreaturePageSeen(string creatureId)
        {
            SaveCreaturePageSeen(creatureId);
        }

        /// <summary>
        /// Whether the player owns this upgrade (bought in the skill tree). The TutorialGuide uses it to show an
        /// upgrade's cards after it's bought.
        ///
        /// Example:  if (GameFlow.Current.OwnsUpgrade("dash")) { /* the Dash card may show */ }
        /// </summary>
        /// <param name="upgradeId">An id from the UpgradeTree asset, e.g. "dash".</param>
        /// <returns>true if owned; false if not (or without a Profile).</returns>
        public bool OwnsUpgrade(string upgradeId)
        {
            return profile != null && profile.HasUpgrade(upgradeId);
        }

        /// <summary>
        /// The tutorial cards last asked for by ShowTutorialCards. The PauseMenu shows them while the pause page is
        /// TutorialCard. A new request gives a new array, so a screen can tell new cards from the same ones.
        ///
        /// Example:  string[] cards = GameFlow.Current.GetTutorialCards();
        /// </summary>
        /// <returns>Tutorial titles, in order. Empty before the first request. Read it, don't change it.</returns>
        public string[] GetTutorialCards()
        {
            return tutorialCards;
        }

        /// <summary>
        /// Asks to pause on the pause menu. Same as OpenPausePage(PausePage.Menu); the Escape key calls it.
        ///
        /// Example:  GameFlow.Current.Pause();
        /// </summary>
        public void Pause()
        {
            OpenPausePage(PausePage.Menu);
        }

        /// <summary>
        /// Asks to show a page of the pause (the menu, the tutorial or the map).
        ///   - Not paused yet: pauses on that page. The world freezes (nothing moves, no air is used, every timer
        ///     stops) and the player can't steer, aim or fire. Closing this page resumes the dive.
        ///   - Already paused: switches to that page. Closing it goes back to the page the pause started on.
        /// The pause menu's TUTORIAL and MAP buttons and the M key call it.
        /// Pausing is ignored unless the player is diving (not at the base, during the launch or after the dive).
        ///
        /// Example:  GameFlow.Current.OpenPausePage(PausePage.Map);
        /// </summary>
        /// <param name="page">Menu, Tutorial or Map. None is ignored (use Resume() to unpause).</param>
        public void OpenPausePage(PausePage page)
        {
            // Only during the dive. (Tutorial cards at the base use their own way in: ShowTutorialCards.)
            if (page == PausePage.None || phase != GamePhase.Diving)
            {
                return;
            }

            if (IsPaused())
            {
                pausePage = page;
                return;
            }

            pausePage = page;
            pauseStartPage = page;
            // The freeze stops movement and physics, but every Update still runs: without this the turret
            // would follow the mouse and a click on a menu button would fire the weapon.
            sub.SetPlayerControl(false);
        }

        /// <summary>
        /// Asks to close the page on screen: goes back to the page the pause started on, or, if this is that
        /// page, resumes the dive. So a page opened from the pause menu goes back to the menu, and the map opened
        /// with M goes straight back to the dive. Escape, M (on the map) and the CLOSE buttons call it.
        /// Ignored unless the game is paused.
        ///
        /// Example:  GameFlow.Current.ClosePausePage();
        /// </summary>
        public void ClosePausePage()
        {
            if (!IsPaused())
            {
                return;
            }

            if (pausePage == pauseStartPage)
            {
                Resume();
            }
            else
            {
                pausePage = pauseStartPage;
            }
        }

        /// <summary>
        /// Asks to continue after a pause, from any page: the world runs again and the player has the sub back,
        /// with everything exactly where it was. The pause menu's RESUME button calls it.
        /// Ignored unless the game is paused.
        ///
        /// Example:  GameFlow.Current.Resume();
        /// </summary>
        public void Resume()
        {
            if (!IsPaused())
            {
                return;
            }

            pausePage = PausePage.None;
            // Diving: the player gets the sub back, unless it is held (HoldSub; ReleaseSub gives it back then).
            // At the base (tutorial cards after a purchase) there is nothing to give back.
            if (phase == GamePhase.Diving && !subHeld)
            {
                sub.SetPlayerControl(true);
            }
        }

        /// <summary>
        /// Asks to hold the sub for a moment during the dive, e.g. while a boss plays its intro. The player can't
        /// steer, aim or fire, no air is used, and the sub coasts to a stop. The dive goes on (still Diving):
        /// the game can be paused, and resuming keeps the sub held. ReleaseSub() gives it back.
        /// The boss room's trigger (BossCamera) calls it. Ignored unless diving.
        ///
        /// Example:  GameFlow.Current.HoldSub();
        /// </summary>
        public void HoldSub()
        {
            if (phase != GamePhase.Diving)
            {
                return;
            }

            subHeld = true;
            sub.SetPlayerControl(false);
            sub.SetAutoSteering(Vector2.zero);   // No keys held: the sub coasts to a stop.
        }

        /// <summary>
        /// Gives the sub back to the player after HoldSub(). If the game is paused right now, the player gets it
        /// when the dive resumes. Ignored if the sub isn't held, or the dive has ended meanwhile.
        ///
        /// Example:  GameFlow.Current.ReleaseSub();
        /// </summary>
        public void ReleaseSub()
        {
            if (!subHeld)
            {
                return;
            }

            subHeld = false;
            if (phase == GamePhase.Diving && !IsPaused())
            {
                sub.SetPlayerControl(true);
            }
        }

        /// <summary>
        /// Asks to end the dive now, from the pause menu: the results popup opens at once ("DIVE ENDED"),
        /// the world stays frozen behind it, and the salvage is kept (like every other way a dive ends).
        /// The PauseMenu calls it when END DIVE is clicked. Ignored unless the game is paused.
        ///
        /// Example:  GameFlow.Current.EndDiveEarly();
        /// </summary>
        public void EndDiveEarly()
        {
            if (!IsPaused() || phase != GamePhase.Diving)
            {
                return;
            }

            pausePage = PausePage.None;
            EndDive(DiveEndReason.EndedEarly);
            ShowResults();   // Skip DiveEnding's pause: there is nothing to watch, the player chose this.
        }

        /// <summary>
        /// Asks to go back to the base after a dive: the screen fades to black, then the scene reloads
        /// and starts at the base. The ResultsScreen calls it when RETURN TO BASE is clicked.
        /// Ignored unless the results are showing.
        ///
        /// Example:  GameFlow.Current.ReturnToBase();
        /// </summary>
        public void ReturnToBase()
        {
            if (phase != GamePhase.Results)
            {
                return;
            }

            phase = GamePhase.ReturningToBase;
            fadeOutStartTime = Time.unscaledTime;   // Real time: the world is frozen behind the results.
        }

        // ---------------------------------------------------------------- Each phase, every frame

        // Runs the current phase's every-frame check (not called while paused).
        private void UpdateCurrentPhase()
        {
            if (phase == GamePhase.Launching)
            {
                UpdateLaunching();
            }
            else if (phase == GamePhase.Diving)
            {
                UpdateDiving();
            }
            else if (phase == GamePhase.DiveEnding)
            {
                UpdateDiveEnding();
            }
            else if (phase == GamePhase.ReturningToBase)
            {
                UpdateReturningToBase();
            }
            else if (phase == GamePhase.Ending)
            {
                UpdateEnding();
            }
            // OpeningCredits, StoryIntro, MainMenu, AtBase and Results have nothing to do every frame: they wait for a
            // screen's request (FinishOpeningCredits, FinishStory, ContinueFromMainMenu / StartNewJournal / QuitGame, StartDive, ReturnToBase).
        }

        // The sub glides along the launch path (BuildLaunchPath). Once it has reached the landing, the player
        // takes over. The launch also ends if it takes too long (the sub got stuck), or if the sub is destroyed on the way.
        private void UpdateLaunching()
        {
            if (sub.IsDestroyed())
            {
                EndDiveBecauseSubDestroyed();
                return;
            }

            if (launchToZone)
            {
                UpdateLaunchToZone();
                return;
            }

            if (Time.time >= launchGiveUpTime)
            {
                BeginDiving();   // Stuck on the way: take over anyway.
                return;
            }

            if (!sub.HasFinishedAutoPath())
            {
                return;
            }
            BeginDiving();
        }

        // ---------------------------------------------------------------- Launch path

        // The launch path, as many points close together: a curve from the sub's spot at the base to the sea door
        // (the DiveDirector's GetSeaDoor), then straight down to the landing (launchLandingDrop below it). The curve
        // leaves the base sideways and arrives at the door heading straight down, so the sub passes through the door
        // without touching its walls. Without a DiveDirector, the "door" is the start itself: the sub drops straight down.
        // toZone (the tutorial is beaten): the curve ends ZoneLaunchStopHeight above the sea door instead, with no
        // landing: the screen fades out there and the sub goes on to Zone 1 (UpdateLaunchToZone).
        // How it is drawn: a Bezier curve, which starts at 'start' heading toward handle1 and arrives at the door
        // coming from handle2. launchBend moves both handles toward the corner (door X, start Y).
        private Vector2[] BuildLaunchPath(Vector2 start, DiveDirector level, bool toZone)
        {
            Vector2 launchEntrance = level != null ? level.GetSeaDoor() : start;
            Vector2 launchLanding = launchEntrance + Vector2.down * launchLandingDrop;
            if (toZone)
            {
                launchEntrance += Vector2.up * ZoneLaunchStopHeight;
            }

            Vector2 handle1 = new Vector2(Mathf.Lerp(start.x, launchEntrance.x, launchBend), start.y);
            Vector2 handle2 = new Vector2(launchEntrance.x, Mathf.Lerp(launchEntrance.y, start.y, launchBend));

            List<Vector2> path = new List<Vector2>();
            for (int i = 0; i <= LaunchCurvePoints; i++)
            {
                float t = i / (float)LaunchCurvePoints;
                path.Add(GetBezierPoint(start, handle1, handle2, launchEntrance, t));
            }
            if (!toZone)
            {
                path.Add(launchLanding);
            }
            return path.ToArray();
        }

        // A point on a (cubic) Bezier curve from a to d, bent toward the handles b and c. t = 0 is a, t = 1 is d.
        private static Vector2 GetBezierPoint(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        // Draws the launch path from where the sub is now (cyan), in the Scene view only, while GameFlow is selected.
        // Use it before pressing Play: during a launch the sub has already moved.
        private void OnDrawGizmosSelected()
        {
            Submarine sceneSub = FindAnyObjectByType<Submarine>();
            if (sceneSub == null)
            {
                return;
            }

            // DiveDirector.Current is only set in Play mode, so the editor looks for it.
            Vector2[] path = BuildLaunchPath(sceneSub.transform.position, FindAnyObjectByType<DiveDirector>(), false);
            Gizmos.color = Color.cyan;
            for (int i = 1; i < path.Length; i++)
            {
                Gizmos.DrawLine(path[i - 1], path[i]);
            }
        }

        // What ends a dive: the sub is destroyed (it decides when), the boss's core is extracted, or it comes back
        // to an exit.
        // When the dive begins the sub may still be inside the exit it dove in through, so an exit
        // only counts once the sub has been outside every exit.
        // In the tutorial, reaching Zone 1's entrance room beats it (BeatTutorial), which starts the exit rule over:
        // otherwise the exit at Zone 1's entrance would end the dive right there.
        private void UpdateDiving()
        {
            if (sub.IsDestroyed())
            {
                EndDiveBecauseSubDestroyed();
                return;
            }

            DiveDirector level = DiveDirector.Current;
            if (!profile.TutorialDone && level != null && level.HasTutorial() &&
                level.FindRoomAt(sub.transform.position) == level.GetEntranceRoom())
            {
                BeatTutorial();
            }

            if (BossEnemy.AnyCoreExtracted())
            {
                EndDive(DiveEndReason.BeatBoss);
                return;
            }

            bool atExit = DiveExit.IsInsideAny(sub.transform.position);
            if (!atExit)
            {
                subHasLeftExit = true;
            }
            else if (subHasLeftExit)
            {
                EndDive(DiveEndReason.ReachedExit);
            }
        }

        // The launch once the tutorial is beaten: the sub curves off the base into the sea as always. As it nears the
        // end of its path (above the sea door), the screen fades to black; then the sub is put at Zone 1's landing
        // (launchLandingDrop below the entrance's top door; the camera cuts to it by itself), the screen fades back
        // in, and the player takes over. A launch that gets stuck fades out anyway when launchMaxSeconds is up.
        private void UpdateLaunchToZone()
        {
            if (!launchFadingOut)
            {
                bool nearTheEnd = Vector2.Distance(sub.GetPhysicsPosition(), launchPathEnd) <= launchSpeed * fadeSeconds;
                if (nearTheEnd || sub.HasFinishedAutoPath() || Time.time >= launchGiveUpTime)
                {
                    launchFadingOut = true;
                    fadeOutStartTime = Time.unscaledTime;
                }
                return;
            }
            if (Time.unscaledTime < fadeOutStartTime + fadeSeconds)
            {
                return;   // still going black
            }

            // Black: put the sub in Zone 1, fade back in, hand it over.
            launchFadingOut = false;
            launchToZone = false;
            sub.PlaceAt(DiveDirector.Current.GetEntranceDoor() + Vector2.down * launchLandingDrop);
            fadeInStartTime = Time.unscaledTime;
            BeginDiving();
        }

        // The sub has reached Zone 1's entrance room through the tutorial: saved at once (so losing the sub later in
        // this dive still counts it), full hull and air for Zone 1, and the exit rule starts over: the exit at Zone 1's
        // entrance only counts once the sub has left it, like at the start of any dive.
        private void BeatTutorial()
        {
            SaveTutorialBeaten();
            sub.RefillHullAndAir();
            subHasLeftExit = false;
        }

        // After a short pause, the results popup opens. Results then waits for ReturnToBase().
        // After the boss: the salvage is banked, the screen fades to black, then the ending opens instead.
        private void UpdateDiveEnding()
        {
            if (Time.time < resultsTime)
            {
                return;
            }
            if (diveEndReason != DiveEndReason.BeatBoss)
            {
                ShowResults();
                return;
            }

            if (!endingFadingOut)
            {
                endingFadingOut = true;
                fadeOutStartTime = Time.unscaledTime;
                SaveDiveResults();
            }
            else if (Time.unscaledTime >= fadeOutStartTime + fadeSeconds)
            {
                EnterEnding();
            }
        }

        // Once the screen is fully black, reload the scene: back to the base.
        // Real time, because the world is frozen during this phase.
        private void UpdateReturningToBase()
        {
            if (Time.unscaledTime >= fadeOutStartTime + fadeSeconds)
            {
                ReloadScene();
            }
        }

        // Once the ending is closed and the screen is fully black: reload into the main menu (the story intro was
        // read, so it doesn't show again).
        private void UpdateEnding()
        {
            if (closingJournal && Time.unscaledTime >= fadeOutStartTime + fadeSeconds)
            {
                mainMenuShownSinceGameStart = false;
                ReloadScene();
            }
        }

        // ---------------------------------------------------------------- Phase changes

        // OpeningCredits: the black credits screen covers the screen; the sub waits, like at the base.
        // FinishOpeningCredits() goes on to the story intro or the main menu. Entered at game start, once.
        private void EnterOpeningCredits()
        {
            openingCreditsShownSinceGameStart = true;
            phase = GamePhase.OpeningCredits;
            sub.SetPlayerControl(false);
            sub.SetAutoSteering(Vector2.zero);
        }

        // The first journal page of a game start: the story intro in a new journal (until it is read), else the
        // main menu.
        private void EnterFirstPage()
        {
            if (showStoryIntro && !profile.StoryIntroSeen)
            {
                EnterStoryIntro();
            }
            else
            {
                EnterMainMenu();
            }
        }

        // StoryIntro: the story page covers the screen; the sub waits, like at the base. FinishStory() opens the
        // main menu. Entered at game start in a new journal.
        private void EnterStoryIntro()
        {
            phase = GamePhase.StoryIntro;
            sub.SetPlayerControl(false);
            sub.SetAutoSteering(Vector2.zero);
        }

        // MainMenu: the main menu covers the screen; the sub waits, like at the base. ContinueFromMainMenu() goes on
        // to the base. Entered at game start (or after the story intro), or from the base (ReturnToMainMenu).
        private void EnterMainMenu()
        {
            mainMenuShownSinceGameStart = true;
            phase = GamePhase.MainMenu;
            sub.SetPlayerControl(false);
            sub.SetAutoSteering(Vector2.zero);
        }

        // AtBase: the sub waits at the surface and the player can't steer it (the menus have the mouse).
        private void EnterBase()
        {
            phase = GamePhase.AtBase;
            sub.SetPlayerControl(false);
            sub.SetAutoSteering(Vector2.zero);   // No keys held: the sub stays where it is.
        }

        // Diving: the player takes over. After a launch the sub keeps its speed, so it's one smooth move.
        private void BeginDiving()
        {
            phase = GamePhase.Diving;
            subHasLeftExit = false;
            sub.SetAutoSteering(Vector2.zero);
            sub.SetPlayerControl(true);
        }

        // DiveEnding: the player loses control (no more steering, firing or air use) and the sub coasts to a stop.
        // UpdateDiveEnding opens the results after endDelay seconds (EndDiveEarly opens them at once).
        private void EndDive(DiveEndReason reason)
        {
            phase = GamePhase.DiveEnding;
            diveEndReason = reason;
            resultsTime = Time.time + (reason == DiveEndReason.BeatBoss ? endingDelay : endDelay);
            sub.SetPlayerControl(false);         // Ignored by the sub if it was destroyed.
            sub.SetAutoSteering(Vector2.zero);
        }

        // Ending: the game is beaten. Entered from DiveEnding once the screen is black; it fades back in on the
        // story's ending (StoryScreen). The world keeps running (nothing is left to hurt the sub, and the sea's
        // bubbles need it), the player has no control. FinishStory() closes it.
        private void EnterEnding()
        {
            phase = GamePhase.Ending;
            endingFadingOut = false;
            fadeInStartTime = Time.unscaledTime;
            sub.SetPlayerControl(false);
            sub.SetAutoSteering(Vector2.zero);
        }

        // Results: the results popup opens (the ResultsScreen sees the phase) and the world freezes behind it.
        // Then the game waits for ReturnToBase().
        private void ShowResults()
        {
            phase = GamePhase.Results;
            SaveDiveResults();
        }

        // The sub decides when it is destroyed; it also tells us whether the air or the hull gave out.
        private void EndDiveBecauseSubDestroyed()
        {
            if (sub.RanOutOfOxygen())
            {
                EndDive(DiveEndReason.OutOfOxygen);
            }
            else
            {
                EndDive(DiveEndReason.HullDestroyed);
            }
        }

        // Reloading resets everything (the sub, the enemies, the base). The new scene's GameFlow starts
        // at the base (or diving, with Skip Base) and fades in from black.
        private void ReloadScene()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        // ---------------------------------------------------------------- Saved progress
        // The only moments the Profile is saved. What is in it, and how the file is written: Profile.

        // Called when a dive starts (StartDive): the weapons on the sub become the saved loadout,
        // so the next visit to the base starts with them. Saved now, not at the base, because a dive
        // is the moment the player has settled on a loadout (and quitting mid-dive keeps it).
        private void SaveLoadout()
        {
            // The stun weapons first, then the extraction weapons. (The BaseScreen sorts them back into their
            // slots by their kind, so only the order within a slot matters.)
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                profile.SetLoadoutWeaponId(i, GetWeaponId(sub.GetWeapon(WeaponKind.Stun, i)));
                profile.SetLoadoutWeaponId(Submarine.WeaponsPerSlot + i, GetWeaponId(sub.GetWeapon(WeaponKind.Extraction, i)));
            }
            profile.Save();
        }

        // Called when the tutorial is beaten (BeatTutorial): saved at once, so the next dive goes straight to Zone 1
        // even if this one ends badly.
        private void SaveTutorialBeaten()
        {
            profile.MarkTutorialDone();
            profile.Save();
        }

        // Called when once-ever tutorial cards have been shown (MarkTutorialStepSeen): saved at once, so they don't
        // show again even if the game is quit before the dive ends.
        private void SaveTutorialStepSeen(string stepId)
        {
            if (profile == null)
            {
                return;
            }
            profile.MarkTutorialStepSeen(stepId);
            profile.Save();
        }

        // Called when a creature log page is looked at for the first time (MarkCreaturePageSeen): saved at once, so
        // its NEW stamp at the base doesn't come back after quitting.
        private void SaveCreaturePageSeen(string creatureId)
        {
            if (profile == null || !profile.IsCreatureNew(creatureId))
            {
                return;
            }
            profile.MarkCreatureSeen(creatureId);
            profile.Save();
        }

        // Called when an upgrade is bought (BuyUpgrade, after the rules were checked): saved at once, so quitting
        // the game right after a purchase keeps it, and the salvage can't be spent twice.
        private void SavePurchase(Upgrade upgrade)
        {
            if (!profile.SpendSalvage(upgrade.cost))
            {
                return;
            }
            profile.AddUpgrade(upgrade.id);
            profile.Save();
        }

        // The changes of every upgrade the player owns, for sub.StartRun. Without an UpgradeTree (a test scene
        // that left it empty) the dive starts without upgrades.
        private List<UpgradeChange> GetOwnedUpgradeChanges()
        {
            if (upgradeTree == null)
            {
                Debug.LogWarning("GameFlow: no Upgrade Tree assigned, so this dive starts without upgrades.", this);
                return null;
            }
            return upgradeTree.GetOwnedChanges(profile);
        }

        // What the save file remembers a weapon by: its id, or "" for an empty place.
        private string GetWeaponId(WeaponData weapon)
        {
            if (weapon == null)
            {
                return "";
            }
            return weapon.id;
        }

        // Called when the results open (ShowResults), or when the screen starts fading out to the ending, not when the
        // dive ended: during DiveEnding the world
        // still runs, so a claw reeling in could still add salvage. From here on the world is frozen,
        // so the amount is final. Salvage is kept however the dive ended (team decision, for now).
        // The dive's deepest point counts toward the depth record however the dive ended, too: upgrades that
        // need a depth are unlocked by it. Every creature whose core was extracted gets its creature log page, however
        // the dive ended too (the core was out the moment the tug of war was won).
        private void SaveDiveResults()
        {
            profile.BankSalvage(run.Salvage);
            profile.RecordDepth(run.DeepestDepth);
            foreach (string creatureId in run.ExtractedCreatures)
            {
                profile.UnlockCreature(creatureId);
            }
            profile.Save();
        }

        // ---------------------------------------------------------------- Pause and world freeze

        // Escape: pauses on the menu, or closes the page on screen when already paused.
        // M: opens the map (pausing if needed), or closes it when it's already showing.
        // The request methods ignore a key when it doesn't fit (e.g. at the base or during the results).
        private void UpdatePauseKeys()
        {
            if (input.PausePressedThisFrame())
            {
                if (IsPaused())
                {
                    ClosePausePage();
                }
                else
                {
                    Pause();
                }
            }
            else if (input.MapPressedThisFrame())
            {
                if (pausePage == PausePage.Map)
                {
                    ClosePausePage();
                }
                else
                {
                    OpenPausePage(PausePage.Map);
                }
            }
        }

        // The one place that decides whether the world is frozen (Time.timeScale = 0) or running (1).
        // Frozen while paused, and behind the results popup until the scene reloads (so nothing can hit the
        // sub while the player reads the results).
        // Frozen means: FixedUpdate (all movement and physics) stops, Time.deltaTime is 0 and Time.time stands
        // still, so every timer continues with the same time left. Update still runs (see Pause()).
        // Tutorial cards are the one soft pause: the world slows from 1 to 0 over Card Slow Down Seconds (real time)
        // instead of stopping at once. The player has no control from the start, so the sub just drifts to a stop.
        private void FreezeWorldWhenNeeded()
        {
            bool frozen = IsPaused() || phase == GamePhase.Results || phase == GamePhase.ReturningToBase;
            if (!frozen)
            {
                Time.timeScale = 1f;
            }
            else if (pausePage == PausePage.TutorialCard && cardSlowDownSeconds > 0f)
            {
                float slowedDown = Mathf.Clamp01((Time.unscaledTime - cardsAskedTime) / cardSlowDownSeconds);
                Time.timeScale = 1f - Mathf.SmoothStep(0f, 1f, slowedDown);
            }
            else
            {
                Time.timeScale = 0f;
            }
        }

        // ---------------------------------------------------------------- Fade

        // The black cover over the whole screen: 1 = black, 0 = clear.
        // Fades in when the scene starts; fades out when returning to the base; out and back in on the launch to Zone 1
        // and into the ending; out when the ending is closed.
        // Real time, so it also plays while the world is frozen.
        private void ShowFade()
        {
            float blackness;
            if (phase == GamePhase.ReturningToBase || launchFadingOut || endingFadingOut || closingJournal)
            {
                blackness = Mathf.Clamp01((Time.unscaledTime - fadeOutStartTime) / fadeSeconds);
            }
            else
            {
                blackness = 1f - Mathf.Clamp01((Time.unscaledTime - fadeInStartTime) / fadeSeconds);
            }
            fade.style.opacity = blackness;
        }
    }
}
