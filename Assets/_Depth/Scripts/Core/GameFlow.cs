using Depths.Combat;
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
        AtBase,           // at the surface: the base menus are open, the sub waits (the player can't steer it)
        Launching,        // the sub drives itself from the base into the sea
        Diving,           // the player steers the sub (the only phase that can be paused)
        DiveEnding,       // the dive just ended (exit reached, or the sub destroyed): a short pause to see what happened
        Results,          // the results popup is open, waiting for its RETURN TO BASE button; the world is frozen
        ReturningToBase,  // the screen fades to black, then the scene reloads (back to the base); the world is frozen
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
    }

    /// <summary>
    /// GAME FLOW: the one place that decides WHAT HAPPENS WHEN. Start reading here.
    ///
    /// Owns:
    ///   - the phase (AtBase → Launching → Diving → DiveEnding → Results → ReturningToBase → scene reload → AtBase)
    ///     and every move between phases
    ///   - who controls the sub: GameFlow at the base, during the launch, while paused and after the dive;
    ///     the player during the dive
    ///   - when the run starts (full hull and air)
    ///   - what ends a dive and why (back at an exit, hull broken, air gone, END DIVE in the pause menu)
    ///   - pausing (Escape, only during the dive) and freezing the world (Time.timeScale): the world is frozen
    ///     while paused and behind the results popup. Nothing else sets Time.timeScale.
    ///   - WHEN progress is saved: the Profile is loaded every time a scene starts (Awake), the loadout is saved
    ///     when a dive starts, and the dive's salvage is banked and saved when the results open
    ///   - the screen fade (in when the scene starts, out when returning to the base) and the scene reload
    /// Never does: menus or popups (BaseScreen, ResultsScreen, PauseMenu), how the sub moves, fights or dies
    /// (Submarine), HUD values (Hud), how the save file is read or written (Profile).
    ///
    /// How the others relate to it (knowledge only points one way: screens → GameFlow → Submarine, DiveExit):
    ///   - BaseScreen:    shown only while AtBase. Its START DIVING button asks for StartDive().
    ///   - Hud:           hidden while AtBase (shown while paused).
    ///   - ResultsScreen: shown during Results and ReturningToBase. Its RETURN TO BASE button asks for ReturnToBase().
    ///   - PauseMenu:     shown while IsPaused(). Its RESUME button asks for Resume(), END DIVE for EndDiveEarly().
    ///   - Submarine:     doesn't know GameFlow exists. GameFlow controls it with SetPlayerControl /
    ///                    SetAutoSteering / SetAutoPath / StartRun and checks IsDestroyed() every frame.
    ///   - DiveExit:      doesn't know GameFlow exists. GameFlow asks it whether the sub is at an exit.
    ///
    /// To change...
    ///   - the launch (entrance, landing point, bend, speed), the pause before the results, the fade time:  the Inspector fields
    ///   - what happens when a phase begins:                                               the "Phase changes" section
    ///   - what ends a dive:  UpdateDiving(). A new reason: see "Add a way for a dive to end" in ARCHITECTURE.md.
    ///   - when the game can be paused:   Pause().   When the world is frozen:   FreezeWorldWhenNeeded().
    ///   - the pause key:                 the Menu map in DepthsControls.inputactions.
    ///   - when progress is saved:        the "Saved progress" section. What is saved: the Profile.
    ///
    /// Setup: exactly ONE per scene that has a sub (there is a GameFlow prefab). A GameObject with a UIDocument
    /// (Source Asset = Fade.uxml, Panel Settings assigned, Sort Order higher than the other screens so the fade
    /// covers them) and this component, with the InputReader, RunState and Profile assets assigned. In a test scene without a base,
    /// tick Skip Base. The scene also needs a DiveExit at the zone's entrance, or a dive can only end by losing the sub.
    /// Launch Entrance must match where the DiveDirector is.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameFlow : MonoBehaviour
    {
        [Header("Testing")]
        [Tooltip("Start diving right away, without the base. Tick it in test scenes that have no base.")]
        [SerializeField] private bool skipBase;

        [Header("Shared assets (in _Depth/Settings)")]
        [Tooltip("The InputReader asset. GameFlow only reads the menu keys from it " +
                 "(Escape to pause); the sub reads its own controls.")]
        [SerializeField] private InputReader input;

        [Tooltip("The RunState asset. GameFlow reads the dive's salvage from it, to bank it.")]
        [SerializeField] private RunState run;

        [Tooltip("The Profile asset: the saved progress (banked salvage, loadout). GameFlow loads it and decides when to save it.")]
        [SerializeField] private Profile profile;

        [Header("Launch (from the base into the zone)")]
        [Tooltip("The zone's entrance, in world units: put it where the DiveDirector is (the entrance room's top door). " +
                 "The sub curves down into it and passes straight down through it. A DiveExit here is fine: exits " +
                 "only count once the player has the sub.")]
        [SerializeField] private Vector2 launchEntrance = new Vector2(30f, -10f);

        [Tooltip("Where the sub stops after passing the entrance, in world units; the player takes over there. " +
                 "Keep it straight below the entrance (same X) and outside the DiveExit's box. More than 7 units " +
                 "below the entrance (the CameraDirector's Up Down Door Leave Distance), so the camera has already " +
                 "blended from the entrance's door view to the room view when the dive begins.")]
        [SerializeField] private Vector2 launchLanding = new Vector2(30f, -20f);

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

        [Tooltip("Seconds the screen takes to fade to black when returning to the base, and to fade in when the scene starts.")]
        [Min(0.01f)]
        [SerializeField] private float fadeSeconds = 1f;

        // Element name in Fade.uxml. If you rename it there, change it here too.
        private const string FadeName = "fade";

        // Launch: how many points the curve to the entrance is made of. More = smoother.
        private const int LaunchCurvePoints = 32;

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
        private bool isPaused;            // only ever true during Diving: the world is frozen and the player has no control
        private DiveEndReason diveEndReason = DiveEndReason.None;
        private Submarine sub;
        private VisualElement fade;
        private float launchGiveUpTime;   // Launching: when the player takes over even if the sub hasn't landed (a Time.time value)
        private bool subHasLeftExit;      // Diving: the sub has been outside every exit since the dive began
        private float resultsTime;        // DiveEnding: when the results popup opens (a Time.time value)
        private float fadeInStartTime;    // when this scene started (a Time.unscaledTime value): the screen fades in from black
        private float fadeOutStartTime;   // ReturningToBase: when the screen starts going black (a Time.unscaledTime value)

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
                sub.StartRun();
                BeginDiving();
            }
            else
            {
                EnterBase();
            }
        }

        private void Update()
        {
            UpdatePauseKey();

            // While paused nothing in the world can change, so the phase waits too.
            if (!isPaused)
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
        /// <returns>AtBase, Launching, Diving, DiveEnding, Results or ReturningToBase.</returns>
        public GamePhase GetPhase()
        {
            return phase;
        }

        /// <summary>
        /// Whether the game is paused. The pause menu uses it to decide whether to show itself.
        /// While paused, the phase stays Diving.
        ///
        /// Example:  if (GameFlow.Current.IsPaused()) { /* show the pause menu */ }
        /// </summary>
        /// <returns>true while paused (only possible during the dive); false otherwise.</returns>
        public bool IsPaused()
        {
            return isPaused;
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
            sub.StartRun();
            sub.SetAutoPath(BuildLaunchPath(sub.GetPhysicsPosition()), launchSpeed);
            SaveLoadout();
        }

        /// <summary>
        /// Asks to pause: the world freezes (nothing moves, no air is used, every timer stops) and the player
        /// can't steer, aim or fire. The Escape key calls it; the pause menu shows itself while IsPaused().
        /// Ignored unless the player is diving (not at the base, during the launch or after the dive),
        /// or if the game is already paused.
        ///
        /// Example:  GameFlow.Current.Pause();
        /// </summary>
        public void Pause()
        {
            if (phase != GamePhase.Diving || isPaused)
            {
                return;
            }

            isPaused = true;
            // The freeze stops movement and physics, but every Update still runs: without this the turret
            // would follow the mouse and a click on a menu button would fire the weapon.
            sub.SetPlayerControl(false);
        }

        /// <summary>
        /// Asks to continue after a pause: the world runs again and the player has the sub back, with
        /// everything exactly where it was. The Escape key and the pause menu's RESUME button call it.
        /// Ignored unless the game is paused.
        ///
        /// Example:  GameFlow.Current.Resume();
        /// </summary>
        public void Resume()
        {
            if (!isPaused)
            {
                return;
            }

            isPaused = false;
            sub.SetPlayerControl(true);   // Safe: the game can only be paused while diving, when the player has control.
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
            if (!isPaused)
            {
                return;
            }

            isPaused = false;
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
            // AtBase and Results have nothing to do every frame: they wait for a screen's request
            // (StartDive, ReturnToBase).
        }

        // The sub glides along the launch path (BuildLaunchPath). Once it has stopped at the landing, the player
        // takes over. The launch also ends if it takes too long (the sub got stuck), or if the sub is destroyed on the way.
        private void UpdateLaunching()
        {
            if (sub.IsDestroyed())
            {
                EndDiveBecauseSubDestroyed();
                return;
            }

            if (sub.HasFinishedAutoPath() || Time.time >= launchGiveUpTime)
            {
                BeginDiving();
            }
        }

        // ---------------------------------------------------------------- Launch path

        // The launch path, as many points close together: a curve from the sub's spot at the base to the entrance,
        // then straight down to the landing. The curve leaves the base sideways and arrives at the entrance heading
        // straight down, so the sub passes through the door without touching its walls.
        // How it is drawn: a Bezier curve, which starts at 'start' heading toward handle1 and arrives at the entrance
        // coming from handle2. launchBend moves both handles toward the corner (entrance X, start Y).
        private Vector2[] BuildLaunchPath(Vector2 start)
        {
            Vector2 handle1 = new Vector2(Mathf.Lerp(start.x, launchEntrance.x, launchBend), start.y);
            Vector2 handle2 = new Vector2(launchEntrance.x, Mathf.Lerp(launchEntrance.y, start.y, launchBend));

            Vector2[] path = new Vector2[LaunchCurvePoints + 2];
            for (int i = 0; i <= LaunchCurvePoints; i++)
            {
                float t = i / (float)LaunchCurvePoints;
                path[i] = GetBezierPoint(start, handle1, handle2, launchEntrance, t);
            }
            path[LaunchCurvePoints + 1] = launchLanding;
            return path;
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

            Vector2[] path = BuildLaunchPath(sceneSub.transform.position);
            Gizmos.color = Color.cyan;
            for (int i = 1; i < path.Length; i++)
            {
                Gizmos.DrawLine(path[i - 1], path[i]);
            }
        }

        // What ends a dive: the sub is destroyed (it decides when), or it comes back to an exit.
        // When the dive begins the sub may still be inside the exit it dove in through, so an exit
        // only counts once the sub has been outside every exit.
        private void UpdateDiving()
        {
            if (sub.IsDestroyed())
            {
                EndDiveBecauseSubDestroyed();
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

        // After a short pause, the results popup opens. Results then waits for ReturnToBase().
        private void UpdateDiveEnding()
        {
            if (Time.time >= resultsTime)
            {
                ShowResults();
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

        // ---------------------------------------------------------------- Phase changes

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
            resultsTime = Time.time + endDelay;
            sub.SetPlayerControl(false);         // Ignored by the sub if it was destroyed.
            sub.SetAutoSteering(Vector2.zero);
        }

        // Results: the results popup opens (the ResultsScreen sees the phase) and the world freezes behind it.
        // Then the game waits for ReturnToBase().
        private void ShowResults()
        {
            phase = GamePhase.Results;
            SaveBankedSalvage();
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

        // What the save file remembers a weapon by: its id, or "" for an empty place.
        private string GetWeaponId(WeaponData weapon)
        {
            if (weapon == null)
            {
                return "";
            }
            return weapon.id;
        }

        // Called when the results open (ShowResults), not when the dive ended: during DiveEnding the world
        // still runs, so a claw reeling in could still add salvage. From here on the world is frozen,
        // so the amount is final. Salvage is kept however the dive ended (team decision, for now).
        private void SaveBankedSalvage()
        {
            profile.BankSalvage(run.Salvage);
            profile.Save();
        }

        // ---------------------------------------------------------------- Pause and world freeze

        // Escape pauses, or resumes when already paused. Pause() and Resume() ignore it when it doesn't fit
        // (e.g. at the base or during the results).
        private void UpdatePauseKey()
        {
            if (!input.PausePressedThisFrame())
            {
                return;
            }

            if (isPaused)
            {
                Resume();
            }
            else
            {
                Pause();
            }
        }

        // The one place that decides whether the world is frozen (Time.timeScale = 0) or running (1).
        // Frozen while paused, and behind the results popup until the scene reloads (so nothing can hit the
        // sub while the player reads the results).
        // Frozen means: FixedUpdate (all movement and physics) stops, Time.deltaTime is 0 and Time.time stands
        // still, so every timer continues with the same time left. Update still runs (see Pause()).
        private void FreezeWorldWhenNeeded()
        {
            bool frozen = isPaused || phase == GamePhase.Results || phase == GamePhase.ReturningToBase;
            if (frozen)
            {
                Time.timeScale = 0f;
            }
            else
            {
                Time.timeScale = 1f;
            }
        }

        // ---------------------------------------------------------------- Fade

        // The black cover over the whole screen: 1 = black, 0 = clear.
        // Fades in when the scene starts; fades out when returning to the base.
        // Real time, so it also plays while the world is frozen.
        private void ShowFade()
        {
            float blackness;
            if (phase == GamePhase.ReturningToBase)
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
