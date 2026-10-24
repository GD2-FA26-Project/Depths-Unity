using Depths.Player;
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
        AtBase,     // at the surface: the base menus are open, the sub waits (the player can't steer it)
        Launching,  // the sub drives itself from the base into the sea
        Diving,     // the player steers the sub
        DiveOver,   // the sub was destroyed: the screen fades to black, then the scene reloads (back to the base)
    }

    /// <summary>
    /// GAME FLOW: the one place that decides WHAT HAPPENS WHEN. Start reading here.
    ///
    /// Owns:
    ///   - the phase (AtBase → Launching → Diving → DiveOver → scene reload → AtBase) and every move between phases
    ///   - who controls the sub: GameFlow at the base and during the launch, the player during the dive
    ///   - when the run starts (full hull and air) and noticing that the dive is over
    ///   - the screen fade (in when the scene starts, out when the dive is over) and the scene reload
    /// Never does: menus (BaseScreen), how the sub moves, fights or dies (Submarine), HUD values (Hud).
    ///
    /// How the others relate to it (knowledge only points one way: screens → GameFlow → Submarine):
    ///   - BaseScreen: shown only while AtBase. Its START DIVING button asks for StartDive().
    ///   - Hud:        hidden while AtBase.
    ///   - Submarine:  doesn't know GameFlow exists. GameFlow controls it with SetPlayerControl /
    ///                 SetAutoSteering / StartRun and checks IsDestroyed() every frame.
    ///
    /// To change...
    ///   - the launch (direction, duration) or the fade times:  the Inspector fields on this component
    ///   - what happens when a phase begins:                     the "Phase changes" section
    ///   - what ends a dive (e.g. surfacing later):              UpdateDiving()
    ///
    /// Setup: exactly ONE per scene that has a sub (there is a GameFlow prefab). A GameObject with a UIDocument
    /// (Source Asset = Fade.uxml, Panel Settings assigned, Sort Order higher than the other screens so the fade
    /// covers them) and this component. In a test scene without a base, tick Skip Base.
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
        [Tooltip("Seconds between the sub being destroyed and the fade starting (time to see what happened).")]
        [SerializeField] private float endDelay = 1f;

        [Tooltip("Seconds the screen takes to fade to black at the end of a dive, and to fade in when the scene starts.")]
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
        private Submarine sub;
        private VisualElement fade;
        private float launchEndTime;      // Launching: when the player takes over (a Time.time value)
        private float fadeInStartTime;    // when this scene started (a Time.time value): the screen fades in from black
        private float fadeOutStartTime;   // DiveOver: when the screen starts going black (a Time.time value)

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

        // Start runs after every object's Awake and OnEnable, so the sub has registered itself as Submarine.Current.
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
            else if (phase == GamePhase.DiveOver)
            {
                UpdateDiveOver();
            }

            ShowFade();
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Where the game is right now. Screens use it to decide whether to show themselves.
        ///
        /// Example:  if (GameFlow.Current.GetPhase() == GamePhase.AtBase) { /* hide the HUD */ }
        /// </summary>
        /// <returns>AtBase, Launching, Diving or DiveOver.</returns>
        public GamePhase GetPhase()
        {
            return phase;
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

        // ---------------------------------------------------------------- Each phase, every frame

        // The launch is over when its time is up (or if the sub is destroyed on the way).
        private void UpdateLaunching()
        {
            if (sub.IsDestroyed())
            {
                EndDive();
                return;
            }

            if (Time.time >= launchEndTime)
            {
                BeginDiving();
            }
        }

        // What ends a dive. (Later: surfacing at the base will end it too, keeping the salvage.)
        private void UpdateDiving()
        {
            if (sub.IsDestroyed())
            {
                EndDive();
            }
        }

        // Once the screen is fully black, reload the scene: back to the base.
        private void UpdateDiveOver()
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
            sub.SetAutoSteering(Vector2.zero);
            sub.SetPlayerControl(true);
        }

        // DiveOver: wait a moment, then fade to black. UpdateDiveOver reloads the scene when it's fully black.
        private void EndDive()
        {
            phase = GamePhase.DiveOver;
            fadeOutStartTime = Time.time + endDelay;
        }

        // Reloading resets everything (the sub, the enemies, the base). The new scene's GameFlow starts
        // at the base (or diving, with Skip Base) and fades in from black.
        private void ReloadScene()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        // ---------------------------------------------------------------- Fade

        // The black cover over the whole screen: 1 = black, 0 = clear.
        // Fades in when the scene starts; fades out once the dive is over.
        private void ShowFade()
        {
            float blackness;
            if (phase == GamePhase.DiveOver)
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
