using Depths.Player;
using Depths.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Depths.Core
{
    /// <summary>
    /// Where the game is right now. Only GameFlow changes it; anyone may read it with GameFlow.Current.GetPhase().
    /// Adding a phase? See "Add a game phase" in ARCHITECTURE.md: every screen's visibility rule must be checked.
    /// </summary>
    public enum GamePhase
    {
        AtBase,           // at the surface: the base menus are open, the sub waits (the player can't steer it)
        Launching,        // the sub drives itself from the base into the sea
        Diving,           // the player steers the sub
        DiveEnding,       // the dive just ended (exit reached, or the sub destroyed): a short pause to see what happened
        Results,          // the results popup is open, waiting for its RETURN TO BASE button
        ReturningToBase,  // the screen fades to black, then the scene reloads (back to the base)
    }

    /// <summary>
    /// Why the dive ended. GameFlow decides it when the dive ends; anyone may read it with
    /// GameFlow.Current.GetDiveEndReason().
    /// CHANGE CHECKLIST (see ARCHITECTURE.md, "Add a way for a dive to end"): a new reason also needs
    /// its check in GameFlow.UpdateDiving() and its title in ResultsScreen.ShowWhyItEnded().
    /// </summary>
    public enum DiveEndReason
    {
        None,           // the dive hasn't ended yet
        ReachedExit,    // the sub came back to the level's entrance (a DiveExit)
        HullDestroyed,  // the hull broke
        OutOfOxygen,    // the air ran out
    }

    /// <summary>
    /// GAME FLOW: the one place that decides WHAT HAPPENS WHEN. Start reading here.
    ///
    /// Owns:
    ///   - the phase (AtBase → Launching → Diving → DiveEnding → Results → ReturningToBase → scene reload → AtBase)
    ///     and every move between phases
    ///   - who controls the sub: GameFlow at the base, during the launch and after the dive; the player during the dive
    ///   - when the run starts (full hull and air)
    ///   - what ends a dive and why (back at an exit, hull broken, air gone)
    ///   - the screen fade (in when the scene starts, out when returning to the base) and the scene reload
    /// Never does: menus or popups (BaseScreen, ResultsScreen), how the sub moves, fights or dies (Submarine),
    /// HUD values (Hud).
    ///
    /// How the others relate to it (knowledge only points one way: screens → GameFlow → Submarine, DiveExit):
    ///   - BaseScreen:    shown only while AtBase. Its START DIVING button asks for StartDive().
    ///   - Hud:           hidden while AtBase.
    ///   - ResultsScreen: shown during Results and ReturningToBase. Its RETURN TO BASE button asks for ReturnToBase().
    ///   - Submarine:     doesn't know GameFlow exists. GameFlow controls it with SetPlayerControl /
    ///                    SetAutoSteering / StartRun and checks IsDestroyed() every frame.
    ///   - DiveExit:      doesn't know GameFlow exists. GameFlow asks it whether the sub is at an exit.
    ///
    /// To change...
    ///   - the launch (direction, duration), the pause before the results, the fade time:  the Inspector fields
    ///   - what happens when a phase begins:                                               the "Phase changes" section
    ///   - what ends a dive:  UpdateDiving(). A new reason: see "Add a way for a dive to end" in ARCHITECTURE.md.
    ///
    /// Setup: exactly ONE per scene that has a sub (there is a GameFlow prefab). A GameObject with a UIDocument
    /// (Source Asset = Fade.uxml, Panel Settings assigned, Sort Order higher than the other screens so the fade
    /// covers them) and this component. In a test scene without a base, tick Skip Base.
    /// The scene also needs a DiveExit where the sub dives in, or a dive can only end by losing the sub.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameFlow : MonoBehaviour
    {
        [Header("Testing")]
        [Tooltip("Start diving right away, without the base. Tick it in test scenes that have no base.")]
        [SerializeField] private bool skipBase;

        [Header("Launch (from the base into the sea)")]
        [Tooltip("The keys the sub holds during the launch, like WASD: (1, -1) = right + down. " +
                 "Depends on where the sea is from the base.")]
        [SerializeField] private Vector2 launchSteering = new Vector2(1f, -1f);

        [Tooltip("Seconds the sub drives itself before the player takes over.")]
        [SerializeField] private float launchSeconds = 2f;

        [Header("End of dive and fade")]
        [Tooltip("Seconds between the dive ending and the results popup opening (time to see what happened).")]
        [SerializeField] private float endDelay = 1f;

        [Tooltip("Seconds the screen takes to fade to black when returning to the base, and to fade in when the scene starts.")]
        [Min(0.01f)]
        [SerializeField] private float fadeSeconds = 1f;

        // Element name in Fade.uxml. If you rename it there, change it here too.
        private const string FadeName = "fade";

        /// <summary>
        /// The scene's GameFlow, or null if the scene has none.
        ///
        /// Example:  if (GameFlow.Current.GetPhase() == GamePhase.AtBase) { /* show the base menu */ }
        /// </summary>
        public static GameFlow Current { get; private set; }

        private GamePhase phase = GamePhase.AtBase;
        private DiveEndReason diveEndReason = DiveEndReason.None;
        private Submarine sub;
        private VisualElement fade;
        private float launchEndTime;      // Launching: when the player takes over (a Time.time value)
        private bool subHasLeftExit;      // Diving: the sub has been outside every exit since the dive began
        private float resultsTime;        // DiveEnding: when the results popup opens (a Time.time value)
        private float fadeInStartTime;    // when this scene started (a Time.time value): the screen fades in from black
        private float fadeOutStartTime;   // ReturningToBase: when the screen starts going black (a Time.time value)

        // ---------------------------------------------------------------- Unity events

        private void OnEnable()
        {
            Current = this;
        }

        // Also runs when you exit Play mode, so Current never points to an old GameFlow (domain reload is off).
        private void OnDisable()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        // Start runs after every object's Awake and OnEnable, so the sub has registered itself as Submarine.Current
        // and every DiveExit has registered itself too.
        private void Start()
        {
            fade = GetComponent<UIDocument>().rootVisualElement.Q<VisualElement>(FadeName);
            fadeInStartTime = Time.time;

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
        /// picked at the base), then the sub drives itself into the sea and the player takes over.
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
            launchEndTime = Time.time + launchSeconds;
            sub.StartRun();
            sub.SetAutoSteering(launchSteering);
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
            fadeOutStartTime = Time.time;
        }

        // ---------------------------------------------------------------- Each phase, every frame

        // The launch is over when its time is up (or if the sub is destroyed on the way).
        private void UpdateLaunching()
        {
            if (sub.IsDestroyed())
            {
                EndDiveBecauseSubDestroyed();
                return;
            }

            if (Time.time >= launchEndTime)
            {
                BeginDiving();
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
                phase = GamePhase.Results;
            }
        }

        // Once the screen is fully black, reload the scene: back to the base.
        private void UpdateReturningToBase()
        {
            if (Time.time >= fadeOutStartTime + fadeSeconds)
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
        // UpdateDiveEnding opens the results after endDelay seconds.
        // Salvage is kept however the dive ended (team decision, for now). (Later: bank it in the Profile here.)
        private void EndDive(DiveEndReason reason)
        {
            phase = GamePhase.DiveEnding;
            diveEndReason = reason;
            resultsTime = Time.time + endDelay;
            sub.SetPlayerControl(false);         // Ignored by the sub if it was destroyed.
            sub.SetAutoSteering(Vector2.zero);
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

        // ---------------------------------------------------------------- Fade

        // The black cover over the whole screen: 1 = black, 0 = clear.
        // Fades in when the scene starts; fades out when returning to the base.
        private void ShowFade()
        {
            float blackness;
            if (phase == GamePhase.ReturningToBase)
            {
                blackness = Mathf.Clamp01((Time.time - fadeOutStartTime) / fadeSeconds);
            }
            else
            {
                blackness = 1f - Mathf.Clamp01((Time.time - fadeInStartTime) / fadeSeconds);
            }
            fade.style.opacity = blackness;
        }
    }
}
