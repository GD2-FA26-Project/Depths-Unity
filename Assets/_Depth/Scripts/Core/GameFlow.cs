using UnityEngine;
using UnityEngine.SceneManagement;

namespace Depths.Core
{
    /// <summary>Where the game is right now.</summary>
    public enum GamePhase
    {
        AtBase,    // at the surface: base menus, the sub is parked, no HUD
        Diving,    // the dive, from the launch on: HUD shown
        DiveOver,  // the sub was destroyed or ran out of air: the screen fades out, then back to the base
    }

    /// <summary>
    /// The game's flow: at the base → diving → dive over → back at the base.
    /// There is always exactly one, reached with GameFlow.Current. It creates itself when you press Play
    /// (in any scene) and survives scene reloads, so it can fade the screen out and back in across a reload.
    ///
    /// Who calls it:
    ///   - BaseScreen: EnterBase() when the base screen opens, StartDive() at the launch.
    ///   - Submarine:  EndDive() when it is destroyed or runs out of air.
    ///   - Hud:        GetPhase() to show itself only during the dive, GetFadeAmount() to draw the fade.
    ///
    /// Ending a dive reloads the scene, which resets everything and starts at the base again.
    /// In a scene without a base (a test scene), the game simply stays in Diving, so the sub is playable at once.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        // Seconds between the end of the dive and the fade starting (time to see what happened).
        private const float EndDelay = 1f;

        // Seconds the screen takes to fade to black (end of dive), and back again (after the reload).
        private const float FadeSeconds = 1f;

        /// <summary>
        /// The one GameFlow. Never null while playing: it creates itself before the first scene loads.
        ///
        /// Example:  GameFlow.Current.EndDive();
        /// </summary>
        public static GameFlow Current { get; private set; }

        private GamePhase phase = GamePhase.Diving;
        private float fadeOutStartTime;          // DiveOver: when the screen starts going black (Time.time)
        private float fadeInStartTime = -100f;   // when the screen started coming back after a reload (long ago = no fade)

        // ---------------------------------------------------------------- Creating itself

        // Unity calls this automatically every time you press Play, before the first scene loads.
        // (It also runs with domain reload disabled, so Current never points to an object from an old Play session.)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            GameObject flowObject = new GameObject("GameFlow");
            DontDestroyOnLoad(flowObject);   // Not destroyed when the scene reloads.
            Current = flowObject.AddComponent<GameFlow>();
        }

        private void Update()
        {
            // The dive is over and the screen is fully black: back to the base.
            if (phase == GamePhase.DiveOver && Time.time >= fadeOutStartTime + FadeSeconds)
            {
                ReturnToBase();
            }
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Where the game is right now. The HUD uses it to show itself only during the dive.
        ///
        /// Example:  if (GameFlow.Current.GetPhase() == GamePhase.AtBase) { /* hide the HUD */ }
        /// </summary>
        /// <returns>AtBase, Diving or DiveOver. Diving in a scene without a base.</returns>
        public GamePhase GetPhase()
        {
            return phase;
        }

        /// <summary>
        /// The game is at the base (menus up, no HUD). Called by the BaseScreen when it opens.
        ///
        /// Example:  GameFlow.Current.EnterBase();
        /// </summary>
        public void EnterBase()
        {
            phase = GamePhase.AtBase;
        }

        /// <summary>
        /// The dive begins (the HUD appears). Called by the BaseScreen at the launch.
        ///
        /// Example:  GameFlow.Current.StartDive();
        /// </summary>
        public void StartDive()
        {
            phase = GamePhase.Diving;
        }

        /// <summary>
        /// The dive is over: after a moment the screen fades to black, the scene reloads (back to the base)
        /// and the screen fades back in. Called by the Submarine when it is destroyed or runs out of air.
        /// Calling it again while the dive is already ending does nothing.
        ///
        /// Example:  GameFlow.Current.EndDive();
        /// </summary>
        public void EndDive()
        {
            if (phase == GamePhase.DiveOver)
            {
                return;
            }
            phase = GamePhase.DiveOver;
            fadeOutStartTime = Time.time + EndDelay;
        }

        /// <summary>
        /// How black the screen should be right now. The HUD reads it every frame to draw the fade.
        ///
        /// Example:  fade.style.opacity = GameFlow.Current.GetFadeAmount();
        /// </summary>
        /// <returns>0 = fully visible, 1 = fully black. Rises after EndDive, falls after the reload.</returns>
        public float GetFadeAmount()
        {
            if (phase == GamePhase.DiveOver)
            {
                return Mathf.Clamp01((Time.time - fadeOutStartTime) / FadeSeconds);
            }
            return 1f - Mathf.Clamp01((Time.time - fadeInStartTime) / FadeSeconds);
        }

        // ---------------------------------------------------------------- Helpers

        // Reloads the scene, which resets everything. The phase goes back to Diving (the default);
        // in the Game scene the BaseScreen switches it to AtBase as soon as it opens.
        private void ReturnToBase()
        {
            phase = GamePhase.Diving;
            fadeInStartTime = Time.time;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
